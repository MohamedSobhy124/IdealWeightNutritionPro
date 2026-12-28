using System.Net;
using IdealWeightNutrition.Infrastructure.Payments;
using IdealWeightNutrition.Utility;

namespace IdealWeightNutrition.Application.Tests.Payments;

public class PaymentCheckRulesTests
{
    private const string Ok = "\"responseCode\":\"000\",\"detailedResponseCode\":\"000\"";

    [Theory]
    // The answer shape in Geidea's documentation, and a list.
    [InlineData(200, "{\"order\":{\"orderId\":\"g1\",\"amount\":100.00,\"status\":\"Success\",\"detailedStatus\":\"Paid\"}," + Ok + "}", PaymentCheckResult.Paid)]
    [InlineData(200, "{\"orders\":[{\"orderId\":\"g0\",\"amount\":100,\"status\":\"Failed\"},{\"orderId\":\"g1\",\"amount\":100,\"status\":\"Success\"}]," + Ok + "}", PaymentCheckResult.Paid)]
    [InlineData(200, "{\"order\":{\"orderId\":\"g1\",\"status\":\"InProgress\"}," + Ok + "}", PaymentCheckResult.NotPaid)]
    [InlineData(200, "{\"order\":{\"orderId\":\"g1\",\"status\":\"Failed\"}," + Ok + "}", PaymentCheckResult.Failed)]
    [InlineData(200, "{\"orders\":[]," + Ok + "}", PaymentCheckResult.NotFound)]
    [InlineData(200, "{\"responseCode\":\"100\",\"detailedResponseCode\":\"100\",\"detailedResponseMessage\":\"No orders found\"}", PaymentCheckResult.NotFound)]
    [InlineData(200, "{\"responseCode\":\"100\",\"detailedResponseCode\":\"027\",\"detailedResponseMessage\":\"Invalid reference\"}", PaymentCheckResult.NotPaid)]
    // Paid, but not certainly for this order.
    [InlineData(200, "{\"order\":{\"orderId\":\"g1\",\"status\":\"Success\"}," + Ok + "}", PaymentCheckResult.Unclear)]
    [InlineData(200, "{\"order\":{\"orderId\":\"g1\",\"amount\":60,\"status\":\"Success\"}," + Ok + "}", PaymentCheckResult.Unclear)]
    // No usable answer.
    [InlineData(200, "{\"responseCode\":\"999\",\"detailedResponseCode\":\"999\",\"detailedResponseMessage\":\"Internal error\"}", PaymentCheckResult.Unclear)]
    [InlineData(200, "<html>maintenance</html>", PaymentCheckResult.Unclear)]
    [InlineData(404, "<html>404 Not Found</html>", PaymentCheckResult.Unclear)]
    [InlineData(404, "{\"message\":\"Not Found\"}", PaymentCheckResult.Unclear)]
    [InlineData(401, "{\"responseCode\":\"110\",\"detailedResponseMessage\":\"Authentication failed\"}", PaymentCheckResult.Unclear)]
    [InlineData(503, "", PaymentCheckResult.Unclear)]
    public void Geidea_answers_are_told_apart(int status, string body, PaymentCheckResult expected) =>
        Assert.Equal(expected, PaymentCheck.ForGeidea(GeideaHelper.ReadPaymentStatus((HttpStatusCode)status, body), 100m).Result);

    [Theory]
    [InlineData(true, false, false, 100, "7", PaymentCheckResult.NotPaid)]
    [InlineData(true, true, false, 100, "7", PaymentCheckResult.Paid)]
    [InlineData(true, true, false, 60, "7", PaymentCheckResult.Unclear)]
    [InlineData(true, true, false, 100, "8", PaymentCheckResult.Unclear)]
    [InlineData(false, false, true, 0, null, PaymentCheckResult.NotFound)]
    [InlineData(false, false, false, 0, null, PaymentCheckResult.Unclear)]
    public void Tabby_answers_are_told_apart(bool success, bool isPaid, bool notFound, int amount, string? reference, PaymentCheckResult expected) =>
        Assert.Equal(expected, PaymentCheck.ForTabby(
            new TappyPaymentStatusResponse { Success = success, IsPaid = isPaid, NotFound = notFound, Amount = amount, OrderReferenceId = reference! },
            100m, "7").Result);

    [Theory]
    [InlineData(true, false, "new", PaymentCheckResult.NotPaid)]
    [InlineData(true, false, "expired", PaymentCheckResult.NotPaid)]
    [InlineData(true, false, "fully_captured", PaymentCheckResult.Unclear)]
    [InlineData(false, true, null, PaymentCheckResult.NotFound)]
    [InlineData(false, false, null, PaymentCheckResult.Unclear)]
    public void Tamara_answers_without_an_approval_are_told_apart(bool success, bool notFound, string? status, PaymentCheckResult expected) =>
        Assert.Equal(expected, PaymentCheck.ForUnapprovedTamara(
            new TamaraOrderDetailsResponse { Success = success, NotFound = notFound, Status = status! }, "x").Result);

