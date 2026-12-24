import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { FlashSaleDetail, FlashSaleProductPrice, FlashSaleSummary } from '../models/flash-sale.models';

@Injectable({ providedIn: 'root' })
export class FlashSaleService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  listActive() {
    return this.http.get<FlashSaleSummary[]>(`${this.baseUrl}/flash-sales`);
  }

  /** `fresh` bypasses the SSR/prerender HTTP transfer cache (live price & stock). */
  getActive(id: number, fresh = false) {
    return this.http.get<FlashSaleDetail>(`${this.baseUrl}/flash-sales/${id}`, { transferCache: !fresh });
  }

  listProductPrices(fresh = false) {
    return this.http.get<FlashSaleProductPrice[]>(`${this.baseUrl}/flash-sales/product-prices`, { transferCache: !fresh });
  }
}
