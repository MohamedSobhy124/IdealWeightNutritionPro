import { ProductDetail } from '../models/catalogue.models';

/** Option id to the chosen value id. */
export type VariantSelection = Record<number, number>;
type Variants = Pick<ProductDetail, 'options' | 'variants'>;

/** 'soldOut' can still be chosen, to be told when it is back. 'none': no variant has this value. */
export type OptionValueState = 'available' | 'soldOut' | 'none';

/** Whether a value can be bought, together with the rest of the choice where that combination exists. */
export function optionValueState(product: Variants, selection: VariantSelection, optionId: number, valueId: number): OptionValueState {
  const chosen = selection[optionId] === valueId;
  const target = findVariant(product, chosen ? selection : chooseOptionValue(product, selection, optionId, valueId));
  if (!target) return 'none';
  return target.stockQuantity > 0 ? 'available' : 'soldOut';
}

/**
 * The choice after picking a value. The rest of the choice stays when that combination exists, in
 * stock or not; otherwise the other options move to the closest combination that does, in stock first.
 * Picking the chosen value again takes it out, when there is a variant without it.
 */
export function chooseOptionValue(product: Variants, selection: VariantSelection, optionId: number, valueId: number): VariantSelection {
  if (selection[optionId] === valueId) {
    const { [optionId]: _, ...rest } = selection;
    return Object.keys(rest).length && findVariant(product, rest) ? rest : selection;
  }
  const wanted = { ...selection, [optionId]: valueId };
  if (findVariant(product, wanted)) return wanted;

  const kept = (ids: number[]) => Object.values(wanted).filter((id) => ids.includes(id)).length;
  const closest = product.variants
    .filter((variant) => variant.optionValueIds.includes(valueId))
    .sort((a, b) => Number(b.stockQuantity > 0) - Number(a.stockQuantity > 0) || kept(b.optionValueIds) - kept(a.optionValueIds))[0];
  return closest ? selectionOf(product, closest.optionValueIds) : wanted;
}

export function selectionOf(product: Variants, valueIds: number[]): VariantSelection {
  const selection: VariantSelection = {};
  for (const option of product.options) {
    const value = option.values.find((entry) => valueIds.includes(entry.id));
    if (value) selection[option.id] = value.id;
  }
  return selection;
}

/**
 * The variant with exactly this choice, or null when it is not made. Some products have variants that
 * leave an option out (a flavour without a size): those are bought with that option not chosen.
 */
export function findVariant(product: Variants, selection: VariantSelection): ProductDetail['variants'][number] | null {
  const ids = Object.values(selection);
  return (
    product.variants.find((variant) => variant.optionValueIds.length === ids.length && ids.every((id) => variant.optionValueIds.includes(id))) ?? null
  );
}
