import { IwnCurrencyLocale } from './iwn-currency';

export type IwnDateStyle = 'date' | 'long' | 'dateTime';

const DAY: Intl.DateTimeFormatOptions = { day: 'numeric', month: 'short', year: 'numeric' };
const FORMATS: Record<IwnDateStyle, Intl.DateTimeFormatOptions> = {
  date: DAY,
  long: { ...DAY, month: 'long' },
  dateTime: { ...DAY, hour: 'numeric', minute: '2-digit' },
};

const formatters = new Map<string, Intl.DateTimeFormat>();

function formatter(language: string, style: IwnDateStyle): Intl.DateTimeFormat {
  const key = `${language}|${style}`;
  let format = formatters.get(key);
  if (!format) formatters.set(key, (format = new Intl.DateTimeFormat(language, FORMATS[style])));
  return format;
}

/** A date in the reader's language. Empty for a missing or unreadable value. */
export function formatIwnDate(
  value: string | number | Date | null | undefined,
  locale: IwnCurrencyLocale,
  style: IwnDateStyle = 'date',
): string {
  if (value == null || value === '') return '';
  // A date without a time is that day here, not midnight in London.
  const date = new Date(typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value) ? `${value}T00:00:00` : value);
  if (Number.isNaN(date.getTime())) return '';
  return formatter(locale.locale() === 'ar' ? 'ar-AE' : 'en-AE', style).format(date);
}
