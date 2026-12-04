/** Price bands (AED) shared by the shop filter rail and the homepage "Shop by price" tiles. */
export interface PriceBand {
  min: string;
  max: string;
}

export const PRICE_BANDS: readonly PriceBand[] = [
  { min: '', max: '50' },
  { min: '50', max: '100' },
  { min: '100', max: '200' },
  { min: '200', max: '' },
];

export const PRICE_BAND_COPY = {
  currency: { en: 'AED', ar: 'د.إ' },
  under: { en: 'Under', ar: 'أقل من' },
} as const;

/** "Under 50 AED", "50–100 AED", "200+ AED" in the given language. */
export function priceBandLabel(min: string, max: string, pick: (en: string, ar: string) => string): string {
  const currency = pick(PRICE_BAND_COPY.currency.en, PRICE_BAND_COPY.currency.ar);
  if (min && max) return `${min}–${max} ${currency}`;
  if (max) return `${pick(PRICE_BAND_COPY.under.en, PRICE_BAND_COPY.under.ar)} ${max} ${currency}`;
  return `${min}+ ${currency}`;
}

/** Query params for a band, as the shop page reads them. */
export function priceBandParams(band: PriceBand): Record<string, string> {
  const params: Record<string, string> = {};
  if (band.min) params['minPrice'] = band.min;
  if (band.max) params['maxPrice'] = band.max;
  return params;
}
