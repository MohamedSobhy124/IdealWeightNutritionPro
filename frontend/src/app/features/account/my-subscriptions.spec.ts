import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LocaleService } from '../../core/services/locale.service';
import { MySubscriptionsComponent } from './my-subscriptions.component';

/** PAY-21. */
describe('My subscriptions', () => {
  afterEach(() => TestBed.inject(LocaleService).setLocale('ar'));

  function card(purchase: object, lang: 'en' | 'ar' = 'en'): string {
    TestBed.configureTestingModule({
      imports: [MySubscriptionsComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    TestBed.inject(LocaleService).setLocale(lang);
    const fixture = TestBed.createComponent(MySubscriptionsComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne((r) => r.url.endsWith('/services/my-purchases'))
      .flush([
        {
          id: 9, serviceSubscriptionId: 2, serviceTitle: 'Sessions', serviceTitleAr: 'جلسات', serviceType: 'Offline',
          totalAmount: 5400, amountPaid: 5400, discountAmount: 0, paymentStatus: 'Approved', status: 'Active', purchaseDate: '2026-12-01T10:00:00',
          ...purchase,
        },
      ]);
    fixture.detectChanges();
    return (fixture.nativeElement as HTMLElement).querySelector('article')!.textContent!.replace(/\s+/g, ' ');
  }

  it('shows the price, what it was before the discount, and what is left for the appointment', () => {
    const text = card({ discountAmount: 3600, amountPaid: 540 });
    expect(text).toMatch(/AED 5,400\.00\s*AED 9,000\.00\s*− AED 3,600\.00/);
    expect(text).toContain('AED 540.00 paid. AED 4,860.00 is due at your appointment.');
  });

  it('says it in Arabic too', () => {
    expect(card({ amountPaid: 540 }, 'ar')).toContain('المتبقي عند الموعد');
  });

  it('leaves it out when nothing is due there', () => {
    for (const purchase of [{}, { amountPaid: 540, status: 'Cancelled' }, { amountPaid: 540, status: 'Expired' }, { amountPaid: 540, paymentStatus: 'Pending' }]) {
      expect(card(purchase)).not.toContain('appointment');
      TestBed.resetTestingModule();
    }
  });
});
