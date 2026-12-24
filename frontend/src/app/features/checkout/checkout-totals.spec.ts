import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { cartPriceChange } from '../../core/utils/cart-price-change';
import { CartItem } from '../../core/models/cart.models';
import { LocaleService } from '../../core/services/locale.service';
import { ServiceCheckoutPageComponent } from '../services/service-checkout-page.component';
import { CheckoutPageComponent } from './checkout-page.component';

const api = environment.apiBaseUrl;
const refused = { errors: { generalErrors: ['The total has changed.'] } };

/** The customer pays only a total that was on the screen (PAY-20, CUS-03). */
describe('Checkout totals', () => {
  let http: HttpTestingController;

  beforeEach(() => sessionStorage.clear());
  afterEach(() => sessionStorage.clear());

  function open<T>(component: Type<T>) {
    TestBed.configureTestingModule({
      imports: [component],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ id: 5 })), queryParamMap: of(convertToParamMap({})) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  /** Answers every open request whose address contains `part`. */
  function answer(part: string, body: object, status = 200) {
    const calls = http.match((r) => r.url.includes(part));
    calls.forEach((c) => c.flush(body, { status, statusText: String(status) }));
    return calls;
  }

  it('sends the total on the screen and shows the new one when the order is refused', () => {
    const page = open(CheckoutPageComponent);
    const cart = (total: number) => ({ items: [{ lineId: 'a' }], subtotal: total, discount: 0, total });
    answer('/cart', cart(60));
    answer('/cities', [{ id: 1, name: 'Dubai', emirate: 'Dubai', deliveryCharge: 20 }]);
    Object.assign(page, { name: 'A', email: 'a@example.test', phone: '0500000000', street: 'x', cityId: 1, otp: '1234' });
    page['codeVerifiedFor'].set('a@example.test');
    page.onCityChange(1);
    answer('remote-areas', []);
    answer('shipping-quote', { subtotal: 60, discount: 0, shipping: 20, total: 80 });
    answer('payment-methods', { methods: [{ id: 'Geidea', label: 'Card', available: true }] });

    page.submit();
    // The sale ends just now: the cart read before ordering already has the new price.
    answer('/cart', cart(100));
    const [order] = http.match((r) => r.method === 'POST' && r.url.endsWith('/checkout'));
    expect(order.request.body.expectedTotal).toBe(80);
    order.flush(refused, { status: 400, statusText: 'Bad Request' });
    answer('/cart', cart(100));
    const quotes = http.match((r) => r.url.includes('quote'));
    expect(quotes.length).toBe(1);
    quotes[0].flush({ subtotal: 100, discount: 0, deliveryCharge: 20, total: 120 });

    expect(page.orderTotal()).toBe(120);
    expect(page.error()).toBe('The total has changed.');
    expect(page.submitting()).toBeFalse();
  });

  function serviceQuote(amountToPay: number, appliedPromoCode: string | null, promoMessage: string | null = null) {
    return { listPrice: 200, totalAmount: amountToPay, amountToPay, discountAmount: 200 - amountToPay, isFree: false, appliedPromoCode, promoMessage };
  }

  it('checks a typed service code before going on, and stays when it does not apply', () => {
    const page = open(ServiceCheckoutPageComponent);
    answer(`${api}/services/5`, { id: 5, title: 'Plan' });
    answer('quote', serviceQuote(200, null));
    page.step.set(1);

    page.promoCode = 'BAD';
    page.nextStep();
    answer('quote', serviceQuote(200, null, 'Invalid promo code.'));
    expect(page.step()).toBe(1);

    page.promoCode = 'GOOD';
    page.nextStep();
    answer('quote', serviceQuote(180, 'GOOD'));
    expect(page.step()).toBe(2);
  });

  it('buys a service only for the amount on the screen', () => {
    const page = open(ServiceCheckoutPageComponent);
    answer(`${api}/services/5`, { id: 5, title: 'Plan' });
    answer('quote', serviceQuote(180, 'GOOD'));
    answer('payment-methods', { methods: [{ id: 'Geidea', label: 'Card', available: true }] });
    Object.assign(page, { name: 'A', email: 'a@example.test', phone: '0500000000', otp: '1234', promoCode: 'typed later' });
    page.step.set(2);

    page.submit();
    const [purchase] = http.match((r) => r.method === 'POST' && !r.url.includes('quote'));
    expect(purchase.request.body.promoCode).toBe('GOOD');
    expect(purchase.request.body.expectedAmount).toBe(180);
    purchase.flush(refused, { status: 400, statusText: 'Bad Request' });
    answer('quote', serviceQuote(200, null));

    expect(page.amountDueNow()).toBe(200);
    expect(page.error()).toBe('The total has changed.');
  });

  it('says what the price was and what it is now', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const text = cartPriceChange({ unitPrice: 100, previousUnitPrice: 60 } as CartItem, TestBed.inject(LocaleService));
    expect(text).toMatch(/60.*100/);
    expect(text).not.toContain('{');
  });
});
