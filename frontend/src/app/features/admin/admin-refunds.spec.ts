import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { ADMIN_UI } from '../../core/i18n/admin-ui-text';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { AdminOrderDetailComponent } from './orders/admin-order-detail.component';
import { AdminReturnDetailComponent } from './returns/admin-return-detail.component';

const api = environment.apiBaseUrl;
const order = (changes: object = {}) => ({
  id: 7, orderDate: '2026-12-01T00:00:00', orderStatus: 'Delivered', paymentStatus: 'PartiallyRefunded', paymentMethod: 'Geidea',
  orderTotal: 100, orderSubtotal: 100, shipping: 0, name: 'A', phoneNumber: '1', streetAddress: 'S', city: 'Dubai', isGuestOrder: false,
  items: [], allowedActions: ['refund'], refundedAmount: 60, refundableAmount: 40, canSendRefund: true, askRestock: true, refunds: [],
  ...changes,
});
const returned = (changes: object = {}) => ({
  id: 7, orderId: 3, status: 'Processing', requestDate: '2026-12-01T00:00:00', reason: 'x', items: [],
  refundAmount: 50, orderRefundableAmount: 100, canSendRefund: true, ...changes,
});

describe('Admin refunds', () => {
  let http: HttpTestingController;

  function open<T>(component: Type<T>, url: string, reply: object, role = 'Admin') {
    TestBed.configureTestingModule({
      imports: [component],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 7 }) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    spyOn(TestBed.inject(AuthService), 'profile').and.returnValue({ id: 'u', email: 'staff@example.test', roles: [role] });
    TestBed.inject(LocaleService).setLocale('en');
    spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(true);
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    http.expectOne(`${api}${url}`).flush(reply);
    fixture.detectChanges();
    return { component: fixture.componentInstance, page: fixture.nativeElement as HTMLElement, refresh: () => fixture.detectChanges() };
  }
  const openOrder = (changes?: object) => open(AdminOrderDetailComponent, '/admin/orders/7', order(changes));
  const openReturn = (changes?: object) => open(AdminReturnDetailComponent, '/admin/returns/7', returned(changes));

  it('suggests only what is left to refund and refuses more', async () => {
    const { component } = openOrder();
    expect(component.refundAmount).toBe(40);

    component.refundAmount = 41;
    await component.refundOrder();
    http.expectNone(`${api}/admin/orders/7/refund`);

    component.refundAmount = 40;
    await component.refundOrder();
    const sent = http.expectOne(`${api}/admin/orders/7/refund`).request.body;
    expect(sent).toEqual(jasmine.objectContaining({ refundAmount: 40, recordOnly: false, restock: false }));
    expect(sent.requestKey).toBeTruthy();
  });

  /** PAY-32. */
  it('tells staff when a cancelled order was paid, and only then', () => {
    const late = openOrder({ orderStatus: 'Cancelled', paymentStatus: 'Paid', refundedAmount: 0, refundableAmount: 100, askRestock: false });
    expect(late.page.textContent).toContain('The customer paid after this order was cancelled');
    expect(late.component.refundAmount).toBe(100);
    TestBed.resetTestingModule();
    const cancelled = openOrder({ orderStatus: 'Cancelled', paymentStatus: 'Cancelled', allowedActions: [] });
    expect(cancelled.page.textContent).toContain('This order was cancelled');
    expect(cancelled.page.textContent).not.toContain('The customer paid after');
  });

  it('asks for a reference before it records a refund made elsewhere', async () => {
    const { component } = openOrder();
    component.refundMode = 'record';
    await component.refundOrder();
    http.expectNone(`${api}/admin/orders/7/refund`);

    component.refundReference = 'BANK-1';
    await component.refundOrder();
    const sent = http.expectOne(`${api}/admin/orders/7/refund`).request.body;
    expect(sent).toEqual(jasmine.objectContaining({ recordOnly: true, reference: 'BANK-1' }));
  });

  it('shows only the steps the API allows', () => {
    const { component, page } = openOrder({ allowedActions: ['ship'] });
    expect(component.nextStep(component.order()!)?.action).toBe('ship');
    expect(component.headerMenu(component.order()!).find((item) => item.id === 'cancel')?.hidden).toBeTrue();
    expect(page.querySelector('[name="refundAmount"]')).toBeNull();
    expect(page.querySelector('[name="forceReason"]')).toBeNull();
  });

  it('lets staff settle a refund the provider did not confirm', async () => {
    const refund = { id: 5, amount: 40, status: 'NeedsCheck' as const, recordedOnly: false, createdAt: '2026-12-01T00:00:00' };
    const { component, page } = openOrder({ allowedActions: [], refunds: [refund] });
    expect(page.textContent).toContain(component.t('refundCheckHint'));

    await component.resolveRefund(refund, false);
    expect(http.expectOne(`${api}/admin/orders/7/refunds/5/resolve`).request.body.wasSent).toBeFalse();
  });

  it('needs a reason for a forced cancel', async () => {
    const { component } = openOrder({ allowedActions: ['forceCancel'] });
    await component.runAction('forceCancel');
    http.expectNone(`${api}/admin/orders/7/force-cancel`);
    component.forceReason = 'duplicate';
    await component.runAction('forceCancel');
    expect(http.expectOne(`${api}/admin/orders/7/force-cancel`).request.body).toEqual({ reason: 'duplicate' });
  });

  it('sends the refund of a return, up to what is left on the order', async () => {
    const { component } = openReturn({ orderRefundableAmount: 30 });
    await component.complete();
    const sent = http.expectOne(`${api}/admin/returns/7/complete`).request.body;
    expect(sent).toEqual(jasmine.objectContaining({ sendRefund: true, refundAmount: 30 }));
  });

  it('only completes a return whose refund is already done, and shows the promo discount', async () => {
    const { component, page } = openReturn({ promoDiscount: 5, refundedAmount: 45, orderRefundableAmount: 55 });
    expect(page.textContent).toContain(component.t('returnPromoDiscount'));
    expect(page.textContent).toContain(component.t('returnAlreadyRefunded'));
    expect(page.querySelector('[name="refundAmount"]')).toBeNull();
    await component.complete();
    expect(http.expectOne(`${api}/admin/returns/7/complete`).request.body.sendRefund).toBeFalse();
  });

  it('shows the real state after a step fails', async () => {
    const { component } = openReturn();
    await component.complete();
    http.expectOne(`${api}/admin/returns/7/complete`).flush({ message: 'x' }, { status: 400, statusText: 'Bad Request' });
    http.expectOne(`${api}/admin/returns/7`).flush(returned({ refundedAmount: 50 }));
    expect(component.busy()).toBeFalse();
    expect(component.hasRefund(component.item()!)).toBeFalse();
  });

  it('completes a return without a refund when no money is left', async () => {
    const { component, page } = openReturn({ orderRefundableAmount: 0 });
    expect(page.textContent).toContain(component.t('returnNoRefundDue'));
    await component.complete();
    expect(http.expectOne(`${api}/admin/returns/7/complete`).request.body.sendRefund).toBeFalse();
  });

  it('tells an employee that an administrator does the refund', () => {
    const { page } = open(AdminOrderDetailComponent, '/admin/orders/7', order({
      allowedActions: ['editItems'], items: [{ orderDetailId: 1, productId: 1, title: 'Whey', slug: 's', unitPrice: 50, quantity: 2, lineTotal: 100, contents: [] }],
      refunds: [{ id: 1, amount: 10, status: 'NeedsCheck', createdAt: '2026-12-01T00:00:00' }],
    }), 'Employee');
    expect(page.textContent).toContain(ADMIN_UI.refundAdminOnly.en);
    expect(page.textContent).not.toContain(ADMIN_UI.refundWasSent.en);
  });

  it('lets an employee change the quantity of a line, not its price', () => {
    const line = { orderDetailId: 1, productId: 1, title: 'Whey', slug: 's', unitPrice: 50, quantity: 2, lineTotal: 100, contents: [] };
    for (const [role, locked] of [['Employee', true], ['Admin', false]] as const) {
      TestBed.resetTestingModule();
      const { page, refresh } = open(AdminOrderDetailComponent, '/admin/orders/7', order({ allowedActions: ['editItems'], items: [line] }), role);
      [...page.querySelectorAll('button')].find((b) => b.textContent!.includes('Edit items'))!.click();
      refresh();
      const [quantity, price] = [...page.querySelectorAll<HTMLInputElement>('input[type=number]')];
      expect([quantity.readOnly, price.readOnly]).withContext(role).toEqual([false, locked]);
      expect(page.textContent!.includes(ADMIN_UI.priceAdminOnly.en)).withContext(role).toBe(locked);
    }
  });

  it('tells an employee that an administrator completes the return', () => {
    const { page } = open(AdminReturnDetailComponent, '/admin/returns/7', returned(), 'Employee');
    expect(page.textContent).toContain(ADMIN_UI.returnCompleteAdminOnly.en);
    expect(page.querySelector('input[name="refundAmount"]')).toBeNull();
  });
});
