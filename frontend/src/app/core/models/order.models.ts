export interface OrderSummary {
  id: number;
  orderDate: string;
  orderStatus: string;
  paymentStatus: string;
  orderTotal: number;
  /** Server decision: a return can be requested right now (status, return window, no open return). */
  canRequestReturn?: boolean;
  returnDeadline?: string | null;
}

export interface OrderLine {
  orderDetailId?: number;
  productId: number;
  /** Variant bought (variable products). */
  productVariantId?: number | null;
  title: string;
  slug: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface Order {
  id: number;
  orderDate: string;
  orderStatus: string;
  paymentStatus: string;
  paymentMethod?: string;
  orderTotal: number;
  orderSubtotal?: number;
  shipping: number;
  name: string;
  email?: string;
  phoneNumber: string;
  streetAddress: string;
  city: string;
  area?: string;
  items: OrderLine[];
  /** Server decision: a return can be requested right now (status, return window, no open return). */
  canRequestReturn?: boolean;
  returnDeadline?: string | null;
}

export interface TrackOrderRequest {
  orderId: number;
  email: string;
}

export interface TrackOrderResponse {
  message: string;
}
