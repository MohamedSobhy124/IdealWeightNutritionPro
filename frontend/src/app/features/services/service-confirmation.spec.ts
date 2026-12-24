import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LocaleService } from '../../core/services/locale.service';
import { ServiceCheckoutService } from '../../core/services/service-checkout.service';
import { ServiceConfirmationComponent } from './service-confirmation.component';

/** SEC-18. */
describe('Service confirmation', () => {
  beforeEach(() => sessionStorage.clear());
  afterEach(() => sessionStorage.clear());

  function open(paymentKey?: string) {
    TestBed.configureTestingModule({
      imports: [ServiceConfirmationComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ purchaseId: 9 })), queryParamMap: of(convertToParamMap({})), snapshot: { queryParamMap: convertToParamMap({}) } } },
      ],
    });
    TestBed.inject(LocaleService).setLocale('en');
    TestBed.inject(ServiceCheckoutService).rememberPaymentKey(9, paymentKey);
    const fixture = TestBed.createComponent(ServiceConfirmationComponent);
    fixture.detectChanges();
    const call = TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/services/purchases/9/complete-payment'));
    return { call, text: () => (fixture.detectChanges(), (fixture.nativeElement as HTMLElement).textContent!) };
  }

  it('sends the proof this tab got when it made the purchase', () => {
    expect(open('key-9').call.request.body).toEqual({ paymentKey: 'key-9' });
  });

  it('explains to anyone else where the purchase can be seen, without calling it a failed payment', () => {
    const { call, text } = open();
    call.flush(null, { status: 403, statusText: 'x' });
    expect(text()).toContain('We can’t show this purchase here');
    expect(text()).toContain('Sign in');
    expect(text()).not.toContain('failed');
  });
});
