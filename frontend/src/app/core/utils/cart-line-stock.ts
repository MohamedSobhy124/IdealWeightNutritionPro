import { CartItem } from '../models/cart.models';

/** 'out': none left. 'over': some left, but fewer than the cart asks for. Checkout accepts only 'ok'. */
export type CartLineStock = 'ok' | 'out' | 'over';

export function cartLineStock(item: Pick<CartItem, 'inStock' | 'quantity' | 'maxQuantity'>): CartLineStock {
  if (item.maxQuantity <= 0) return 'out';
  if (item.quantity > item.maxQuantity) return 'over';
  return item.inStock ? 'ok' : 'out';
}

/** One step down, or straight to what is left when the line asks for more than that. */
export function oneFewer(item: Pick<CartItem, 'quantity' | 'maxQuantity'>): number {
  return item.maxQuantity > 0 ? Math.min(item.quantity - 1, item.maxQuantity) : item.quantity - 1;
}
