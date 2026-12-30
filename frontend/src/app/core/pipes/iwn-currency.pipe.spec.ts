import { TestBed } from '@angular/core/testing';
import { UiPriceComponent } from '../../shared/ui/ui-price.component';
import { LocaleService } from '../services/locale.service';

describe('IwnCurrencyPipe', () => {
  let stored: string | null;
  let before: 'en' | 'ar';
  beforeEach(() => {
    stored = localStorage.getItem('iwn-locale');
    before = TestBed.inject(LocaleService).locale();
  });
  afterEach(() => {
    TestBed.inject(LocaleService).setLocale(before);
    if (stored === null) localStorage.removeItem('iwn-locale');
    else localStorage.setItem('iwn-locale', stored);
  });

  it('changes the currency text with the language, and follows a new amount', () => {
    const locale = TestBed.inject(LocaleService);
    locale.setLocale('en');
    const fixture = TestBed.createComponent(UiPriceComponent);
    fixture.componentRef.setInput('price', 100);
    fixture.detectChanges();
    const text = () => (fixture.nativeElement as HTMLElement).textContent;
    expect(text()).toContain('AED');
    locale.setLocale('ar');
    fixture.detectChanges();
    expect(text()).toContain('د.إ');
    expect(text()).not.toContain('AED');
    fixture.componentRef.setInput('price', 250);
    fixture.detectChanges();
    expect(text()).toMatch(/250|٢٥٠/);
  });
});
