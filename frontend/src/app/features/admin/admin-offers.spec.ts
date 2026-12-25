import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminComboOffersComponent } from './combo-offers/admin-combo-offers.component';
import { AdminFlashSaleFormComponent } from './flash-sales/admin-flash-sale-form.component';
import { AdminFlashSalesComponent } from './flash-sales/admin-flash-sales.component';

const dates = { startDate: '2026-12-01T00:00:00', endDate: '2099-01-01T00:00:00', isActive: true, state: 'live' };

/** The replies below use the field names the API really sends. */
describe('Admin offers', () => {
  let http: HttpTestingController;

  function open<T>(component: Type<T>, id?: number) {
    TestBed.configureTestingModule({
      imports: [component],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    const text = () => {
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
    };
    return { component: fixture.componentInstance, text };
  }

  it('shows an added product in the flash sale and keeps the others', () => {
    const { component, text } = open(AdminFlashSaleFormComponent, 7);
    const url = `${environment.apiBaseUrl}/admin/flash-sales/7`;
    const item = (id: number, productTitle: string, flashSaleQuantity: number) => ({
      id, productId: id, productTitle, flashSalePrice: 10, flashSaleQuantity,
    });
    http.expectOne(url).flush({ id: 7, name: 'Sale', nameAr: 'Sale', imageUrl: '', ...dates, items: [item(1, 'Whey', 41)] });
    component.itemPrice = 10;
    component.itemQty = 37;
    component.addItem({ productId: 2 });
    http.expectOne(`${url}/items`).flush(item(2, 'Creatine', 37));

    const page = text();
    for (const expected of ['Whey', '41', 'Creatine', '37']) expect(page).toContain(expected);
  });

  it('marks only the combos that are really out of stock', () => {
    const { component, text } = open(AdminComboOffersComponent);
    const combo = (id: number, inStock: boolean) => ({
      id, name: `Combo ${id}`, imageUrl: '', comboPrice: 80, originalPrice: 100, savingsPercent: 20, itemCount: 63, inStock, ...dates,
    });
    http.expectOne((r) => r.url === `${environment.apiBaseUrl}/admin/combo-offers`).flush([combo(1, true)]);
    expect(text()).toContain('63');
    expect(text()).not.toContain(component.t('outOfStock'));

    component.load();
    http.expectOne((r) => r.url === `${environment.apiBaseUrl}/admin/combo-offers`).flush([combo(1, false)]);
    expect(text()).toContain(component.t('outOfStock'));
  });

  it('shows how many products a flash sale has', () => {
    const { text } = open(AdminFlashSalesComponent);
    http.expectOne((r) => r.url === `${environment.apiBaseUrl}/admin/flash-sales`).flush([{ id: 1, name: 'Sale', imageUrl: '', itemCount: 63, ...dates }]);
    expect(text()).toContain('63');
  });
});
