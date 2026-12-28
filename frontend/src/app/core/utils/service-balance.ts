import { UI } from '../i18n/ui-text';
import { ServicePurchaseSummary } from '../models/service-purchase.models';
import { LocaleService } from '../services/locale.service';
import { formatIwnCurrency } from './iwn-currency';

/** "AED 150.00 paid. AED 1,350.00 is due at your appointment."; null when nothing is left to pay there. */
export function serviceBalance(purchase: ServicePurchaseSummary, locale: LocaleService): string | null {
  const rest = purchase.totalAmount - purchase.amountPaid;
  if (rest < 0.005 || purchase.paymentStatus !== 'Approved' || !['Active', 'Pending'].includes(purchase.status)) return null;
  const amount = (value: number) => formatIwnCurrency(value, locale).replace(' ', '\u00a0');
  return locale
    .pick(UI.serviceBalance.en, UI.serviceBalance.ar)
    .replace('{paid}', amount(purchase.amountPaid))
    .replace('{rest}', amount(rest));
}
