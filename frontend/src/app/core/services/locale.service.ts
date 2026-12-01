import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { DEFAULT_LOCALE } from '../i18n/default-locale';

export type AppLocale = 'en' | 'ar';

const STORAGE_KEY = 'iwn-locale';

@Injectable({ providedIn: 'root' })
export class LocaleService {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);

  readonly locale = signal<AppLocale>(this.readInitial());
  readonly isArabic = computed(() => this.locale() === 'ar');

  constructor() {
    // Also runs on the server so prerendered/SSR HTML carries the right lang/dir.
    this.applyDocument(this.locale());
  }

  pick(en: string, ar?: string | null): string {
    if (this.isArabic() && ar && ar.trim()) return ar;
    return en;
  }

  setLocale(locale: AppLocale): void {
    this.locale.set(locale);
    if (isPlatformBrowser(this.platformId)) {
      try {
        localStorage.setItem(STORAGE_KEY, locale);
      } catch {
        /* storage unavailable (private mode) */
      }
    }
    this.applyDocument(locale);
  }

  toggle(): void {
    this.setLocale(this.locale() === 'ar' ? 'en' : 'ar');
  }

  /**
   * Priority: explicit `?culture=` (the indexable English alternate), then the stored
   * preference (browser only), then the build default.
   */
  private readInitial(): AppLocale {
    const fromQuery = this.queryCulture();
    if (fromQuery) return fromQuery;
    if (!isPlatformBrowser(this.platformId)) {
      return DEFAULT_LOCALE;
    }
    try {
      const stored = localStorage.getItem(STORAGE_KEY);
      if (stored === 'en' || stored === 'ar') {
        return stored;
      }
    } catch {
      /* storage unavailable */
    }
    return DEFAULT_LOCALE;
  }

  private queryCulture(): AppLocale | null {
    try {
      const search = this.document.location?.search ?? '';
      const culture = new URLSearchParams(search).get('culture');
      return culture === 'en' || culture === 'ar' ? culture : null;
    } catch {
      return null;
    }
  }

  private applyDocument(locale: AppLocale): void {
    const root = this.document.documentElement;
    if (!root) return;
    root.setAttribute('lang', locale);
    root.setAttribute('dir', locale === 'ar' ? 'rtl' : 'ltr');
  }
}
