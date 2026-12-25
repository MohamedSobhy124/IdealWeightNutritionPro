import { Pipe, PipeTransform, inject } from '@angular/core';
import { LocaleService } from '../services/locale.service';
import { IwnDateStyle, formatIwnDate } from '../utils/iwn-date';

/** Not pure, so a date on screen follows when the reader changes the language. */
@Pipe({ name: 'iwnDate', standalone: true, pure: false })
export class IwnDatePipe implements PipeTransform {
  private readonly locale = inject(LocaleService);

  transform(value: string | number | Date | null | undefined, style: IwnDateStyle = 'date'): string {
    return formatIwnDate(value, this.locale, style);
  }
}
