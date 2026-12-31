import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminProductListItem } from '../../core/models/admin-product.models';
import { AdminComboOffersComponent } from './combo-offers/admin-combo-offers.component';
import { AdminFlashSaleProductsComponent } from './flash-sales/admin-flash-sale-products.component';
import { AdminFlashSaleFormComponent } from './flash-sales/admin-flash-sale-form.component';
import { AdminFlashSalesComponent } from './flash-sales/admin-flash-sales.component';
import { DiscountFieldsComponent } from './discount-fields.component';
import { OfferScheduleComponent } from './offer-schedule.component';
import { AdminServiceOfferFormComponent } from './service-offers/admin-service-offer-form.component';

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
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}), queryParamMap: convertToParamMap({}) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    const text = () => {
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
    };
    return { component: fixture.componentInstance, text, fixture };
  }

  function openSale(...items: object[]) {
    const page = open(AdminFlashSaleFormComponent, 7);
    const url = `${environment.apiBaseUrl}/admin/flash-sales`;
    const sale = { id: 7, name: 'Sale', nameAr: 'Sale', imageUrl: '', ...dates, items };
    http.expectOne(`${url}/7`).flush(sale);
    page.fixture.detectChanges();
    http.match((r) => r.url.endsWith('/announcement')).forEach((r) => r.flush(null));
    const products = page.fixture.debugElement.query(By.directive(AdminFlashSaleProductsComponent)).componentInstance as AdminFlashSaleProductsComponent;
    return { ...page, url, sale, products };
  }

  const saleItem = (id: number, productTitle: string, flashSalePrice: number, flashSaleQuantity: number, normalPrice = 100) => ({
    id, productId: id, productTitle, flashSalePrice, flashSaleQuantity, normalPrice,
  });
  const found = (id: number, productType = 'Simple') => ({ id, title: `P${id}`, imageUrl: '', price: 99.99, productType }) as AdminProductListItem;

  it('prices a found product by its discount and keeps the discount for the next one', () => {
    const { products, text, url } = openSale(saleItem(1, 'Whey', 80, 41));
    products.picker().toggle(found(2));
    products.add();
    http.expectNone(`${url}/7/items`); // No price yet.
    expect(text()).not.toContain('Creatine');

    products.setPercent(20);
    expect(products.price()).toBe(79.99);
    products.quantity.set(37);
    products.add();
    const post = http.expectOne(`${url}/7/items`);
    expect(post.request.body).toEqual({ productId: 2, productVariantId: undefined, flashSalePrice: 79.99, flashSaleQuantity: 37 });
    post.flush(saleItem(2, 'Creatine', 79.99, 37));
    for (const expected of ['Whey', 'Creatine']) expect(text()).toContain(expected);
    expect(text()).not.toContain(products.t('offerNotCheaper'));
    expect(products.picker().isDone(found(2))).toBeTrue();
    expect(products.picker().chosen()).toBeNull();

    products.picker().toggle(found(3));
    expect(products.price()).toBe(79.99);
    products.setPrice(120);
    products.add();
    http.expectOne(`${url}/7/items`).flush(saleItem(3, 'Shaker', 120, 1));
    expect(text()).toContain(products.t('offerNotCheaper'));
  });

  it('goes on to the next variant after adding one', () => {
    const { products, url, text } = openSale();
    products.setPercent(50);
    products.picker().toggle(found(2, 'Variable'));
    http.expectOne(`${environment.apiBaseUrl}/admin/products/2`).flush({
      id: 2, variants: [{ id: 21, price: 40 }, { id: 22, price: 60 }, { id: 23, price: 1, isDeleted: true }],
    });
    // All variants together: the cheapest one counts.
    expect([products.picker().variantId(), products.price()]).toEqual([null, 20]);
    expect(products.picker().dearestPrice()).toBe(60);
    products.picker().setVariant(21);
    expect(products.picker().dearestPrice()).toBeNull();
    products.add();
    http.expectOne(`${url}/7/items`).flush({ ...saleItem(1, 'P2', 20, 10), productId: 2, productVariantId: 21 });
    expect([products.picker().variantId(), products.price()]).toEqual([22, 30]);
    text(); // The page refreshes, so the picker knows the first one is in.
    products.add();
    http.expectOne(`${url}/7/items`).flush({ ...saleItem(3, 'P2', 30, 10), productId: 2, productVariantId: 22 });
    expect(products.picker().chosen()).toBeNull();
  });

  it('saves only what was changed in a product, with the page or alone', () => {
    const { component, products, url, sale } = openSale(saleItem(1, 'Whey', 80, 0), saleItem(2, 'Bar', 5, 9));
    expect(component.hasUnsavedChanges()).toBeFalse();
    products.change(products.items()[0], { price: 75 });
    products.change(products.items()[1], { quantity: 12 });
    expect(component.hasUnsavedChanges()).toBeTrue();

    products.save(products.items()[1]);
    const alone = http.expectOne(`${url}/items/2`);
    expect(alone.request.body).toEqual({ flashSaleQuantity: 12 });
    alone.flush(saleItem(2, 'Bar', 5, 12));

    component.submit();
    http.expectOne(`${url}/7`).flush(sale);
    const withPage = http.expectOne(`${url}/items/1`);
    expect(withPage.request.body).toEqual({ flashSalePrice: 75 });
    withPage.flush({ message: 'No' }, { status: 400, statusText: 'x' });
    expect(component.submitting()).toBeFalse();
    expect(component.hasUnsavedChanges()).toBeTrue(); // Not saved, so still there to try again.

    products.change(products.items()[0], { price: 0 });
    products.save(products.items()[0]);
    http.expectNone(`${url}/items/1`);
    products.undo(products.items()[0]);
    expect(component.hasUnsavedChanges()).toBeFalse();
  });

  it('sets the end of an offer by its length and refuses dates the wrong way round', () => {
    const { component, fixture, text } = open(AdminFlashSaleFormComponent);
    const schedule = () => fixture.debugElement.query(By.directive(OfferScheduleComponent)).componentInstance as OfferScheduleComponent;
    expect(schedule().days()).toBe(2);
    expect(component.hasUnsavedChanges()).toBeFalse();
    schedule().start.set('2026-12-30');
    schedule().setDays(3);
    expect(component.endDate).toBe('2027-01-01');
    expect(component.hasUnsavedChanges()).toBeTrue();
    component.name = component.nameAr = 'Sale';
    component.endDate = '2026-12-29';
    component.submit();
    http.expectNone(() => true);
    expect(component.saveError()).toBe(component.t('offerEndBeforeStart'));
    expect(text()).toContain(component.t('offerEndBeforeStart'));
  });

  it('fields in the shared cards belong to the form of the page', async () => {
    const { component, fixture } = open(AdminServiceOfferFormComponent);
    http.match(() => true).forEach((r) => r.flush([]));
    await fixture.whenStable();
    const field = (name: string) => (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(`[name="${name}"]`)!;
    expect(component.hasUnsavedChanges()).toBeFalse();
    field('discountValue').value = '35';
    field('discountValue').dispatchEvent(new Event('input'));
    field('isActive').click();
    expect(component.hasUnsavedChanges()).toBeTrue();
    expect([component.discountValue, component.isActive]).toEqual([35, false]);

    const discount = fixture.debugElement.query(By.directive(DiscountFieldsComponent)).componentInstance as DiscountFieldsComponent;
    discount.setValue(20);
    discount.setType('FixedAmount');
    component.serviceSubscriptionId = 4;
    component.submit();
    const post = http.expectOne((r) => r.method === 'POST');
    expect(post.request.body).toEqual(jasmine.objectContaining({ discountType: 'FixedAmount', discountValue: 20, isActive: false }));
  });

  it('marks a combo that costs no less than its products', () => {
    const { component, text } = open(AdminComboOffersComponent);
    const combo = (normalPrice: number, itemCount = 2) => ({
      id: 1, name: 'Combo', imageUrl: '', comboPrice: 80, originalPrice: 100, normalPrice, savingsPercent: 20, itemCount, inStock: true, ...dates,
    });
    const list = (r: { url: string }) => r.url === `${environment.apiBaseUrl}/admin/combo-offers`;
    http.expectOne(list).flush([combo(80)]);
    expect(text()).toContain(component.t('offerNotCheaper'));
    for (const fine of [combo(80.01), combo(0, 0)]) {
      component.load();
      http.expectOne(list).flush([fine]);
      expect(text()).not.toContain(component.t('offerNotCheaper'));
    }
  });

  it('marks only the combos that are really out of stock', () => {
    const { component, text } = open(AdminComboOffersComponent);
    const combo = (id: number, inStock: boolean) => ({
      id, name: `Combo ${id}`, imageUrl: '', comboPrice: 80, originalPrice: 100, normalPrice: 100, savingsPercent: 20, itemCount: 63, inStock, ...dates,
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
