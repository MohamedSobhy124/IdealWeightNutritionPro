import { UI } from '../i18n/ui-text';
import { CartItem } from '../models/cart.models';
import { LocaleService } from '../services/locale.service';
import { formatIwnCurrency } from './iwn-currency';

/** "Price went up: was AED 60, now AED 100" for a line whose flash sale ended while it was in the cart. */
export function cartPriceChange(item: CartItem, locale: LocaleService): string {
  return locale
    .pick(UI.cartPriceWentUp.en, UI.cartPriceWentUp.ar)
    .replace('{old}', formatIwnCurrency(item.previousUnitPrice ?? item.unitPrice, locale))
    .replace('{new}', formatIwnCurrency(item.unitPrice, locale));
}
