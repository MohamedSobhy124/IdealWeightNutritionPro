import { OrderLineInfo } from '../models/order.models';

/** The combo's name for a combo line, otherwise the product title. */
export function orderLineName(title: string, titleAr: string | null | undefined, line: OrderLineInfo, arabic: boolean): string {
  return (arabic ? line.comboNameAr : line.comboName) || line.comboName || (arabic && titleAr?.trim()) || title;
}
