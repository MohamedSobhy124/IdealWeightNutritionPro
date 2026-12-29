import { Component, Type, viewChild, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiDataTableComponent, UiModalComponent } from '../../shared/ui';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { AdminFlashSalesComponent } from './flash-sales/admin-flash-sales.component';
import { AdminProductsComponent } from './products/admin-products.component';
import { AdminReturnsComponent } from './returns/admin-returns.component';
import { AdminServicePurchaseDetailComponent } from './service-purchases/admin-service-purchase-detail.component';
import { AdminStockNotificationsComponent } from './stock-notifications/admin-stock-notifications.component';
import { AdminUsersComponent } from './users/admin-users.component';

const api = `${environment.apiBaseUrl}/admin`;
let http: HttpTestingController;

function open<T>(component: Type<T>, query: Record<string, string> = {}, id?: number): ComponentFixture<T> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}), queryParamMap: convertToParamMap(query) } },
      },
    ],
  });
  TestBed.inject(LocaleService).setLocale('en');
  http = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  return fixture;
}

const ask = (url: string): TestRequest => http.expectOne((r) => r.url === `${api}/${url}`);
const text = (fixture: ComponentFixture<unknown>) => {
  fixture.detectChanges();
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
};
const button = (fixture: ComponentFixture<unknown>, name: string) =>
  [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find((b) => b.textContent!.includes(name))!;

describe('Admin lists paged by the server', () => {
  const user = (id: string, role = 'Employee') => ({ id, name: `Person ${id}`, email: `${id}@x.test`, roles: [role], isActive: true });
  const users = (items: unknown[], totalCount = items.length) => ({ items, totalCount, page: 1, pageSize: 20, staffCount: 3, customerCount: 154 });

  it('opens the page, order, search and tab that the address names', () => {
    const fixture = open(AdminUsersComponent, { group: 'customers', page: '2', sort: '-name', q: 'sara' });
    const params = ask('users').request.params;
    expect(params.get('group')).toBe('customers');
    expect(params.get('page')).toBe('2');
    expect(params.get('sort')).toBe('name');
    expect(params.get('dir')).toBe('desc');
    expect(params.get('search')).toBe('sara');
    expect(fixture.componentInstance.view()).toBe('customers');
  });

  it('asks the server to sort all pages, and keeps the order in the address', () => {
    const fixture = open(AdminProductsComponent);
    ask('products').flush({ items: [], totalCount: 90, page: 1, pageSize: 20 });
    const navigate = spyOn(TestBed.inject(Router), 'navigate');
    fixture.componentInstance.onPage(3);
    ask('products').flush({ items: [], totalCount: 90, page: 3, pageSize: 20 });
    fixture.componentInstance.onSort({ key: 'price', dir: 'desc' });

    const params = ask('products').request.params;
    expect([params.get('sort'), params.get('dir'), params.get('page')]).toEqual(['price', 'desc', '1']);
    expect(navigate.calls.mostRecent().args[1]!.queryParams).toEqual(jasmine.objectContaining({ sort: '-price', page: null }));
  });

  it('shows Arabic names in the Arabic admin, sorts by them, and keeps the English one where there is none', () => {
    const fixture = open(AdminProductsComponent);
    TestBed.inject(LocaleService).setLocale('ar');
    const row = (id: number, titleAr: string) => ({
      id, title: `Whey ${id}`, titleAr, slug: 'w', imageUrl: '', price: 1, listPrice: 1, stockQuantity: 1, productType: 'Simple',
      categoryName: 'Protein', categoryNameAr: 'بروتينات', brandName: 'Brand', brandNameAr: 'علامة', inStock: true,
    });
    ask('products').flush({ items: [row(1, 'مصل اللبن'), row(2, ' ')], totalCount: 2, page: 1, pageSize: 20 });
    const page = text(fixture);
    for (const shown of ['مصل اللبن', 'بروتينات', 'علامة', 'Whey 2']) expect(page).toContain(shown);
    for (const hidden of ['Whey 1', 'Protein', 'Brand']) expect(page).not.toContain(hidden);

    fixture.componentInstance.onSort({ key: 'title', dir: 'asc' });
    expect(ask('products').request.params.get('sort')).toBe('titleAr');
  });

  it('never lets a late answer replace a newer list', () => {
    const fixture = open(AdminUsersComponent);
    const staff = ask('users');
    fixture.componentInstance.onTab('customers');
    ask('users').flush(users([user('c', 'Customer')], 154));
    expect(staff.cancelled).toBeTrue();
    expect(fixture.componentInstance.items().map((u) => u.id)).toEqual(['c']);
  });

  it('steps back when the last page has no rows left', () => {
    const fixture = open(AdminUsersComponent, { page: '3' });
    ask('users').flush(users([], 40));
    const again = ask('users');
    expect(again.request.params.get('page')).toBe('2');
    again.flush(users([user('a')], 40));
    expect(fixture.componentInstance.items().length).toBe(1);
  });

  it('shows a failed load with Retry instead of an empty list', () => {
    const fixture = open(AdminReturnsComponent, { status: 'Pending' });
    const first = ask('returns');
    expect(first.request.params.get('status')).toBe('Pending');
    first.flush({}, { status: 503, statusText: 'x' });
    expect(text(fixture)).toContain(fixture.componentInstance.t('loadReturnsError'));
    expect(text(fixture)).not.toContain(fixture.componentInstance.t('noReturns'));

    (fixture.nativeElement.querySelector('ui-load-error button') as HTMLButtonElement).click();
    ask('returns').flush([]);
    expect(text(fixture)).toContain(fixture.componentInstance.t('noReturns'));
  });

  it('starts a new person with few rights and confirms a changed role', async () => {
    const fixture = open(AdminUsersComponent);
    const page = fixture.componentInstance;
    ask('users').flush(users([user('a')]));
    ask('roles').flush(['Admin', 'Company', 'Customer', 'Employee']);
    page.openCreate();
    expect(page.role).toBe('Employee');
    page.onTab('customers');
    page.openCreate();
    expect(page.role).toBe('Customer');

    const question = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(false);
    page.openEdit(user('a') as never);
    page.role = 'Admin';
    await page.submit();
    expect(question).toHaveBeenCalledTimes(1);
    http.expectNone((r) => r.method === 'PUT');
  });

  it('asks before a side panel with typed text is closed', async () => {
    const fixture = open(AdminUsersComponent);
    const page = fixture.componentInstance;
    ask('users').flush(users([user('a')]));
    page.openCreate();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(page.hasUnsavedChanges()).toBeFalse();

    const input = document.querySelector<HTMLInputElement>('ui-modal input[name="name"]')!;
    input.value = 'New person';
    input.dispatchEvent(new Event('input'));
    expect(page.hasUnsavedChanges()).toBeTrue();
    const question = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(false);
    await page.panel.cancel();
    expect(page.panel.open()).toBeTrue();
    question.and.resolveTo(true);
    await page.panel.cancel();
    expect(page.panel.open()).toBeFalse();
    fixture.destroy();
  });
});

describe('Admin offers list', () => {
  const sale = (id: number, state: string, isDeleted = false) => ({
    id, name: `Sale ${id}`, imageUrl: '', itemCount: 1, startDate: '2026-12-01T00:00:00', endDate: '2027-01-01T00:00:00', isActive: true, state, isDeleted,
  });

  it('trusts the state from the server and can bring a deleted sale back', () => {
    const fixture = open(AdminFlashSalesComponent);
    const page = fixture.componentInstance;
    const list = ask('flash-sales');
    expect(list.request.params.get('includeDeleted')).toBe('true');
    list.flush([sale(1, 'ended'), sale(2, 'live'), sale(3, 'off', true)]);

    const ids = (tab: string) => (page.onTab(tab), page.visible().map((s) => s.id));
    expect(ids('live')).toEqual([2]);
    expect(ids('ended')).toEqual([1]);
    expect(ids('all')).toEqual([1, 2]);
    expect(ids('deleted')).toEqual([3]);

    expect(page.rowMenu(page.visible()[0]).map((item) => item.id)).toEqual(['restore']);
    page.onRowAction('restore', page.visible()[0]);
    ask('flash-sales/3/restore').flush(null);
    ask('flash-sales').flush([sale(3, 'off')]);
    expect(page.visible()).toEqual([]);
  });
});

describe('Service purchase', () => {
  const url = 'service-purchases/5';
  const purchase = (paymentStatus: string) => ({
    id: 5, paymentStatus, serviceStatus: 'Pending', amountPaid: paymentStatus === 'Approved' ? 40 : 0, amountRequested: 40, totalAmount: 100,
    purchaseDate: '2026-12-01T00:00:00',
  });

  it('offers known statuses, keeps an old one, and confirms a payment change', async () => {
    const page = open(AdminServicePurchaseDetailComponent, {}, 5).componentInstance;
    ask(url).flush(purchase('Refused by bank'));
    expect(page.paymentChoices()).toContain('Refused by bank');
    expect(page.paymentChoices()).toContain('Approved');

    const question = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(false);
    page.paymentStatus = 'Approved';
    await page.save();
    http.expectNone((r) => r.method === 'PUT');
    question.and.resolveTo(true);
    await page.save();
    expect(http.expectOne((r) => r.method === 'PUT').request.body.paymentStatus).toBe('Approved');
  });

  it('asks for the paid amount only when the purchase is paid', async () => {
    const fixture = open(AdminServicePurchaseDetailComponent, {}, 5);
    const page = fixture.componentInstance;
    const field = () => fixture.nativeElement.querySelector('input[name="amountPaid"]');
    ask(url).flush(purchase('Pending'));
    fixture.detectChanges();
    expect(field()).toBeNull();
    expect(text(fixture)).toContain('To be paid online');

    page.choosePayment('Approved');
    expect(page.amountPaid).toBe(40);
    page.choosePayment('Rejected');
    expect(page.amountPaid).toBe(0);
    spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(true);
    await page.save();
    const put = http.expectOne((r) => r.method === 'PUT');
    expect(put.request.body.amountPaid).toBeUndefined();
    put.flush(null);

    ask(url).flush(purchase('Approved'));
    fixture.detectChanges();
    expect(field()).not.toBeNull();
    expect(text(fixture)).not.toContain('To be paid online');
  });
});

describe('Stock notifications', () => {
  it('links products only for people who may open them', () => {
    const links = (role: string) => {
      TestBed.resetTestingModule();
      const fixture = open(AdminStockNotificationsComponent);
      TestBed.inject(AuthService)['profileSignal'].set({ roles: [role] } as never);
      ask('stock-notifications').flush({
        items: [{ id: 1, productId: 9, productTitle: 'Whey', email: 'a@x.test', isActive: true, isNotified: false, createdAt: '2026-12-01T00:00:00' }],
        totalCount: 1, page: 1, pageSize: 20,
      });
      expect(text(fixture)).toContain('Whey');
      return fixture.nativeElement.querySelectorAll('a[href="/admin/products/9"]').length;
    };
    expect(links('Employee')).toBe(0);
    expect(links('Admin')).toBeGreaterThan(0);
  });
});

@Component({
  imports: [UiModalComponent],
  template: `
    <ui-modal [open]="true" heading="Panel" (closed)="closed.push('panel')">x</ui-modal>
    <ui-modal [open]="asking" heading="Question" (closed)="closed.push('question')">y</ui-modal>
  `,
})
class TwoPanelsComponent {
  asking = true;
  closed: string[] = [];
}

@Component({
  imports: [UiModalComponent],
  template: `
    <ui-modal [open]="panel()" heading="Filters">
      <div><ui-modal [open]="list()" heading="List">y</ui-modal></div>
    </ui-modal>
  `,
})
class ListInPanelComponent {
  readonly panel = signal(false);
  readonly list = signal(false);
}

/** The list hears Escape first, as in the shop filters. */
@Component({
  imports: [UiModalComponent],
  template: `
    <ui-modal [open]="list()" heading="List" (closed)="list.set(false)">y</ui-modal>
    <ui-modal [open]="panel()" heading="Filters" (closed)="panel.set(false)">x</ui-modal>
  `,
})
class ListBeforePanelComponent {
  readonly panel = signal(false);
  readonly list = signal(false);
}

@Component({
  imports: [UiDataTableComponent],
  template: `
    <ui-data-table [columns]="columns" [rows]="rows" [serverTotal]="serverTotal" [selectable]="true"
      (sortChange)="sorts.push($event)" (selectionChange)="selected = $event.length" />
  `,
})
class TableHostComponent {
  columns = [{ key: 'name', header: 'Name', sortable: true }];
  rows = [{ id: 1, name: 'B' }, { id: 2, name: 'A' }];
  serverTotal: number | null = 90;
  sorts: unknown[] = [];
  selected = 0;
  table = viewChild.required(UiDataTableComponent);
}

describe('Shared table and panels', () => {
  it('closes only the panel in front with Escape', () => {
    const fixture = TestBed.createComponent(TwoPanelsComponent);
    fixture.detectChanges();
    const escape = () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    escape();
    expect(fixture.componentInstance.closed).toEqual(['question']);
    fixture.componentInstance.asking = false;
    fixture.detectChanges();
    escape();
    expect(fixture.componentInstance.closed).toEqual(['question', 'panel']);
    fixture.destroy();
  });

  /** CUS-57. A list inside the filter panel opened behind it. */
  it('shows the panel opened last in front of the others', () => {
    const fixture = TestBed.createComponent(ListInPanelComponent);
    fixture.detectChanges();
    const order = () => [...document.querySelectorAll('ui-modal h2')].map((heading) => heading.textContent!.trim());
    fixture.componentInstance.panel.set(true);
    fixture.detectChanges();
    fixture.componentInstance.list.set(true);
    fixture.detectChanges();
    expect(order()).toEqual(['Filters', 'List']);
    fixture.componentInstance.panel.set(false);
    fixture.detectChanges();
    fixture.componentInstance.panel.set(true);
    fixture.detectChanges();
    expect(order()).toEqual(['List', 'Filters']);
    fixture.destroy();
  });

  it('closes only the front panel when the page updates between two listeners', () => {
    const fixture = TestBed.createComponent(ListBeforePanelComponent);
    fixture.autoDetectChanges();
    fixture.componentInstance.panel.set(true);
    fixture.detectChanges();
    fixture.componentInstance.list.set(true);
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }));
    expect(fixture.componentInstance.list()).toBeFalse();
    expect(fixture.componentInstance.panel()).toBeTrue();
    fixture.destroy();
  });

  it('leaves sorting to the server when the server pages the rows', () => {
    const fixture = TestBed.createComponent(TableHostComponent);
    fixture.detectChanges();
    const names = () => [...fixture.nativeElement.querySelectorAll('tbody tr td:last-child')].map((td) => (td as HTMLElement).textContent!.trim());
    button(fixture, 'Name').click();
    fixture.detectChanges();
    expect(fixture.componentInstance.sorts).toEqual([{ key: 'name', dir: 'asc' }]);
    expect(names()).toEqual(['B', 'A']);
  });

  it('drops a row from the selection when it leaves the list', () => {
    const fixture = TestBed.createComponent(TableHostComponent);
    fixture.detectChanges();
    (fixture.nativeElement.querySelector('tbody input[type=checkbox]') as HTMLInputElement).click();
    expect(fixture.componentInstance.selected).toBe(1);
    fixture.componentInstance.rows = [{ id: 2, name: 'A' }];
    fixture.changeDetectorRef.markForCheck();
    fixture.detectChanges();
    TestBed.flushEffects();
    expect(fixture.componentInstance.selected).toBe(0);
  });
});
