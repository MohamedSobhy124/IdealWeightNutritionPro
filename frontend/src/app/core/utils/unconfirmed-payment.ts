import { formatDate } from '@angular/common';

/** Fills the `paymentUnconfirmed` text: which provider, since when, and the number to look up there. */
export function unconfirmedPaymentText(template: string, method: string, since: string, reference: string | number): string {
  return template
    .replaceAll('{method}', method)
    .replace('{since}', formatDate(since, 'd/M/y HH:mm', 'en-US'))
    .replace('{reference}', String(reference));
}
