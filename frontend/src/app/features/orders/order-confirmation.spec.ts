import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { CheckoutDraftService } from '../../core/services/checkout-draft.service';
import { LocaleService } from '../../core/services/locale.service';
import { orderOutcome } from '../../core/utils/order-outcome';
import { OrderConfirmationComponent } from './order-confirmation.component';

/** CUS-06 and CUS-15. */
describe('Order confirmation', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderConfirmationComponent>;

  function open(placed?: { accountCreated: boolean; accountLinked: boolean; cart?: string; paymentKey?: string }) {
    TestBed.configureTestingModule({
      imports: [OrderConfirmationComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 5 }), queryParamMap: convertToParamMap({}) } } },
      ],
    });
    TestBed.inject(LocaleService).setLocale('en');
    if (placed) TestBed.inject(CheckoutDraftService).rememberPlaced({ orderId: 5, ...placed });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderConfirmationComponent);
    fixture.detectChanges();
  }

  const order = (orderStatus: string, paymentStatus: string, paymentMethod = 'Geidea') => ({
    id: 5, orderDate: '2026-12-24T10:00:00', orderStatus, paymentStatus, paymentMethod, orderTotal: 80, shipping: 20,
    name: 'A', phoneNumber: '1', streetAddress: 'x', city: 'Dubai', items: [],
  });

  function text() {
    fixture.detectChanges();
    return (fixture.nativeElement as HTMLElement).textContent!;
  }

  beforeEach(() => sessionStorage.clear());
  afterEach(() => sessionStorage.clear());

  it('tells paid, unpaid, failed and cancelled orders apart', () => {
    const outcome = (orderStatus: string, paymentStatus: string, paymentMethod = 'Geidea') => orderOutcome({ orderStatus, paymentStatus, paymentMethod });
    expect(outcome('Paid', 'Paid')).toBe('confirmed');
    expect(outcome('Pending', 'Pending', 'COD')).toBe('confirmed');
    expect(outcome('Paid', 'ApprovedForDelayedPayment', 'COD')).toBe('confirmed');
    expect(outcome('Shipped', 'Pending')).toBe('confirmed');
    expect(outcome('Pending', 'Pending')).toBe('awaitingPayment');
    expect(outcome('Pending', 'Authorized', 'Tamara')).toBe('awaitingPayment');
    expect(outcome('Cancelled', 'Rejected')).toBe('paymentFailed');
    expect(outcome('Cancelled', 'Refunded')).toBe('cancelled');
    expect(outcome('Cancelled', 'Cancelled')).toBe('cancelled');
    expect(outcome('Cancelled', 'Paid')).toBe('paidAfterCancel');
    expect(outcome('Cancelled', 'PartiallyRefunded', 'Tabby')).toBe('paidAfterCancel');
    expect(outcome('Refunded', 'Refunded')).toBe('returned');
  });

  it('says an unpaid order is not confirmed, and shows when the payment arrives', () => {
    open({ accountCreated: false, accountLinked: false, paymentKey: 'key-5' });
    TestBed.inject(CheckoutDraftService).attempt('order');
    http.expectOne((r) => r.url.endsWith('/orders/5')).flush(order('Pending', 'Pending'));
    expect(text()).toContain('Payment not confirmed yet');
    expect(text()).not.toContain('Order confirmed');

    fixture.componentInstance.checkPayment();
    const asked = http.expectOne((r) => r.url.endsWith('/complete-payment'));
    expect(asked.request.body.paymentKey).toBe('key-5');
    asked.flush({ orderId: 5, orderStatus: 'Pending', paymentStatus: 'Pending', isPaid: false });
    expect(text()).toContain('no payment has arrived yet');

    fixture.componentInstance.checkPayment();
    http.expectOne((r) => r.url.endsWith('/complete-payment')).flush({ orderId: 5, orderStatus: 'Paid', paymentStatus: 'Paid', isPaid: true });
    expect(text()).toContain('Order confirmed');
    expect(sessionStorage.getItem('iwn-checkout-attempt')).toBeNull();
    http.expectOne((r) => r.url.endsWith('/cart')).flush({ items: [] });
  });

  it('empties the cart of a paid order only while it holds what was ordered', () => {
    const items = [{ lineId: 'a', quantity: 2 }];
    for (const [now, cleared] of [[items, 1], [[...items, { lineId: 'b', quantity: 1 }], 0]] as const) {
      TestBed.resetTestingModule();
      open({ accountCreated: false, accountLinked: false, cart: 'ax2' });
      http.expectOne((r) => r.url.endsWith('/orders/5')).flush(order('Paid', 'Paid'));
      http.expectOne((r) => r.method === 'GET' && r.url.endsWith('/cart')).flush({ items: now });
      expect(http.match((r) => r.method === 'DELETE' && r.url.endsWith('/cart')).length).toBe(cleared);
    }
  });

  it('shows a cancelled order as cancelled', () => {
    open();
    http.expectOne((r) => r.url.endsWith('/orders/5')).flush(order('Cancelled', 'Refunded'));
    expect(text()).toContain('Order cancelled');
    expect(text()).not.toContain('Order confirmed');
  });

  /** PAY-32. */
  it('says a payment for a cancelled order will be refunded, and keeps the cart', () => {
    open({ accountCreated: false, accountLinked: false, cart: 'ax2' });
    http.expectOne((r) => r.url.endsWith('/orders/5')).flush(order('Pending', 'Pending'));
    fixture.componentInstance.checkPayment();
    http.expectOne((r) => r.url.endsWith('/complete-payment')).flush({ orderId: 5, orderStatus: 'Cancelled', paymentStatus: 'Paid', isPaid: true });
    expect(text()).toContain('Order cancelled');
    expect(text()).toContain('We received your payment and will refund it');
    expect(text()).not.toContain('Order confirmed');
    http.expectNone((r) => r.url.endsWith('/cart'));
  });

  it('gives a guest whose order went to an account its number and a sign-in link', () => {
    open({ accountCreated: false, accountLinked: true });
    http.expectOne((r) => r.url.endsWith('/orders/5')).flush(null, { status: 404, statusText: 'x' });
    http.expectOne((r) => r.url.endsWith('/complete-payment')).flush({ orderId: 5, orderStatus: 'Paid', paymentStatus: 'Paid', isPaid: true });
    expect(text()).toContain('Order confirmed');
    expect(text()).toContain('#5');
    expect(text()).toContain('Your order is in your account');
    const link = (fixture.nativeElement as HTMLElement).querySelector('a[href^="/auth/login"]')!;
    expect(link.getAttribute('href')).toBe('/auth/login?returnUrl=%2Forder%2Fconfirmation%2F5');
  });

  it('still tells other visitors to use the link in the email', () => {
    open();
    http.expectOne((r) => r.url.endsWith('/orders/5')).flush(null, { status: 404, statusText: 'x' });
    expect(text()).toContain('Open your order from your email');
    http.expectNone((r) => r.url.endsWith('/complete-payment'));
  });
});
