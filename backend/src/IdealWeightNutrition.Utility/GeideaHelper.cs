using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Globalization;

namespace IdealWeightNutrition.Utility
{
	public class GeideaHelper
	{
		private readonly GeideaSettings _settings;
		private readonly HttpClient _httpClient;

		// One pooled handler for the whole process: a new handler per helper paid DNS + TLS on every call.
		private static readonly SocketsHttpHandler SharedHandler = new()
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(5)
		};

		public GeideaHelper(GeideaSettings settings)
		{
			_settings = settings;
			_httpClient = new HttpClient(SharedHandler, disposeHandler: false);
		}

		private string GetBaseUrl()
		{
			if (!string.IsNullOrEmpty(_settings.BaseUrl))
			{
				return _settings.BaseUrl;
			}
			
			return "https://api.geidea.ae";
		}

		private string GetEndpoint()
		{
			return "/payment-intent/api/v2/direct/session";
		}

		/// <summary>
		/// Extracts the order amount from a Geidea order element.
		/// Handles both numeric and string representations.
		/// Returns null when no amount field is found or cannot be parsed.
		/// </summary>
		private static decimal? TryGetOrderAmount(System.Text.Json.JsonElement order)
		{
			foreach (var name in new[] { "amount", "totalAmount", "orderAmount" })
			{
				if (!order.TryGetProperty(name, out var amountProp))
					continue;

				if (amountProp.ValueKind == System.Text.Json.JsonValueKind.Number &&
					amountProp.TryGetDecimal(out var amount))
				{
					return amount;
				}

				if (amountProp.ValueKind == System.Text.Json.JsonValueKind.String &&
					decimal.TryParse(amountProp.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
				{
					return parsed;
				}
			}

			return null;
		}

        /// <summary>
        /// Generate Geidea signature using HMAC SHA256
        /// According to working example: merchantPublicKey + amount + currency + merchantReferenceId + timestamp
        /// Amount is in smallest currency unit (cents for AED, e.g., 1850 for 18.50 AED)
        /// </summary>
        static string GenerateSignature(string merchantPublicKey, decimal orderAmount, string orderCurrency, string? orderMerchantReferenceId, string apiPassword, string timeStamp)
        {
            var amountStr = orderAmount.ToString("F2", CultureInfo.InvariantCulture);
            var data = $"{merchantPublicKey}{amountStr}{orderCurrency}{orderMerchantReferenceId}{timeStamp}";
            using var hmacSha256 = new HMACSHA256(Encoding.UTF8.GetBytes(apiPassword));
            var hash = hmacSha256.ComputeHash(Encoding.UTF8.GetBytes(data));
            return Convert.ToBase64String(hash);

        }

        /// <summary>
        /// Create a Geidea payment session/order
        /// </summary>
        public async Task<GeideaPaymentResponse> CreatePaymentAsync(GeideaPaymentRequest request)
		{
			try
			{
				if (string.IsNullOrEmpty(_settings.MerchantPublicKey) || string.IsNullOrEmpty(_settings.MerchantApiPassword))
				{
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = "Geidea credentials are not configured. Please check MerchantPublicKey and MerchantApiPassword in appsettings.json"
					};
				}

				decimal amountInSmallestUnit = (request.Amount);
				string currency = request.Currency ?? "AED";
				
				DateTime timestampDate = DateTimeHelper.Now;
				string timestamp = timestampDate.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture);
				
				string signature = GenerateSignature(_settings.MerchantPublicKey, amountInSmallestUnit, currency, request.OrderId, _settings.MerchantApiPassword, timestamp);
				
				var callbackUrl = request.ReturnUrl ?? request.CancelUrl ?? "";
				
				if (string.IsNullOrEmpty(callbackUrl))
				{
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = "Callback URL is required for Geidea payment"
					};
				}
				
				
				var geideaRequest = new Dictionary<string, object>
				{
					["amount"] = amountInSmallestUnit,
					["currency"] = currency,
					["timestamp"] = timestamp,
					["merchantReferenceId"] = request.OrderId,
					["signature"] = signature,
					["paymentOperation"] = "Pay",
					["callbackUrl"] = callbackUrl
				};
				
				if (!string.IsNullOrEmpty(request.Language))
				{
					geideaRequest["language"] = request.Language;
				}
				else
				{
					geideaRequest["language"] = "en";  
				}
				
				geideaRequest["appearance"] = new Dictionary<string, object>
				{
					["uiMode"] = "modal"
				};
				
				if (!string.IsNullOrEmpty(request.ReturnUrl))
				{
					geideaRequest["returnUrl"] = request.ReturnUrl;
				}
				
				if (!string.IsNullOrEmpty(request.CustomerEmail) || !string.IsNullOrEmpty(request.CustomerPhone))
				{
					var customer = new Dictionary<string, object>();
					if (!string.IsNullOrEmpty(request.CustomerEmail))
						customer["email"] = request.CustomerEmail;
					if (!string.IsNullOrEmpty(request.CustomerPhone))
					{
						customer["phoneNumber"] = request.CustomerPhone;
						if (request.CustomerPhone.StartsWith("+"))
						{
							var phoneParts = request.CustomerPhone.Split(' ');
							if (phoneParts.Length > 0)
							{
								customer["phoneCountryCode"] = phoneParts[0];
							}
						}
					}
					if (customer.Count > 0)
						geideaRequest["customer"] = customer;
				}
				
				geideaRequest["initiatedBy"] = "Internet";

				var options = new JsonSerializerOptions
				{
					DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
					WriteIndented = false
				};

				var json = JsonSerializer.Serialize(geideaRequest, options);
				var content = new StringContent(json, Encoding.UTF8, "application/json");

				var publicKey = (_settings.MerchantPublicKey ?? "").Trim().Replace("\r", "").Replace("\n", "").Replace(" ", "");
				var apiPassword = (_settings.MerchantApiPassword ?? "").Trim().Replace("\r", "").Replace("\n", "").Replace(" ", "");
				
				if (string.IsNullOrEmpty(publicKey) || string.IsNullOrEmpty(apiPassword))
				{
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = "Geidea credentials are empty. Please check MerchantPublicKey and MerchantApiPassword in appsettings.json"
					};
				}
				
