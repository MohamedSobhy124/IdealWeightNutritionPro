import { OrderLineInfo } from './order.models';

export interface CreateReturnItemRequest {
  orderDetailId: number;
  quantity: number;
  itemReason?: string;
  itemCondition?: string;
}

export interface CreateReturnRequest {
  orderId: number;
  /** Guest orders: secure token from the order email link. */
  accessToken?: string | null;
  reason: string;
  additionalNotes?: string;
  items: CreateReturnItemRequest[];
}

export interface ReturnItem extends OrderLineInfo {
  id: number;
  orderDetailId: number;
  productId: number;
  productTitle: string;
  productTitleAr?: string | null;
  quantity: number;
  returnPrice: number;
  itemReason?: string;
  itemCondition?: string;
}

export interface ReturnRequest {
  id: number;
  orderId: number;
  status: string;
  requestDate: string;
  reason: string;
  additionalNotes?: string;
  rejectionReason?: string;
  refundAmount?: number;
  /** The promo discount already taken off the refund amount. */
  promoDiscount?: number | null;
  refundStatus?: string;
  items: ReturnItem[];
  /** Admin only: what can still be refunded on the order. */
  orderRefundableAmount?: number;
  /** Admin only: false when the refund can only be recorded, for example cash on delivery. */
  canSendRefund?: boolean;
  /** Admin only: the money is already back with the customer, but the return is not completed. */
  refundedAmount?: number | null;
}

export interface ReturnListItem {
  id: number;
  orderId: number;
  status: string;
  requestDate: string;
  customerEmail?: string;
  refundAmount?: number;
}

export interface RefundOrderRequest {
  refundAmount: number;
  reason?: string;
  /** The money was already given back another way: record it, send nothing. */
  recordOnly?: boolean;
  reference?: string;
  restock?: boolean;
  /** One value per form, so the same request sent twice makes one refund. */
  requestKey?: string;
}

export interface CompleteReturnRequest {
  /** True sends the money through the payment gateway; false records a refund made another way. */
  sendRefund: boolean;
  refundAmount?: number;
  refundTransactionId?: string;
}

export interface RefundOrderResponse {
  orderId: number;
  orderStatus: string;
  paymentStatus: string;
  refundAmount: number;
  gatewayRefundId?: string;
  message: string;
}