    [Fact]
    public void Service_purchases_never_share_a_number_with_an_order()
    {
        var reference = GatewayReference.ForService(12);

        Assert.Equal("900000012", reference);
        Assert.Equal(12, GatewayReference.ServicePurchaseId(int.Parse(reference)));
        Assert.Null(GatewayReference.ServicePurchaseId(12));
    }

    [Theory]
    [InlineData(200, "{\"order\":{\"detailedStatus\":\"PartiallyRefunded\",\"transactions\":[{\"type\":\"Pay\",\"transactionId\":\"t1\"},{\"type\":\"Refund\",\"transactionId\":\"t2\"}]}," + Ok + "}", true, false, "t2")]
    [InlineData(200, "{\"order\":{\"detailedStatus\":\"Refunded\"}}", true, false, null)]
    [InlineData(200, "{\"responseCode\":\"800\",\"detailedResponseCode\":\"002\",\"detailedResponseMessage\":\"Refund failed\"}", false, false, null)]
    [InlineData(400, "{\"title\":\"One or more validation errors occurred.\"}", false, false, null)]
    // The money may have been sent.
    [InlineData(200, "{}", false, true, null)]
    [InlineData(200, "{\"responseCode\":\"999\",\"detailedResponseCode\":\"999\",\"detailedResponseMessage\":\"Request timed out\"}", false, true, null)]
    [InlineData(502, "", false, true, null)]
    [InlineData(200, "<html>maintenance</html>", false, true, null)]
    public void Refund_answers_are_told_apart(int status, string body, bool success, bool unknown, string? refundId)
    {
        var refund = GeideaHelper.ReadRefund((HttpStatusCode)status, body);

        Assert.Equal((success, unknown, refundId), (refund.Success, refund.OutcomeUnknown, refund.Id));
    }

    [Theory]
    [InlineData(200, "{\"orderId\":\"g1\",\"reason\":\"Cancelled By User\"}", true)]
    [InlineData(200, "{\"responseCode\":\"010\",\"detailedResponseCode\":\"001\"}", true)]
    [InlineData(200, "{\"responseCode\":\"800\",\"detailedResponseMessage\":\"Order is already completed\"}", false)]
    [InlineData(400, "{\"title\":\"invalid\"}", false)]
    [InlineData(200, "<html>maintenance</html>", false)]
    public void Cancel_answers_are_told_apart(int status, string body, bool success) =>
        Assert.Equal(success, GeideaHelper.ReadCancel((HttpStatusCode)status, body).Success);

    /// <summary>Tabby says CLOSED for a payment it has taken as well as for one that was cancelled.</summary>
    [Theory]
    [InlineData(200, "{\"status\":\"CREATED\",\"captures\":[]}", "open")]
    [InlineData(200, "{\"status\":\"AUTHORIZED\",\"captures\":[]}", "paid")]
    [InlineData(200, "{\"status\":\"authorized\"}", "paid")]
    [InlineData(200, "{\"status\":\"AUTHORIZED\",\"captures\":[{\"amount\":\"60.00\"}]}", "paid and taken")]
    [InlineData(200, "{\"status\":\"CLOSED\",\"captures\":[{\"amount\":\"100.00\"}]}", "paid and taken")]
    [InlineData(200, "{\"status\":\"CLOSED\"}", "paid and taken")]
    [InlineData(200, "{\"status\":\"CLOSED\",\"captures\":[]}", "failed")]
    [InlineData(200, "{\"status\":\"REJECTED\",\"captures\":[]}", "failed")]
    [InlineData(200, "{\"status\":\"EXPIRED\",\"captures\":[]}", "failed")]
    [InlineData(404, "{\"status\":\"error\",\"error\":\"no such payment\"}", "not found")]
    [InlineData(404, "<html>404 Not Found</html>", "no answer")]
    [InlineData(200, "<html>maintenance</html>", "no answer")]
    [InlineData(401, "{\"status\":\"error\",\"error\":\"not authorized\"}", "no answer")]
    public void Tabby_states_are_told_apart(int status, string body, string expected)
    {
        var payment = TappyHelper.ReadPayment((HttpStatusCode)status, body);

        Assert.Equal(expected, payment.NotFound ? "not found"
            : !payment.Success ? "no answer"
            : payment.IsPaid ? payment.IsCaptured ? "paid and taken" : "paid"
            : PaymentVerificationRules.TabbyIndicatesFailure(payment) ? "failed"
            : "open");
    }

    [Theory]
    [InlineData("\"353.50\"", "\"12\"")]
    [InlineData("353.5", "12")]
    public void Tabby_may_send_numbers_as_text(string amount, string reference)
    {
        var payment = TappyHelper.ReadPayment(
            HttpStatusCode.OK, $"{{\"status\":\"AUTHORIZED\",\"amount\":{amount},\"order\":{{\"reference_id\":{reference}}}}}");

        Assert.Equal((353.5m, "12"), (payment.Amount, payment.OrderReferenceId));
    }
}
