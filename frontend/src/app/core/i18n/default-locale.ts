/**
 * Locale rendered when nothing else decides it (no `?culture=` query, no stored preference).
 * The `smarterasp-en` build replaces this file with `default-locale.en.ts` so the English
 * prerender pass emits English HTML for the `?culture=en` alternates.
 */
export const DEFAULT_LOCALE: 'ar' | 'en' = 'ar';