				if (publicKey.Length != 36 || !publicKey.Contains("-"))
				{
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = $"Geidea MerchantPublicKey format appears invalid. Expected UUID format (36 characters with hyphens). Got: {publicKey.Substring(0, Math.Min(20, publicKey.Length))}..."
					};
				}
				
				var credentials = $"{publicKey}:{apiPassword}";
				var authHeader = Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));
				
				string baseUrl = GetBaseUrl();
				string endpoint = GetEndpoint();
				string fullUrl = $"{baseUrl}{endpoint}";
				var requestMessage = new HttpRequestMessage(HttpMethod.Post, fullUrl)
				{
					Content = content
				};
				requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Basic", authHeader);
				requestMessage.Headers.Accept.Clear();
				requestMessage.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

				var response = await _httpClient.SendAsync(requestMessage);
				var responseContent = await response.Content.ReadAsStringAsync();

				if (!response.IsSuccessStatusCode)
				{
					if (responseContent.Contains("<html>") || responseContent.Contains("Request Rejected"))
					{
						string callbackUrlNote = callbackUrl.Contains("localhost") 
							? " NOTE: Geidea does NOT allow localhost callback URLs. Use ngrok or a public URL for testing."
							: "";
						
						return new GeideaPaymentResponse
						{
							Success = false,
							Message = $"Payment creation failed: Request was rejected by server (Status: {response.StatusCode}).{callbackUrlNote} " +
									  $"Request URL: {fullUrl}. " +
									  $"Response: {responseContent.Substring(0, Math.Min(500, responseContent.Length))}"
						};
					}

					if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
					{
						try
						{
							using var errorDoc = JsonDocument.Parse(responseContent);
							var errorRoot = errorDoc.RootElement;
							var errorMessage = errorRoot.TryGetProperty("detailedResponseMessage", out var msgProp)
								? msgProp.GetString()
								: errorRoot.TryGetProperty("responseMessage", out var respMsgProp)
								? respMsgProp.GetString()
								: errorRoot.TryGetProperty("message", out var msgProp2)
								? msgProp2.GetString()
								: responseContent;

							return new GeideaPaymentResponse
							{
								Success = false,
								Message = $"Geidea Authentication Failed (401 Unauthorized): {errorMessage}. "
							};
						}
						catch
						{
							return new GeideaPaymentResponse
							{
								Success = false,
								Message = $"Geidea Authentication Failed (401 Unauthorized): {responseContent}. " +
										  $"Please verify your MerchantPublicKey and MerchantApiPassword are correct."
							};
						}
					}

					try
					{
						using var errorDoc = JsonDocument.Parse(responseContent);
						var errorRoot = errorDoc.RootElement;
						var errorMessage = errorRoot.TryGetProperty("detailedResponseMessage", out var msgProp)
							? msgProp.GetString()
							: errorRoot.TryGetProperty("responseMessage", out var respMsgProp)
							? respMsgProp.GetString()
							: errorRoot.TryGetProperty("message", out var msgProp2)
							? msgProp2.GetString()
							: responseContent;

						return new GeideaPaymentResponse
						{
							Success = false,
							Message = $"Payment creation failed: {errorMessage}. Status: {response.StatusCode}"
						};
					}
					catch
					{
						return new GeideaPaymentResponse
						{
							Success = false,
							Message = $"Payment creation failed: {responseContent}. Status: {response.StatusCode}"
						};
					}
				}

				using var doc = JsonDocument.Parse(responseContent);
				var root = doc.RootElement;

				var responseCode = root.TryGetProperty("responseCode", out var codeProp) ? codeProp.GetString() : null;
				var detailedResponseCode = root.TryGetProperty("detailedResponseCode", out var detailCodeProp) ? detailCodeProp.GetString() : null;
				
				if (responseCode != "000" || detailedResponseCode != "000")
				{
					var errorMessage = root.TryGetProperty("detailedResponseMessage", out var msgProp)
						? msgProp.GetString()
						: root.TryGetProperty("responseMessage", out var respMsgProp)
						? respMsgProp.GetString()
						: "Unknown error";
					
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = $"Geidea API Error: {errorMessage} (Code: {responseCode}, Detail: {detailedResponseCode})"
					};
				}

				string redirectUrl = null;
				string sessionId = null;
				string orderId = null;

				if (root.TryGetProperty("redirectUrl", out var redirectUrlProp))
				{
					redirectUrl = redirectUrlProp.GetString();
				}
				else if (root.TryGetProperty("checkoutUrl", out var checkoutUrlProp))
				{
					redirectUrl = checkoutUrlProp.GetString();
				}
				else if (root.TryGetProperty("paymentUrl", out var paymentUrlProp))
				{
					redirectUrl = paymentUrlProp.GetString();
				}
				else if (root.TryGetProperty("url", out var urlProp))
				{
					redirectUrl = urlProp.GetString();
				}

				if (root.TryGetProperty("session", out var sessionProp))
				{
					if (sessionProp.TryGetProperty("id", out var sessionIdProp))
					{
						sessionId = sessionIdProp.GetString();
					}
				}
				
				if (string.IsNullOrEmpty(sessionId) && root.TryGetProperty("sessionId", out var sessionIdDirectProp))
				{
					sessionId = sessionIdDirectProp.GetString();
				}

				if (root.TryGetProperty("orderId", out var orderIdProp))
				{
					orderId = orderIdProp.GetString();
				}

				if (string.IsNullOrEmpty(redirectUrl) && !string.IsNullOrEmpty(sessionId))
				{
					string apiBaseUrl = GetBaseUrl();
					string checkoutBaseUrl;
					
					if (apiBaseUrl.Contains("ksamerchant"))
					{
						checkoutBaseUrl = "https://www.ksamerchant.geidea.net/hpp/checkout";
					}
					else if (apiBaseUrl.Contains("geidea.ae", StringComparison.OrdinalIgnoreCase))
					{
						// UAE accounts (api.geidea.ae) use the UAE hosted payment page.
						checkoutBaseUrl = "https://payments.geidea.ae/hpp/checkout";
					}
					else
					{
						checkoutBaseUrl = "https://www.merchant.geidea.net/hpp/checkout";
					}
					
					redirectUrl = $"{checkoutBaseUrl}/?sessionId={sessionId}";
				}

				if (string.IsNullOrEmpty(redirectUrl) && string.IsNullOrEmpty(sessionId))
				{
					return new GeideaPaymentResponse
					{
						Success = false,
						Message = $"Payment session created but neither redirectUrl nor session ID found in response. Response: {responseContent.Substring(0, Math.Min(500, responseContent.Length))}"
					};
				}

				if (string.IsNullOrEmpty(redirectUrl) && !string.IsNullOrEmpty(sessionId))
				{
					redirectUrl = $"https://www.merchant.geidea.net/hpp/checkout/?sessionId={sessionId}";
				}

				return new GeideaPaymentResponse
				{
					Success = true,
					PaymentUrl = redirectUrl ?? "", 
					TransactionId = sessionId ?? orderId ?? "", 
					Status = "Created"
				};
			}
			catch (Exception ex)
			{
				return new GeideaPaymentResponse
				{
					Success = false,
					Message = $"Error creating payment: {ex.Message}"
				};
			}
		}
 

		/// <summary>
		/// Asks Geidea for the payment made under our reference:
		/// GET /pgw/api/v1/direct/order?MerchantReferenceId={reference}
		/// </summary>
		public async Task<GeideaPaymentStatusResponse> VerifyPaymentAsync(string merchantReferenceId)
		{
			if (string.IsNullOrEmpty(merchantReferenceId))
			{
				return new GeideaPaymentStatusResponse { Message = "Merchant reference ID (Order ID) is required for verification" };
			}

			try
			{
				var (status, body) = await SendAsync(
					HttpMethod.Get,
					$"/pgw/api/v1/direct/order?MerchantReferenceId={Uri.EscapeDataString(merchantReferenceId)}");
				return ReadPaymentStatus(status, body);
			}
			catch (Exception ex)
			{
				return new GeideaPaymentStatusResponse { Message = $"Error verifying payment: {ex.Message}" };
			}
		}

		/// <summary>
		/// Reads Geidea's answer about a payment. Tells "there is no payment" and "not paid" apart from
		/// "no usable answer" (an outage, an error page, refused credentials), which proves nothing.
		/// </summary>
		public static GeideaPaymentStatusResponse ReadPaymentStatus(HttpStatusCode httpStatus, string body)
		{
			JsonDocument doc;
			try
			{
				doc = JsonDocument.Parse(body ?? string.Empty);
			}
			catch (JsonException)
			{
				return new GeideaPaymentStatusResponse
				{
					Status = httpStatus.ToString(),
					Message = $"Verification failed: {httpStatus}, without a readable answer."
				};
			}

			using (doc)
			{
				var root = doc.RootElement;
				var code = Text(root, "responseCode");
				var detailedCode = Text(root, "detailedResponseCode");
				var message = Text(root, "detailedResponseMessage") ?? Text(root, "responseMessage");
				var isHttpOk = (int)httpStatus is >= 200 and < 300;

				if (!isHttpOk || code != "000" || detailedCode != "000")
				{
					// Only Geidea's own fields count: a proxy's error page can say "not found" as well.
					var saysNotFound = MeansNotFound(message);
					return new GeideaPaymentStatusResponse
					{
						NotFound = saysNotFound,
						Answered = saysNotFound || (isHttpOk && code != null && !MeansGatewayProblem(message)),
						Status = code ?? httpStatus.ToString(),
						Message = message ?? $"Verification failed: {httpStatus}, code {code}/{detailedCode}."
					};
				}

				// The documentation shows a single "order"; a list called "orders" is also accepted.
				var attempts = new List<JsonElement>();
				if (root.TryGetProperty("orders", out var list) && list.ValueKind == JsonValueKind.Array)
					attempts.AddRange(list.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.Object));
				else if (root.TryGetProperty("order", out var single) && single.ValueKind == JsonValueKind.Object)
					attempts.Add(single);

				if (attempts.Count == 0)
				{
					return new GeideaPaymentStatusResponse
					{
						NotFound = true,
						Answered = true,
						Status = "NoOrders",
						Message = "No orders found in response"
					};
				}

				var paid = attempts.FirstOrDefault(IsPaidOrder);
				var isPaid = paid.ValueKind == JsonValueKind.Object;
				var order = isPaid ? paid : attempts[0];
				var orderStatus = Text(order, "status") ?? Text(order, "detailedStatus");
				var detailedStatus = Text(order, "detailedStatus");
				var geideaOrderId = Text(order, "orderId");

				return new GeideaPaymentStatusResponse
				{
					Success = true,
					Answered = true,
					Status = orderStatus,
					GeideaOrderId = geideaOrderId,
					TransactionId = geideaOrderId,
					IsPaid = isPaid,
					PaidAmount = isPaid ? TryGetOrderAmount(order) : null,
					Message = isPaid
						? "Payment verified successfully"
						: $"Status: {orderStatus ?? "Unknown"}" + (detailedStatus is null || detailedStatus == orderStatus ? "" : $". Detailed status: {detailedStatus}")
				};
			}
		}

		private static bool IsPaidOrder(JsonElement order) =>
			string.Equals(Text(order, "status"), "Success", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(Text(order, "detailedStatus"), "Paid", StringComparison.OrdinalIgnoreCase);

		private static bool MeansNotFound(string message) =>
			message != null
			&& new[] { "no orders found", "no order found", "not found", "does not exist" }
				.Any(text => message.Contains(text, StringComparison.OrdinalIgnoreCase));

		/// <summary>An error of the gateway or of our credentials, which says nothing about the payment.</summary>
		private static bool MeansGatewayProblem(string message) =>
			message is null
			|| new[] { "error", "unavailable", "timeout", "timed out", "try again", "internal", "authenticat", "authoriz", "authoris", "credential", "signature" }
				.Any(text => message.Contains(text, StringComparison.OrdinalIgnoreCase));

		/// <summary>
		/// Closes a payment page the customer has not paid on: POST /pgw/api/v1/direct/cancel.
		/// Geidea refuses it once the payment was made; that needs a refund.
		/// </summary>
		/// <param name="geideaOrderId">Geidea's own order id, not our order number.</param>
		public async Task<GeideaCancelResponse> CancelPaymentAsync(string geideaOrderId)
		{
			if (string.IsNullOrEmpty(geideaOrderId))
				return new GeideaCancelResponse { Message = "Geidea's order ID is required for cancellation" };

			try
			{
				var (status, body) = await SendAsync(
					HttpMethod.Post,
					"/pgw/api/v1/direct/cancel",
					new Dictionary<string, object> { ["orderId"] = geideaOrderId, ["reason"] = "CancelledByUser" });
				return ReadCancel(status, body, geideaOrderId);
			}
			catch (Exception ex)
			{
				return new GeideaCancelResponse { Message = $"Error cancelling payment: {ex.Message}" };
			}
		}

		public static GeideaCancelResponse ReadCancel(HttpStatusCode httpStatus, string body, string geideaOrderId)
		{
			using var doc = JsonDocument.Parse(body);
			var code = Text(doc.RootElement, "responseCode");
			// 010 is Geidea's "Cancelled"; the documented answer has no code at all.
			var isCancelled = (int)httpStatus is >= 200 and < 300 && code is null or "000" or "010";
			return new GeideaCancelResponse
			{
				Success = isCancelled,
				TransactionId = isCancelled ? geideaOrderId : null,
				Message = isCancelled
					? "Payment cancelled successfully"
					: $"Cancellation failed: {Text(doc.RootElement, "detailedResponseMessage") ?? httpStatus.ToString()} (Code: {code})"
			};
		}

		/// <summary>
		/// Refunds all or part of a paid order: POST /pgw/api/v2/direct/refund. Several partial refunds
		/// are allowed; Geidea refuses more than was paid.
		/// </summary>
		/// <param name="geideaOrderId">Geidea's own order id, not our order number.</param>
		/// <param name="callbackUrl">A public HTTPS address, or null.</param>
		public async Task<GeideaRefundResponse> RefundPaymentAsync(string geideaOrderId, decimal refundAmount, string callbackUrl = null)
		{
			if (string.IsNullOrEmpty(geideaOrderId))
				return new GeideaRefundResponse { Message = "Geidea's order ID is required for refund" };
			if (refundAmount <= 0)
				return new GeideaRefundResponse { Message = "Refund amount must be greater than 0" };

			try
			{
				var timestamp = DateTimeHelper.Now.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture);
				var amount = decimal.Parse(refundAmount.ToString("F2", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
				var request = new Dictionary<string, object>
				{
					["orderId"] = geideaOrderId,
					["refundAmount"] = amount,
					["timestamp"] = timestamp,
					["signature"] = GenerateRefundSignature(
						timestamp, _settings.MerchantPublicKey, amount, geideaOrderId, _settings.MerchantApiPassword)
				};
				if (!string.IsNullOrEmpty(callbackUrl))
					request["callbackUrl"] = callbackUrl;

				var (status, body) = await SendAsync(HttpMethod.Post, "/pgw/api/v2/direct/refund", request);
				return ReadRefund(status, body, refundAmount);
			}
			catch (Exception ex)
			{
				return new GeideaRefundResponse
				{
					OutcomeUnknown = GatewayFailure.IsOutcomeUnknown(ex),
					Message = $"Error processing refund: {ex.Message}"
				};
			}
		}

		/// <summary>Timestamp + public key + amount (2 decimals) + Geidea order id, HMAC-SHA256 with the API password.</summary>
		public static string GenerateRefundSignature(
			string timestamp, string merchantPublicKey, decimal refundAmount, string geideaOrderId, string apiPassword)
		{
			var data = $"{timestamp}{merchantPublicKey}{refundAmount.ToString("F2", CultureInfo.InvariantCulture)}{geideaOrderId}";
			using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(apiPassword));
			return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
		}

		public static GeideaRefundResponse ReadRefund(HttpStatusCode httpStatus, string body, decimal refundAmount)
		{
			if ((int)httpStatus is < 200 or >= 300)
			{
				return new GeideaRefundResponse
				{
					OutcomeUnknown = GatewayFailure.IsOutcomeUnknown(httpStatus),
					Message = $"Refund failed: {httpStatus}. Response: {(body is { Length: > 300 } ? body[..300] : body)}"
				};
			}

			using var doc = JsonDocument.Parse(body);
			var root = doc.RootElement;
			var code = Text(root, "responseCode");
			var detailedCode = Text(root, "detailedResponseCode");
			var hasOrder = root.TryGetProperty("order", out var order) && order.ValueKind == JsonValueKind.Object;
			var isDone = code is null
				? hasOrder && Text(order, "detailedStatus")?.Contains("Refunded", StringComparison.OrdinalIgnoreCase) == true
				: code == "000" && detailedCode is null or "000";

			if (!isDone)
			{
				return new GeideaRefundResponse
				{
					// Accepted, but the answer does not say what happened.
					OutcomeUnknown = code is null || MeansNoResult(Text(root, "detailedResponseMessage") ?? Text(root, "responseMessage")),
					Message = $"Refund failed: {Text(root, "detailedResponseMessage") ?? Text(root, "responseMessage") ?? "Unknown error"} (Code: {code}, Detail: {detailedCode})"
				};
			}

			return new GeideaRefundResponse
			{
				Success = true,
				Message = "Refund processed successfully",
				RefundId = Text(root, "refundId") ?? (hasOrder ? LastRefundTransaction(order) : null),
				RefundAmount = refundAmount
			};
		}

		private static bool MeansNoResult(string message) =>
			message != null
			&& new[] { "timeout", "timed out", "unavailable", "internal" }
				.Any(text => message.Contains(text, StringComparison.OrdinalIgnoreCase));

		private static string LastRefundTransaction(JsonElement order)
		{
			if (!order.TryGetProperty("transactions", out var transactions) || transactions.ValueKind != JsonValueKind.Array)
				return null;

			return transactions.EnumerateArray()
				.Where(t => string.Equals(Text(t, "type"), "Refund", StringComparison.OrdinalIgnoreCase))
				.Select(t => Text(t, "transactionId"))
				.LastOrDefault();
		}

		private static string Text(JsonElement element, string name) =>
			element.ValueKind == JsonValueKind.Object
			&& element.TryGetProperty(name, out var value)
			&& value.ValueKind == JsonValueKind.String
				? value.GetString()
				: null;

		private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, object request = null)
		{
			using var message = new HttpRequestMessage(method, GetBaseUrl() + path);
			var credentials = $"{_settings.MerchantPublicKey}:{_settings.MerchantApiPassword}";
			message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
			message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
			if (request != null)
				message.Content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");

			using var response = await _httpClient.SendAsync(message);
			return (response.StatusCode, await response.Content.ReadAsStringAsync());
		}
	}

	// Request/Response Models
	public class GeideaPaymentRequest
	{
		public decimal Amount { get; set; }
		public string Currency { get; set; } = "AED";
		public string OrderId { get; set; }
		public string CustomerName { get; set; }
		public string CustomerEmail { get; set; }
		public string CustomerPhone { get; set; }
		public string ReturnUrl { get; set; }
		public string CancelUrl { get; set; }
		public string? BillingAddress { get; set; }
		public string? BillingCity { get; set; }
		public string? BillingState { get; set; }
		public string? BillingPostalCode { get; set; }
		public string? BillingCountryCode { get; set; }
		public string? Language { get; set; }
		public string? PaymentOperation { get; set; }
		public List<GeideaOrderItem>? Items { get; set; }
	}

	public class GeideaOrderItem
	{
		public string Name { get; set; }
		public string? Description { get; set; }
		public int Quantity { get; set; }
		public decimal Price { get; set; }
		public string? Sku { get; set; }
	}

	public class GeideaPaymentResponse
	{
		public bool Success { get; set; }
		public string Message { get; set; }
		public string PaymentUrl { get; set; }
		public string TransactionId { get; set; }
		public string Status { get; set; }
	}

	public class GeideaPaymentStatusResponse
	{
		public bool Success { get; set; }
		public string Message { get; set; }
		public string Status { get; set; }
		public string TransactionId { get; set; }
		/// <summary>Geidea's own id for this order. Refunds and cancels need it.</summary>
		public string GeideaOrderId { get; set; }
		/// <summary>Geidea says it has no payment under this reference.</summary>
		public bool NotFound { get; set; }
		/// <summary>Geidea gave a usable answer. When false, nothing is known about the payment.</summary>
		public bool Answered { get; set; }
		public bool IsPaid { get; set; }
		/// <summary>
		/// Paid amount as reported by Geidea for the matched order (in the same
		/// major-unit scale the payment was created with, e.g. 18.50 = 18.50 AED).
		/// Null when the amount could not be extracted from the response.
		/// </summary>
		public decimal? PaidAmount { get; set; }
	}

	public class GeideaCancelResponse
	{
		public bool Success { get; set; }
		public string Message { get; set; }
		public string TransactionId { get; set; }
	}

	public class GeideaRefundResponse
	{
		/// <summary>No clear answer: the refund may have been made. Never retry without checking the gateway.</summary>
		public bool OutcomeUnknown { get; set; }

		public bool Success { get; set; }
		public string Message { get; set; }
		public string RefundId { get; set; }
		public string TransactionId { get; set; }
		public decimal RefundAmount { get; set; }
	}
}
