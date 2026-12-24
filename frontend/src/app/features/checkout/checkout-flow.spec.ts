import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { LocaleService } from '../../core/services/locale.service';
import { CheckoutPageComponent } from './checkout-page.component';

@Component({ standalone: true, template: '' })
class BlankComponent {}

const CARD = { id: 'Geidea', label: 'Card', available: true };
const COD = { id: 'COD', label: 'COD', available: true };
const cart = { items: [{ lineId: 'a', quantity: 1, title: 'Whey', unitPrice: 60, lineTotal: 60 }], subtotal: 60, discount: 0, total: 60 };
const emptyCart = { items: [], subtotal: 0, discount: 0, total: 0 };

/** CUS-04, CUS-05, CUS-13 and CUS-14. */
describe('Checkout page', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let page: CheckoutPageComponent;

  async function open(url = '/checkout', methods: object[] = [CARD]) {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'checkout', component: CheckoutPageComponent },
          { path: 'order/confirmation/:id', component: BlankComponent },
        ]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    TestBed.inject(LocaleService).setLocale('en');
    http = TestBed.inject(HttpTestingController);
    // The app does this when it starts: it makes the router follow the Back button.
    TestBed.inject(Router).setUpLocationChangeListener();
    harness = await RouterTestingHarness.create();
    page = await harness.navigateByUrl(url, CheckoutPageComponent);
    answer('/cart', cart);
    answer('/cities', [{ id: 1, name: 'Dubai' }, { id: 2, name: 'Al Ain' }]);
    if (page.cityId) delivery(methods);
    harness.detectChanges();
  }

  function answer(part: string, body: object | null, status = 200) {
    const calls = http.match((r) => r.url.includes(part)).filter((c) => !c.cancelled);
    calls.forEach((c) => c.flush(body, { status, statusText: String(status) }));
    return calls;
  }

  function delivery(methods: object[] = [CARD], shipping = 20) {
    answer('remote-areas', []);
    answer('shipping-quote', { subtotal: 60, discount: 0, shipping, total: 60 + shipping });
    answer('payment-methods', { methods });
  }

  function fillContact() {
    Object.assign(page, { name: 'A', email: 'a@example.test', phone: '0500000000' });
    page['codeVerifiedFor'].set('a@example.test');
    page['verifiedAt'] = Date.now();
  }

  async function enter() {
    harness.routeNativeElement!.querySelector('form')!.dispatchEvent(new Event('submit'));
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  /** All steps filled in, with the review step open for a while. */
  async function review(methods: object[] = [CARD]) {
    await open('/checkout', methods);
    fillContact();
    await enter();
    page.street = 'x';
    page.onCityChange(1);
    delivery(methods);
    await enter();
    await enter();
    page['stepOpenedAt'] = 0;
  }

  function orders() {
    return http.match((r) => r.method === 'POST' && r.url.endsWith('/checkout'));
  }

  function text() {
    return harness.routeNativeElement!.textContent!;
  }

  beforeEach(() => sessionStorage.clear());
  afterEach(() => sessionStorage.clear());

  it('goes one step on Enter and places the order only on the review step', async () => {
    await open();
    await enter();
    expect(page.checkoutStep()).toBe(0);
    fillContact();
    await enter();
    expect(page.checkoutStep()).toBe(1);
    page.street = 'x';
    page.onCityChange(1);
    delivery();
    await enter();
    expect(page.checkoutStep()).toBe(2);
    await enter();
    expect(page.checkoutStep()).toBe(3);
    // The second click of a double click on "Continue".
    page.onSubmit();
    answer('/cart', cart);
    expect(orders().length).toBe(0);
  });

  it('sends one order however often the button is pressed', async () => {
    await review();
    page.onSubmit();
    page.onSubmit();
    page.onSubmit();
    answer('/cart', cart);
    page.onSubmit();
    const sent = orders();
    expect(sent.length).toBe(1);
    expect(sent[0].request.body.checkoutKey).toMatch(/^[A-Za-z0-9-]{16,64}$/);
  });

  it('sends the same order with the same key after a lost answer, even with an empty cart', async () => {
    await review();
    page.onSubmit();
    answer('/cart', cart);
    const [first] = orders();
    first.error(new ProgressEvent('error'));
    harness.detectChanges();
    expect(text()).toContain('it will not be placed twice');

    page.onSubmit();
    answer('/cart', emptyCart);
    const [second] = orders();
    expect(second.request.body).toEqual(first.request.body);
  });

  it('uses a new key for another order and after an answer', async () => {
    await review();
    page.onSubmit();
    answer('/cart', cart);
    const [first] = orders();
    first.flush(null, { status: 503, statusText: 'x' });

    page.street = 'y';
    page.onSubmit();
    answer('/cart', cart);
    const [second] = orders();
    expect(second.request.body.checkoutKey).not.toBe(first.request.body.checkoutKey);

    second.flush({ orderId: 7, requiresPaymentAction: false, orderStatus: 'Paid', paymentStatus: 'Paid', orderTotal: 80 });
    await harness.fixture.whenStable();
    expect(TestBed.inject(Location).path()).toBe('/order/confirmation/7');
    expect(page['draft'].attempt('anything').retry).toBeFalse();
  });

  it('asks for the code before it saves an order in an account, and only then tells whether there is one', async () => {
    await open();
    Object.assign(page, { name: 'A', phone: '0500000000' });
    page.onEmailChange('a@example.test');
    page['checkEmailStatus']('a@example.test');
    // The API does not say that the email has an account until a code confirmed it.
    answer('email-status', { verificationRequired: false, accountExists: false });
    harness.detectChanges();
    expect(page.emailCleared()).toBeTrue();
    expect(text()).toContain('Save this order to my account');
    expect(text()).not.toContain('already have an account');

    page.saveToAccount = true;
    expect(page.emailCleared()).toBeFalse();
    await enter();
    expect(page.checkoutStep()).toBe(0);

    page.otp = '123456';
    page.verifyOtpCode();
    answer('verify-otp', { isValid: true });
    answer('email-status', { verificationRequired: false, accountExists: true });
    harness.detectChanges();
    expect(page.accountExists()).toBeTrue();
    expect(page.emailCleared()).toBeTrue();
    expect(page.saveToAccount).toBeTrue();
  });

  it('never shows a free delivery when it could not be calculated, and blocks the order', async () => {
    await open();
    fillContact();
    await enter();
    page.street = 'x';
    page.onCityChange(1);
    answer('remote-areas', []);
    answer('shipping-quote', null, 500);
    harness.detectChanges();
    expect(text()).toContain('Not calculated');
    expect(text()).toContain('Total before delivery');
    expect(page.canPlaceOrder()).toBeFalse();

    // Continue tries again and goes on when the charge arrives.
    await enter();
    expect(page.checkoutStep()).toBe(1);
    answer('shipping-quote', { subtotal: 60, discount: 0, shipping: 20, total: 80 });
    expect(page.checkoutStep()).toBe(2);
    expect(page.orderTotal()).toBe(80);
  });

  it('uses only the city chosen last', async () => {
    await open();
    page.onCityChange(1);
    const [old] = http.match((r) => r.url.includes('/cities/1/'));
    page.onCityChange(2);
    expect(old.cancelled).toBeTrue();
    answer('/cities/2/', [{ id: 9, name: 'Remote' }]);
    expect(page.remoteAreas().map((a) => a.id)).toEqual([9]);
    expect(page.quote()).toBeNull();

    page.onAreaChange(9);
    const [quote] = http.match((r) => r.url.includes('shipping-quote'));
    page.onCityChange(1);
    expect(quote.cancelled).toBeTrue();
  });

  it('keeps what was typed and the step after a refresh', async () => {
    await review();
    const url = TestBed.inject(Location).path();
    expect(url).toBe('/checkout?step=review');

    await open(url);
    expect(page.checkoutStep()).toBe(3);
    expect([page.name, page.phone, page.street, page.cityId, page.paymentMethod]).toEqual(['A', '0500000000', 'x', 1, 'Geidea']);
    expect(page.canPlaceOrder()).toBeTrue();
  });

  it('opens the first step that still needs something', async () => {
    await open('/checkout?step=review');
    await harness.fixture.whenStable();
    expect(page.checkoutStep()).toBe(0);
    expect(TestBed.inject(Location).path()).toBe('/checkout');
  });

  it('goes back one step with the Back button', async () => {
    await review();
    TestBed.inject(Location).back();
    // The router handles the browser's event a moment later.
    await new Promise((done) => setTimeout(done, 50));
    expect(page.checkoutStep()).toBe(2);
  });

  it('does not show a signed-in customer’s details to the next visitor', async () => {
    sessionStorage.setItem('iwn-checkout-draft', JSON.stringify({ account: 'b@example.test', name: 'B', phone: '1' }));
    await open();
    expect([page.name, page.phone]).toEqual(['', '']);
  });

  it('lets a company order on invoice', async () => {
    await review([COD]);
    expect(page.checkoutStep()).toBe(3);
    expect(page.paymentMethod).toBe('COD');
    expect(page.paymentLabel(COD as never)).toBe('Pay on invoice');
    page.onSubmit();
    answer('/cart', cart);
    expect(orders()[0].request.body.paymentMethod).toBe('COD');
  });

  it('offers no payment method that the server did not offer', async () => {
    await open();
    fillContact();
    page.street = 'x';
    page.onCityChange(1);
    answer('remote-areas', []);
    answer('shipping-quote', { subtotal: 60, discount: 0, shipping: 20, total: 80 });
    answer('payment-methods', null, 500);
    expect(page.paymentMethodsError()).toBeTrue();
    expect(page.canPlaceOrder()).toBeFalse();
    page.retryPaymentMethods();
    answer('payment-methods', { methods: [CARD] });
    expect(page.canPlaceOrder()).toBeTrue();
  });
});
