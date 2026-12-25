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

/** One product inside a combo. */
export interface OrderLineContent {
  productId: number;
  title: string;
  titleAr?: string | null;
  variantName?: string | null;
  variantNameAr?: string | null;
  quantity: number;
}

/** What makes an order line more than its product: the variant, or the combo and what is in it. */
export interface OrderLineInfo {
  variantName?: string | null;
  variantNameAr?: string | null;
  comboName?: string | null;
  comboNameAr?: string | null;
  contents?: OrderLineContent[];
}

export interface OrderLine extends OrderLineInfo {
  orderDetailId?: number;
  productId: number;
  /** Variant bought (variable products). */
  productVariantId?: number | null;
  /** The combo this line is, so the same combo can be ordered again. */
  comboOfferId?: number | null;
  title: string;
  titleAr?: string | null;
  slug: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  /** The part of the promo discount on this line. A return gives back the line without it. */
  promoDiscount?: number;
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
