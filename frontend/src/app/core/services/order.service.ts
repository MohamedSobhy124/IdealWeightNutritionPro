import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { Order, OrderSummary, TrackOrderRequest, TrackOrderResponse } from '../models/order.models';

@Injectable({ providedIn: 'root' })
export class OrderService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;
  private readonly httpOptions = { withCredentials: true };

  /** Signed-in owners need no token; guests pass the secure token from their order email link. */
  getOrder(orderId: number, token?: string | null) {
    let params = new HttpParams();
    if (token) {
      params = params.set('token', token);
    }
    return this.http.get<Order>(`${this.baseUrl}/orders/${orderId}`, {
      ...this.httpOptions,
      params,
    });
  }

  downloadInvoice(orderId: number, token?: string | null) {
    let params = new HttpParams();
    if (token) {
      params = params.set('token', token);
    }
    return this.http.get(`${this.baseUrl}/orders/${orderId}/invoice`, {
      ...this.httpOptions,
      params,
      responseType: 'blob',
    });
  }

  listMyOrders() {
    return this.http.get<OrderSummary[]>(`${this.baseUrl}/orders`, this.httpOptions);
  }

  /** Emails the secure order link if the order id + email match. The reply is the same either way. */
  resendOrderLink(request: TrackOrderRequest) {
    return this.http.post<TrackOrderResponse>(`${this.baseUrl}/orders/track`, request, this.httpOptions);
  }
}
