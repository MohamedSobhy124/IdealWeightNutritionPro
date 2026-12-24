import { ProductListItem } from '../models/catalogue.models';
import { FlashSaleProductPrice } from '../models/flash-sale.models';

export interface ProductCardPricing {
  price: number;
  listPrice: number;
  isFlashSale: boolean;
}

/**
 * The running flash price of a product (or of one variant), or null when none is below `price`.
 * Same rule as the cart on the server: the lowest one wins, and a sale item without a variant
 * counts for every variant.
 */
export function flashPriceFor(
  productId: number,
  variantId: number | null | undefined,
  price: number,
  flashPrices: FlashSaleProductPrice[]
): FlashSaleProductPrice | null {
  let best: FlashSaleProductPrice | null = null;
  for (const flash of flashPrices) {
    if (flash.productId !== productId) continue;
    if (flash.productVariantId && flash.productVariantId !== variantId) continue;
    if (flash.flashSalePrice < (best?.flashSalePrice ?? price)) best = flash;
  }
  return best;
}

export function resolveProductCardPricing(
  product: Pick<ProductListItem, 'id' | 'price' | 'listPrice' | 'displayVariantId'>,
  flashPrices: FlashSaleProductPrice[]
): ProductCardPricing {
  const listPrice = product.listPrice > 0 ? product.listPrice : product.price;
  const flash = flashPriceFor(product.id, product.displayVariantId, product.price, flashPrices);
  if (!flash) return { price: product.price, listPrice, isFlashSale: false };
  return { price: flash.flashSalePrice, listPrice: Math.max(listPrice, product.price), isFlashSale: true };
}

/** Products with the price that the cart will charge for them. */
export function withFlashPrices(
  products: ProductListItem[],
  flashPrices: FlashSaleProductPrice[]
): (ProductListItem & ProductCardPricing)[] {
  return products.map((product) => ({ ...product, ...resolveProductCardPricing(product, flashPrices) }));
}
