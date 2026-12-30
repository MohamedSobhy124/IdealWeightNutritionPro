import { ProductListItem } from '../models/catalogue.models';

export interface ProductType {
  key: string;
  en: string;
  ar: string;
  /** Words the shop search looks for in the English and Arabic titles. */
  termEn: string;
  termAr: string;
}

export interface ResolvedProductType extends ProductType {
  product: ProductListItem;
}

/** Product types that shoppers ask for by name. The Arabic words are spelled as in the product titles. */
const PRODUCT_TYPES: readonly ProductType[] = [
  { key: 'whey', en: 'Whey', ar: 'واي بروتين', termEn: 'whey', termAr: 'واى' },
  { key: 'creatine', en: 'Creatine', ar: 'كرياتين', termEn: 'creatine', termAr: 'كرياتين' },
  { key: 'collagen', en: 'Collagen', ar: 'كولاجين', termEn: 'collagen', termAr: 'كولاجين' },
  { key: 'amino', en: 'Amino acids', ar: 'أحماض أمينية', termEn: 'amino', termAr: 'امينو' },
  { key: 'electrolyte', en: 'Electrolytes', ar: 'إلكتروليت', termEn: 'electrolyte', termAr: 'إلكتروليت' },
  { key: 'glutamine', en: 'Glutamine', ar: 'جلوتامين', termEn: 'glutamine', termAr: 'جلوتامين' },
  { key: 'bar', en: 'Protein bars', ar: 'بروتين بار', termEn: 'protein bar', termAr: 'بروتين بار' },
  { key: 'wafer', en: 'Wafers', ar: 'ويفر', termEn: 'wafer', termAr: 'ويفر' },
  { key: 'oats', en: 'Protein oats', ar: 'شوفان بروتين', termEn: 'oats', termAr: 'شوفان' },
];

/** Only types with a product in stock, so a link never opens an empty list. */
export function resolveProductTypes(products: readonly ProductListItem[], limit = 8): ResolvedProductType[] {
  const inStock = products.filter((p) => p.inStock && p.imageUrl);
  const resolved: ResolvedProductType[] = [];
  for (const type of PRODUCT_TYPES) {
    const product = inStock.find(
      (p) => (p.title ?? '').toLowerCase().includes(type.termEn) && (p.titleAr ?? '').includes(type.termAr),
    );
    if (product) resolved.push({ ...type, product });
  }
  return resolved.slice(0, limit);
}
