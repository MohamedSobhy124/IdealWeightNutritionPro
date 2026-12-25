import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';
import { catchError, of, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export type StorefrontThemeId = 'none' | 'ramadan' | 'eid' | 'national-day' | 'summer' | 'new-year' | 'white-friday';

export interface StorefrontTheme {
  theme: StorefrontThemeId;
  updatedAt?: string | null;
}

export interface SeasonalThemeInfo {
  id: Exclude<StorefrontThemeId, 'none'>;
  icon: string;
  name: { en: string; ar: string };
  greeting: { en: string; ar: string };
}

/** Seasonal looks an admin can switch on; "none" is the normal storefront. */
export const SEASONAL_THEMES: readonly SeasonalThemeInfo[] = [
  { id: 'ramadan', icon: 'nightlight', name: { en: 'Ramadan', ar: 'رمضان' }, greeting: { en: 'Ramadan Kareem — stay strong through the holy month', ar: 'رمضان كريم — حافظ على طاقتك طوال الشهر الفضيل' } },
  { id: 'eid', icon: 'celebration', name: { en: 'Eid', ar: 'العيد' }, greeting: { en: 'Eid Mubarak from Ideal Weight Nutrition', ar: 'عيد مبارك من ايديال ويت للتغذية' } },
  { id: 'national-day', icon: 'flag', name: { en: 'UAE National Day', ar: 'اليوم الوطني الإماراتي' }, greeting: { en: 'Happy UAE National Day', ar: 'كل عام والإمارات بخير — عيد الاتحاد' } },
  { id: 'summer', icon: 'wb_sunny', name: { en: 'Summer', ar: 'الصيف' }, greeting: { en: 'Summer ready — hydrate and stay fit', ar: 'جاهز للصيف — حافظ على ترطيبك ولياقتك' } },
  { id: 'new-year', icon: 'auto_awesome', name: { en: 'New Year', ar: 'السنة الجديدة' }, greeting: { en: 'New year, new goals — start strong', ar: 'سنة جديدة وأهداف جديدة — ابدأ بقوة' } },
  { id: 'white-friday', icon: 'local_offer', name: { en: 'White Friday', ar: 'الجمعة البيضاء' }, greeting: { en: 'White Friday is here — see the offers', ar: 'الجمعة البيضاء بدأت — اكتشف العروض' } },
];

@Injectable({ providedIn: 'root' })
export class StorefrontThemeService {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly baseUrl = environment.apiBaseUrl;

  /** The active seasonal theme, or null for the normal look. */
  readonly active = signal<SeasonalThemeInfo | null>(null);

  load(): void {
    if (!this.browser) return;
    this.http
      .get<StorefrontTheme>(`${this.baseUrl}/content/storefront-theme`)
      .pipe(catchError(() => of(null)))
      .subscribe((res) => this.apply(res?.theme ?? 'none'));
  }

  getAdmin() {
    return this.http.get<StorefrontTheme>(`${this.baseUrl}/admin/storefront-theme`, { withCredentials: true });
  }

  setAdmin(theme: StorefrontThemeId) {
    return this.http
      .put<StorefrontTheme>(`${this.baseUrl}/admin/storefront-theme`, { theme }, { withCredentials: true })
      .pipe(tap((res) => this.apply(res.theme)));
  }

  private apply(theme: StorefrontThemeId): void {
    const info = SEASONAL_THEMES.find((t) => t.id === theme) ?? null;
    this.active.set(info);
    const root = this.document.documentElement;
    if (info) root.setAttribute('data-season', info.id);
    else root.removeAttribute('data-season');
    try {
      // Read by index.html on the next visit.
      if (info) localStorage.setItem('iwn-season', info.id);
      else localStorage.removeItem('iwn-season');
    } catch {
      /* storage unavailable (private mode) */
    }
  }
}
