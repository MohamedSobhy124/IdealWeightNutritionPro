import { Pipe, PipeTransform, inject } from '@angular/core';
import { LocaleService } from '../services/locale.service';
import { formatIwnCurrency } from '../utils/iwn-currency';

/**
 * Not pure: a pure pipe only runs again when the amount changes, so prices kept the old
 * currency text after a language switch. The last result is kept, so a check costs nothing.
 */
@Pipe({ name: 'iwnCurrency', standalone: true, pure: false })
export class IwnCurrencyPipe implements PipeTransform {
  private readonly locale = inject(LocaleService);
  private lastValue: number | null | undefined;
  private lastLocale: string | null = null;
  private lastText = '';

  transform(value: number | null | undefined): string {
    const locale = this.locale.locale();
    if (locale !== this.lastLocale || !Object.is(value, this.lastValue)) {
      this.lastText = formatIwnCurrency(value, this.locale);
      this.lastValue = value;
      this.lastLocale = locale;
    }
    return this.lastText;
  }
}
