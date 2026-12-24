import { ProductListItem } from '../models/catalogue.models';
import { flashPriceFor, resolveProductCardPricing, withFlashPrices } from './product-card-pricing';

/** Must give the price the cart charges (FlashPrices.Best on the server). */
describe('Flash prices', () => {
  const flash = (productId: number, flashSalePrice: number, productVariantId: number | null = null) => ({ productId, productVariantId, flashSalePrice });

  it('takes the lowest price of the product', () => {
    expect(flashPriceFor(1, null, 100, [flash(1, 70), flash(1, 60), flash(2, 10)])?.flashSalePrice).toBe(60);
  });

  it('counts a sale item without a variant for every variant, and a variant item only for that one', () => {
    const prices = [flash(1, 80), flash(1, 60, 11)];
    expect(flashPriceFor(1, 11, 100, prices)?.flashSalePrice).toBe(60);
    expect(flashPriceFor(1, 12, 100, prices)?.flashSalePrice).toBe(80);
  });

  it('ignores a sale price that is not lower', () => {
    expect(flashPriceFor(1, null, 50, [flash(1, 50)])).toBeNull();
  });

  it('strikes through the normal price when there is no higher list price', () => {
    const product = { id: 1, price: 100, listPrice: 0 } as ProductListItem;
    expect(resolveProductCardPricing(product, [flash(1, 60)])).toEqual({ price: 60, listPrice: 100, isFlashSale: true });
    expect(withFlashPrices([product], [])[0].isFlashSale).toBeFalse();
  });
});
