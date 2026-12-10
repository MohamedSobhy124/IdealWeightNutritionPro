import { ProductListItem } from '../models/catalogue.models';
import { LocaleService } from '../services/locale.service';

export interface ProductOptionChips {
  chips: string[];
  more: number;
  label: string | null;
}

const NONE: ProductOptionChips = { chips: [], more: 0, label: null };

/**
 * Chips for a product card from the list API's option preview: up to three
 * values of the first option (e.g. flavours) and "+N" for the rest.
 */
export function productOptionChips(product: ProductListItem, locale: LocaleService, max = 3): ProductOptionChips {
  const preview = product.optionPreview;
  if (!preview || preview.values.length < 2) return NONE;
  const chips = preview.values.slice(0, max).map((v) => locale.pick(v.value, v.valueAr || v.value));
  const more = Math.max(0, preview.totalValues - chips.length);
  const name = locale.pick(preview.name, preview.nameAr || preview.name);
  const tail = more > 0 ? ` +${more}` : '';
  return { chips, more, label: `${name}: ${chips.join(', ')}${tail}` };
}
