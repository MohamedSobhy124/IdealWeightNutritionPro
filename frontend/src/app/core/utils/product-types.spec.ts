import { ProductListItem } from '../models/catalogue.models';
import { resolveProductTypes } from './product-types';

describe('resolveProductTypes', () => {
  const product = (title: string, titleAr: string, inStock = true) =>
    ({ id: 1, slug: 'x', title, titleAr, inStock, imageUrl: '/x.webp' }) as ProductListItem;

  it('keeps only types with a product in stock that both languages find', () => {
    const types = resolveProductTypes([
      product('Creatine Monohydrate', 'كرياتين مونوهيدرات'),
      product('Marine Collagen', 'كولاجين بحرى', false),
      product('Gold Whey', 'بروتين'),
    ]);
    expect(types.map((t) => t.key)).toEqual(['creatine']);
  });
});
