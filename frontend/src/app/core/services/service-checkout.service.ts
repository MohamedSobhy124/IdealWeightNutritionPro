import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import {
  CreateServicePurchaseRequest,
  CreateServicePurchaseResponse,
  ServiceCheckoutQuoteRequest,
  ServiceCheckoutQuoteResponse,
} from '../models/service-checkout.models';
import { CheckoutEmailStatusResponse, PaymentMethodsResponse } from '../models/checkout.models';

/** What happened to the guest's account at purchase; survives the trip through a hosted payment page. */
export interface ServiceAccountOutcome {
  accountCreated: boolean;
  accountLinked: boolean;
}

const PAYMENT_KEY = (purchaseId: number) => `iwn_service_payment_${purchaseId}`;
const ACCOUNT_OUTCOME_KEY = (purchaseId: number) => `iwn_service_account_${purchaseId}`;

@Injectable({ providedIn: 'root' })
export class ServiceCheckoutService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;
  private readonly httpOptions = { withCredentials: true };

  getQuote(request: ServiceCheckoutQuoteRequest) {
    return this.http.post<ServiceCheckoutQuoteResponse>(
      `${this.baseUrl}/services/checkout/quote`,
      request,
      this.httpOptions
    );
  }

  sendOtp(email: string) {
    return this.http.post<{ message: string }>(
      `${this.baseUrl}/services/checkout/otp`,
      { email },
      this.httpOptions
    );
  }

  /** Whether a registered account already uses this email (offer sign-in / linking instead of a new account). */
  emailStatus(email: string) {
    return this.http.post<CheckoutEmailStatusResponse>(
      `${this.baseUrl}/services/checkout/email-status`,
      { email },
      this.httpOptions
    );
  }

  verifyOtp(email: string, otp: string) {
    return this.http.post<{ isValid: boolean; message?: string }>(
      `${this.baseUrl}/services/checkout/verify-otp`,
      { email, otp },
      this.httpOptions
    );
  }

  getPaymentMethods(total: number) {
    const params = new HttpParams().set('total', total.toString());
    return this.http.get<PaymentMethodsResponse>(
      `${this.baseUrl}/services/checkout/payment-methods`,
      { ...this.httpOptions, params }
    );
  }

  purchase(serviceId: number, request: CreateServicePurchaseRequest) {
    return this.http.post<CreateServicePurchaseResponse>(
      `${this.baseUrl}/services/${serviceId}/purchase`,
      request,
      this.httpOptions
    );
  }

  rememberAccountOutcome(purchaseId: number, outcome: ServiceAccountOutcome): void {
    if (!outcome.accountCreated && !outcome.accountLinked) return;
    try {
      sessionStorage.setItem(ACCOUNT_OUTCOME_KEY(purchaseId), JSON.stringify(outcome));
    } catch {
      // Storage unavailable (SSR, private mode): the confirmation just omits the note.
    }
  }

  /** Read once: the note shows on the first confirmation view only. */
  takeAccountOutcome(purchaseId: number): ServiceAccountOutcome | null {
    try {
      const raw = sessionStorage.getItem(ACCOUNT_OUTCOME_KEY(purchaseId));
      if (!raw) return null;
      sessionStorage.removeItem(ACCOUNT_OUTCOME_KEY(purchaseId));
      const parsed = JSON.parse(raw) as Partial<ServiceAccountOutcome>;
      return { accountCreated: !!parsed.accountCreated, accountLinked: !!parsed.accountLinked };
    } catch {
      return null;
    }
  }

  /** The proof that this tab made the purchase. The API asks guests for it. */
  rememberPaymentKey(purchaseId: number, key: string | null | undefined): void {
    if (!key) return;
    try {
      sessionStorage.setItem(PAYMENT_KEY(purchaseId), key);
    } catch {
      // Storage unavailable: a signed-in customer can still see the purchase.
    }
  }

  private paymentKey(purchaseId: number): string | undefined {
    try {
      return sessionStorage.getItem(PAYMENT_KEY(purchaseId)) ?? undefined;
    } catch {
      return undefined;
    }
  }

  completePayment(purchaseId: number) {
    return this.http.post<{ purchaseId: number; isPaid: boolean; message?: string }>(
      `${this.baseUrl}/services/purchases/${purchaseId}/complete-payment`,
      { paymentKey: this.paymentKey(purchaseId) },
      this.httpOptions
    );
  }
}
