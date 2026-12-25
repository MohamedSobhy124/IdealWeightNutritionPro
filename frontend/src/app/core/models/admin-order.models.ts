import { ListQuery } from '../utils/list-query';
import { OrderLine } from './order.models';

export interface AdminOrderListItem {
  id: number;
  orderDate: string;
  customerName: string;
  email?: string;
  orderStatus: string;
  paymentStatus: string;
  orderTotal: number;
  city: string;
  isGuestOrder: boolean;
}

export interface AdminOrderQuery extends ListQuery {
  status?: string;
  paymentStatus?: string;
  paymentMethod?: string;
  dateFrom?: string;
  dateTo?: string;
}

export interface AdminOrderListResponse {
  items: AdminOrderListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminOrderDetail {
  id: number;
  orderDate: string;
  shippingDate?: string;
  orderStatus: string;
  paymentStatus: string;
  paymentMethod?: string;
  orderTotal: number;
  orderSubtotal?: number;
  discountAmount?: number;
  promoCodeText?: string;
  shipping: number;
  name: string;
  email?: string;
  phoneNumber: string;
  streetAddress: string;
  city: string;
  area?: string;
  trackingNumber?: string;
  carrier?: string;
  isGuestOrder: boolean;
  items: (OrderLine & {
    /** Units that were already sold when the payment arrived. */
    stockShort?: number;
  })[];
  /** The steps the API accepts right now. The API holds the rules; the screen only shows them. */
  allowedActions: AdminOrderAction[];
  refundedAmount: number;
  refundableAmount: number;
  /** False when a refund can only be recorded, for example cash on delivery. */
  canSendRefund: boolean;
  /** Set while the payment provider neither confirms nor refuses the payment. */
  paymentUnconfirmedSince?: string;
  /** The goods left the store: staff choose whether a full refund returns them to stock. */
  askRestock: boolean;
  refunds: AdminOrderRefund[];
}

export type AdminOrderAction =
  | 'startProcessing'
  | 'ship'
  | 'deliver'
  | 'collectCash'
  | 'cancel'
  | 'forceComplete'
  | 'forceCancel'
  | 'editItems'
  | 'refund';

export interface AdminOrderRefund {
  id: number;
  amount: number;
  status: 'Processing' | 'NeedsCheck' | 'Succeeded' | 'Failed';
  recordedOnly: boolean;
  returnRequestId?: number;
  gatewayRefundId?: string;
  reason?: string;
  note?: string;
  createdByEmail?: string;
  createdAt: string;
}

export interface ShipOrderRequest {
  carrier: string;
  trackingNumber: string;
}

export interface AdminOrderActionResponse {
  orderId: number;
  orderStatus: string;
  paymentStatus: string;
  message: string;
}

export interface ForceOrderActionRequest {
  reason?: string;
}

export interface UpdateOrderLineRequest {
  orderDetailId: number;
  quantity: number;
  unitPrice: number;
}

export interface UpdateOrderDetailsRequest {
  name: string;
  phoneNumber: string;
  streetAddress: string;
  city: string;
  area?: string;
  carrier?: string;
  trackingNumber?: string;
}

export interface AdminOrderStatistics {
  all: number;
  /** Paid, company account and cash orders nobody started on yet. */
  readyToProcess: number;
  pending: number;
  approved: number;
  processing: number;
  shipped: number;
  delivered: number;
  cancelled: number;
  /** Return requested or approved, returned, and refunded. */
  returned: number;
}

export interface AdminOrderAuditLog {
  id: number;
  orderHeaderId: number;
  action: string;
  actionDetails?: string;
  performedByUserId?: string;
  performedByUserEmail?: string;
  oldOrderStatus?: string;
  newOrderStatus?: string;
  oldPaymentStatus?: string;
  newPaymentStatus?: string;
  actionDate: string;
  ipAddress?: string;
  userAgent?: string;
}
