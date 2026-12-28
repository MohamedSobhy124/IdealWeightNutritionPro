import { ListQuery } from '../utils/list-query';

export interface AdminServicePurchaseListItem {
  id: number;
  serviceSubscriptionId: number;
  serviceTitle: string;
  serviceTitleAr?: string | null;
  customerName: string;
  email?: string | null;
  phone?: string | null;
  /** After the discount, with VAT. */
  totalAmount: number;
  /** 0 until the payment is confirmed. */
  amountPaid: number;
  discountAmount: number;
  vatAmount: number;
  paymentStatus: string;
  serviceStatus: string;
  purchaseDate: string;
}

export interface AdminServicePurchaseDetail extends AdminServicePurchaseListItem {
  serviceOfferId?: number | null;
  /** What the customer is asked to pay online: all of it, or a first part for a service in the store. */
  amountRequested: number;
  paymentIntentId?: string | null;
  /** The number to look this payment up by in the payment provider's portal. */
  gatewayReference?: string | null;
  /** Set while the payment provider neither confirms nor refuses the payment. */
  paymentUnconfirmedSince?: string | null;
  sessionId?: string | null;
  offerSummary?: string | null;
  isGuest: boolean;
}

export interface AdminServicePurchaseListResponse {
  items: AdminServicePurchaseListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminServicePurchaseQuery extends ListQuery {
  paymentStatus?: string;
  serviceStatus?: string;
  dateFrom?: string;
  dateTo?: string;
}

export interface AdminServicePurchaseStatistics {
  all: number;
  pending: number;
  approved: number;
  rejected: number;
}

export interface UpdateAdminServicePurchaseRequest {
  paymentStatus?: string;
  serviceStatus?: string;
  amountPaid?: number;
}

export interface AdminServicePurchaseActionResponse {
  purchaseId: number;
  paymentStatus: string;
  serviceStatus: string;
  amountPaid: number;
  message: string;
}
