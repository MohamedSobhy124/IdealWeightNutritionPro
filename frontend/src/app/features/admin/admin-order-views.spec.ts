import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminDashboard } from '../../core/models/admin-dashboard.models';
import { AdminOrderStatistics } from '../../core/models/admin-order.models';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiOrderLineComponent } from '../../shared/ui';
import { AdminDashboardComponent } from './dashboard/admin-dashboard.component';
import { AdminOrderDetailComponent } from './orders/admin-order-detail.component';
import { AdminOrdersComponent } from './orders/admin-orders.component';

const api = environment.apiBaseUrl;
const contents = [
  { productId: 1, title: 'Whey', variantName: 'Flavour: Chocolate', variantNameAr: 'النكهة: شوكولاتة', quantity: 1 },
  { productId: 2, title: 'Protein bar', quantity: 6 },
];

describe('What staff see in orders', () => {
  let http: HttpTestingController;

  function setUp(route: object) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: route } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  }

  const text = (el: HTMLElement) => (el.textContent ?? '').replace(/\s+/g, ' ');

  it('names the variant and the combo contents on the order page', () => {
    setUp({ paramMap: convertToParamMap({ id: 7 }) });
    TestBed.inject(LocaleService).setLocale('en');
    const fixture = TestBed.createComponent(AdminOrderDetailComponent);
    fixture.detectChanges();
    const line = { slug: 's', unitPrice: 10, lineTotal: 10, quantity: 1 };
    http.expectOne(`${api}/admin/orders/7`).flush({
      id: 7, orderDate: '2026-12-01T00:00:00', orderStatus: 'Paid', paymentStatus: 'Paid', orderTotal: 72, orderSubtotal: 72,
      shipping: 0, name: 'A', phoneNumber: '1', streetAddress: 'S', city: 'Dubai', isGuestOrder: false,
      allowedActions: [], refundedAmount: 0, refundableAmount: 0, canSendRefund: false, askRestock: true, refunds: [],
      items: [
        { ...line, orderDetailId: 1, productId: 1, title: 'Whey', variantName: 'Flavour: Vanilla', contents: [] },
        { ...line, orderDetailId: 2, productId: 1, title: 'Whey', variantName: 'Flavour: Chocolate', comboName: 'Starter pack', contents },
      ],
    });
    fixture.detectChanges();

    const lines = [...fixture.nativeElement.querySelectorAll('ui-order-line')].map((el) => text(el as HTMLElement));
    expect(lines[0]).toMatch(/Whey ?Flavour: Vanilla/);
    expect(lines[1]).toContain('Starter pack');
    expect(lines[1]).toContain('as it is set up now');
    expect(lines[1]).toContain('1 × Whey (Flavour: Chocolate)');
    expect(lines[1]).toContain('6 × Protein bar');
  });

  it('shows Arabic names, and English where there is no Arabic', () => {
    setUp({});
    TestBed.inject(LocaleService).setLocale('ar');
    const fixture = TestBed.createComponent(UiOrderLineComponent);
    fixture.componentRef.setInput('title', 'Whey');
    fixture.componentRef.setInput('line', { comboName: 'Starter pack', comboNameAr: 'باقة البداية', contents });
    fixture.detectChanges();
    expect(text(fixture.nativeElement)).toContain('باقة البداية');
    expect(text(fixture.nativeElement)).toContain('النكهة: شوكولاتة');

    fixture.componentRef.setInput('line', { variantName: 'SHK-1' });
    fixture.detectChanges();
    expect(text(fixture.nativeElement)).toMatch(/Whey ?SHK-1/);
  });

  it('opens the list on the ready-to-process tab, with the count and the filter the API uses', () => {
    setUp({ queryParamMap: convertToParamMap({ status: 'ReadyToProcess' }) });
    const fixture = TestBed.createComponent(AdminOrdersComponent);
    fixture.detectChanges();
    const stats: AdminOrderStatistics = {
      all: 90, readyToProcess: 61, pending: 13, approved: 60, processing: 6, shipped: 5, delivered: 4, cancelled: 1, returned: 1,
    };
    http.expectOne(`${api}/admin/orders/statistics`).flush(stats);
    const list = http.expectOne((r) => r.url === `${api}/admin/orders`);
    expect(list.request.params.get('status')).toBe('ReadyToProcess');

    const page = fixture.componentInstance;
    expect(page.tabs().find((tab) => tab.value === 'ReadyToProcess')?.count).toBe(61);
    expect(page.subtitle()).toContain('61');
    // Real payment statuses only: no order is ever saved with payment "Approved".
    expect(page.paymentStatusOptions).toContain('Paid');
    expect(page.paymentStatusOptions).not.toContain('Approved');
  });

  it('counts work that is ready, not unpaid checkouts, on the dashboard', () => {
    setUp({});
    const page = TestBed.createComponent(AdminDashboardComponent).componentInstance;
    const tile = page.attention({ ordersReadyToProcess: 61, ordersPending: 13 } as AdminDashboard)[0];
    expect(tile.value).toBe(61);
    expect(tile.params).toEqual({ status: 'ReadyToProcess' });

    TestBed.inject(AuthService)['profileSignal'].set({ roles: ['Admin'] } as never);
    const params = page.attention({} as AdminDashboard).map((t) => [t.link, t.params]);
    expect(params).toContain(['/admin/returns', { status: 'Pending' }]);
    expect(params).toContain(['/admin/service-purchases', { paymentStatus: 'Pending' }]);
  });
});
