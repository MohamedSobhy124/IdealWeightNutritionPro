import { OrderLineInfo } from '../models/order.models';

/** The combo's name for a combo line, otherwise the product title. */
export function orderLineName(title: string, line: OrderLineInfo, arabic: boolean): string {
  return (arabic ? line.comboNameAr : line.comboName) || line.comboName || title;
}
