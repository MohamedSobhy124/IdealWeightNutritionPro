export type OrderOutcome = 'confirmed' | 'awaitingPayment' | 'paymentFailed' | 'cancelled' | 'paidAfterCancel' | 'returned';

export interface OrderOutcomeSource {
  orderStatus?: string | null;
  paymentStatus?: string | null;
  paymentMethod?: string | null;
}

/** What the customer should be told about an order. An unpaid order is not a confirmed one. */
export function orderOutcome(order: OrderOutcomeSource): OrderOutcome {
  const status = order.orderStatus || 'Pending';
  const payment = order.paymentStatus || 'Pending';

  if (status === 'Cancelled') {
    // The shop cancelled it while the customer was paying. Staff refund the payment by hand.
    if (payment === 'Paid' || payment === 'PartiallyRefunded') return 'paidAfterCancel';
    return payment === 'Rejected' ? 'paymentFailed' : 'cancelled';
  }
  if (status === 'Refunded' || status === 'Returned') return 'returned';
  if (payment === 'Rejected') return 'paymentFailed';
  // Cash orders are confirmed before they are paid.
  if (status === 'Pending' && (payment === 'Pending' || payment === 'Authorized') && order.paymentMethod !== 'COD') {
    return 'awaitingPayment';
  }
  return 'confirmed';
}
