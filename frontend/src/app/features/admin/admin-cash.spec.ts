import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { AdminOrderDetailComponent } from './orders/admin-order-detail.component';

const api = environment.apiBaseUrl;

describe('Admin order payment', () => {
  let http: HttpTestingController;
  let ask: jasmine.Spy;

  function open(changes: object) {
    TestBed.configureTestingModule({
      imports: [AdminOrderDetailComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 7 }) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    ask = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(true);
    const fixture = TestBed.createComponent(AdminOrderDetailComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/admin/orders/7`).flush({
      id: 7, orderDate: '2026-12-01T00:00:00', orderStatus: 'Shipped', paymentStatus: 'Pending', paymentMethod: 'COD',
      orderTotal: 72, orderSubtotal: 72, shipping: 0, name: 'A', phoneNumber: '1', streetAddress: 'S', city: 'Dubai', isGuestOrder: false,
      items: [], allowedActions: [], refundedAmount: 0, refundableAmount: 0, canSendRefund: false, askRestock: true, refunds: [],
      ...changes,
    });
    fixture.detectChanges();
    return { component: fixture.componentInstance, page: fixture.nativeElement as HTMLElement };
  }
  const menu = (component: AdminOrderDetailComponent) =>
    component.headerMenu(component.order()!).filter((item) => !item.hidden).map((item) => item.id);

  it('records the cash when a cash order is delivered, and says so first', async () => {
    const { component } = open({ allowedActions: ['deliver', 'collectCash'] });
    expect(component.nextStep(component.order()!)?.action).toBe('deliver');
    expect(menu(component)).toContain('deliverUnpaid');

    await component.runAction('deliver');
    expect(ask.calls.mostRecent().args[0].message).toContain('72');
    expect(http.expectOne(`${api}/admin/orders/7/deliver`).request.body).toEqual({ cashCollected: true });
  });

  it('can deliver without the cash and record it later', async () => {
    const { component } = open({ allowedActions: ['deliver', 'collectCash'] });
    await component.runAction('deliverUnpaid');
    expect(http.expectOne(`${api}/admin/orders/7/deliver`).request.body).toEqual({ cashCollected: false });

    component.order.set({ ...component.order()!, orderStatus: 'Delivered', allowedActions: ['collectCash'] });
    expect(component.nextStep(component.order()!)?.action).toBe('collectCash');
    await component.runAction('collectCash');
    http.expectOne(`${api}/admin/orders/7/collect-cash`);
  });

  it('does not mention cash on orders paid another way', () => {
    const { component, page } = open({ allowedActions: ['deliver'], paymentMethod: 'Tabby', paymentStatus: 'Paid' });
    expect(menu(component)).not.toContain('deliverUnpaid');
    expect(menu(component)).not.toContain('collectCash');
    expect(page.querySelector('ui-alert')).toBeNull();
  });

  it('explains a payment the provider does not confirm, with the number to look up', () => {
    const { page } = open({ paymentMethod: 'Geidea', orderStatus: 'Pending', paymentUnconfirmedSince: '2026-12-24T09:30:00' });
    const text = page.querySelector('ui-alert')!.textContent!;
    expect(text).toContain('Geidea');
    expect(text).toContain('24/12/2026 09:30');
    expect(text).toContain('7');
    expect(text).not.toContain('{');
  });
});
