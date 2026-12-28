import { OrderLineInfo } from '../models/order.models';

/** The combo's name for a combo line, otherwise the product title. */
export function orderLineName(title: string, titleAr: string | null | undefined, line: OrderLineInfo, arabic: boolean): string {
  return (arabic ? line.comboNameAr : line.comboName) || line.comboName || (arabic && titleAr?.trim()) || title;
}

/** "Flavour: Chocolate / Size: 2 kg" for the option that was chosen, or null. */
export function chosenOption(item: Pick<OrderLineInfo, 'variantName' | 'variantNameAr'>, arabic: boolean): string | null {
  return (arabic ? item.variantNameAr : item.variantName) || item.variantName || null;
}

/** The name with the chosen option behind it, for places that have one line of text only. */
export function withOption(name: string, option: string | null): string {
  return option ? `${name} (${option})` : name;
}

/** {@link orderLineName} with the chosen option. A combo has none of its own. */
export function orderLineText(title: string, titleAr: string | null | undefined, line: OrderLineInfo, arabic: boolean): string {
  return withOption(orderLineName(title, titleAr, line, arabic), line.comboName ? null : chosenOption(line, arabic));
}
