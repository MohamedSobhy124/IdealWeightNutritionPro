import { Order } from '../models/order.models';

const RETURNABLE_STATUSES = new Set(['shipped', 'outfordelivery', 'delivered']);

/**
 * Whether to offer "Request return". The API decides (status, return window, no open return);
 * the status check is only a fallback for responses that don't carry the flag.
 */
export function canRequestReturn(order: Pick<Order, 'orderStatus' | 'canRequestReturn'>): boolean {
  if (typeof order.canRequestReturn === 'boolean') {
    return order.canRequestReturn;
  }
  return RETURNABLE_STATUSES.has(order.orderStatus?.trim().toLowerCase() ?? '');
}
