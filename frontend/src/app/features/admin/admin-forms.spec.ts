import { ComponentRef, Type } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminProductListItem } from '../../core/models/admin-product.models';
import { AdminChatService } from '../../core/services/admin-chat.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { AdminShellComponent } from './admin-shell.component';
import { AdminComboOfferProductsComponent } from './combo-offers/admin-combo-offer-products.component';
import { AdminComboOfferFormComponent } from './combo-offers/admin-combo-offer-form.component';
import { OfferAnnouncementComponent } from './offer-announcement.component';
import { OfferProductPickerComponent } from './offer-product-picker.component';
import { AdminOrderDetailComponent } from './orders/admin-order-detail.component';
import { AdminProductOptionsComponent } from './products/admin-product-options.component';
import { AdminProductVariantListComponent } from './products/admin-product-variant-list.component';
import { AdminProductDetailComponent } from './products/admin-product-detail.component';
import { AdminStorefrontThemeComponent } from './storefront-theme/admin-storefront-theme.component';
import { AdminVideoBannerComponent } from './video-banner/admin-video-banner.component';

const api = `${environment.apiBaseUrl}/admin`;
let http: HttpTestingController;

function create<T>(component: Type<T>, id?: number): ComponentFixture<T> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}), queryParamMap: convertToParamMap({}) } } },
    ],
  });
  TestBed.inject(LocaleService).setLocale('en');
  http = TestBed.inject(HttpTestingController);
  return TestBed.createComponent(component);
}

const text = (fixture: ComponentFixture<unknown>) => {
  fixture.detectChanges();
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
};

describe('Admin product variants', () => {
  const url = `${api}/products/7`;
  const variant = (id: number, stockQuantity: number, more = {}) => ({
    id, sku: `S${id}`, price: 50, listPrice: 60, stockQuantity, minimumStockAlert: 5, expiryDate: '2027-05-01T00:00:00', isDeleted: false, ...more,
  });
  const product = (variants: ReturnType<typeof variant>[], productType = 'Variable') => ({
    id: 7, title: 'Whey', titleAr: 'واي', slug: 'whey', imageUrl: '', description: 'd', descriptionAr: 'd', categoryId: 1,
    price: 50, listPrice: 50, stockQuantity: 20, productType, variants, options: [], images: [],
  });

  function open(loaded: ReturnType<typeof product>) {
    const page = create(AdminProductDetailComponent, 7).componentInstance;
    page.ngOnInit();
    http.expectOne(url).flush(loaded);
    return page;
  }
  const put = () => http.expectOne((r) => r.method === 'PUT');

  /** CUS-61. */
  it('keeps info pictures apart from the product photos', () => {
    const page = open({ ...product([]), images: [{ id: 1, imageUrl: 'f', displayOrder: -1, imageInfo: 'INFO_IMAGE' }, { id: 2, imageUrl: 'p', displayOrder: 0 }] as never[] });
    expect(page.photos().map((i) => i.id)).toEqual([2]);
    expect(page.infoImages().map((i) => i.id)).toEqual([1]);
    expect(page.infoLabel(page.infoImages()[0])).toBe('');

    // Saved without a label: it stays an info picture.
    page.infoImages()[0].imageInfo = '';
    page.updateImageInfo(page.infoImages()[0]);
    const kept = put();
    expect(kept.request.body).toEqual({ imageInfo: 'INFO_IMAGE' });
    kept.flush(null);

    page.useAsPhoto(page.infoImages()[0]);
    put().flush(null);
    expect(page.photos().map((i) => i.id)).toEqual([2, 1]);
  });

  it('saves edited variant rows with the product, and only those', () => {
    const page = open(product([variant(1, 5), variant(2, 4)]));
    expect(page.hasUnsavedChanges()).toBeFalse();
    page.variants()[1].price = 45;
    page.variants()[1].listPrice = null as never;
    expect(page.hasUnsavedChanges()).toBeTrue();

    page.save();
    const save = put();
    expect(save.request.url).toBe(url);
    expect(save.request.body.variants).toEqual([
      { id: 2, price: 45, listPrice: 0, minimumStockAlert: 5, sku: 'S2', expiryDate: '2027-05-01' },
    ]);
    expect('stockQuantity' in save.request.body).toBeFalse();
    save.flush(product([variant(1, 5), variant(2, 4, { price: 45, listPrice: 0 })]));
    expect(page.hasUnsavedChanges()).toBeFalse();
  });

  it('stops an empty price and names the row', () => {
    const page = open(product([variant(1, 5)]));
    page.variants()[0].price = null as never;
    page.save();
    http.expectNone((r) => r.method === 'PUT');
    expect(page.fieldError('v-price-1')).toContain('S1');
  });

  it('shows what really is in stock after a conflict and keeps the other rows', () => {
    const page = open(product([variant(1, 5), variant(2, 4)]));
    page.variants()[0].stockQuantity = 9;
    page.variants()[1].price = 45;
    page.save();
    const body = put();
    expect(body.request.body.variants[0].expectedStockQuantity).toBe(5);
    body.flush({ message: 'x' }, { status: 409, statusText: 'Conflict' });
    http.expectOne(url).flush(product([variant(1, 3), variant(2, 4)]));
    expect(page.variants()[0].stockQuantity).toBe(3);
    expect(page.fieldError('v-stock-1')).toContain('3');
    expect(page.variants()[1].price).toBe(45);
    expect(page.hasUnsavedChanges()).toBeTrue();
  });

  it('adds generated variants without losing typed text, and says how many', () => {
    const page = open(product([variant(1, 5)]));
    const toast = spyOn(TestBed.inject(UiToastService), 'success');
    page.title = 'Whey 2';
    page.variants()[0].price = 45;
    page.generateVariants();
    http.expectOne(`${url}/variants/generate`).flush({ created: 1, skipped: 1, message: 'English only' });
    http.expectOne(url).flush(product([variant(1, 5), variant(2, 0)]));
    expect(toast).toHaveBeenCalledOnceWith('1 variants added, 1 already existed.');
    expect(page.title).toBe('Whey 2');
    expect(page.variants().map((v) => v.price)).toEqual([45, 50]);
    expect(page.hasUnsavedChanges()).toBeTrue();
    expect(page.generating()).toBeFalse();
  });

  describe('options and rows', () => {
    const size = { id: 1, name: 'Size', nameAr: 'الحجم', displayOrder: 0, values: [{ id: 11, value: '1kg', valueAr: '١ كجم', displayOrder: 0 }, { id: 12, value: '2kg', valueAr: '٢ كجم', displayOrder: 1 }] };
    const flavor = { id: 2, name: 'Flavor', nameAr: 'النكهة', displayOrder: 1, values: [{ id: 21, value: 'Vanilla', valueAr: 'فانيليا', displayOrder: 0 }] };
    const rows = [variant(1, 5, { variantName: 'Size: 1kg / Flavor: Vanilla' }), variant(2, 0, { variantName: 'Size: 2kg / Flavor: Vanilla' })];

    function show(variants = rows, options: unknown[] = [size, flavor]) {
      const fixture = create(AdminProductDetailComponent, 7);
      fixture.detectChanges();
      http.expectOne(url).flush({ ...product(variants), options });
      http.expectOne(`${url}/options`).flush(options);
      http.match(() => true).forEach((r) => r.flush([]));
      fixture.detectChanges();
      const child = <T>(type: Type<T>) => fixture.debugElement.query(By.directive(type))?.componentInstance as T;
      return { fixture, page: fixture.componentInstance, editor: child(AdminProductOptionsComponent), list: child(AdminProductVariantListComponent) };
    }

    it('adds several values at once in the order typed, and says what is left to create', () => {
      const { fixture, editor } = show();
      expect(editor.missing()).toBe(0);
      Object.assign(editor.text(flavor), { en: 'vanilla, Chocolate,Berry', ar: 'فانيليا، شوكولاتة، توت' });
      editor.addValues(flavor);
      const add = (id: number) => {
        const post = http.expectOne((r) => r.method === 'POST' && r.url === `${url}/options/2/values`);
        post.flush({ id, ...post.request.body });
        return post.request.body;
      };
      expect(add(22)).toEqual({ value: 'Chocolate', valueAr: 'شوكولاتة', displayOrder: 1 });
      expect(add(23)).toEqual({ value: 'Berry', valueAr: 'توت', displayOrder: 2 });
      expect(editor.text(flavor).en).toBe('');
      expect(editor.missing()).toBe(4);
      expect(text(fixture)).toContain('Create variants (4)');

      // An option without values makes nothing.
      editor.addOption({ name: 'Color', nameAr: 'اللون' });
      http.expectOne(`${url}/options`).flush({ id: 3, name: 'Color', nameAr: 'اللون', displayOrder: 2, values: [] });
      expect(text(fixture)).toContain('Add at least one value to “Color”.');
    });

    it('refuses uneven values and reads the comma in 1,000 as part of a number', () => {
      const { editor } = show();
      Object.assign(editor.text(flavor), { en: 'Berry, Mint', ar: 'توت' });
      editor.addValues(flavor);
      http.expectNone((r) => r.method === 'POST');
      Object.assign(editor.text(size), { en: '1,000', ar: '' });
      editor.addValues(size);
      expect(http.expectOne((r) => r.method === 'POST').request.body).toEqual({ value: '1,000', valueAr: '1,000', displayOrder: 2 });
    });

    it('changes only the variants shown, keeps a sold-out row in view while its stock is typed, and undoes', () => {
      const { fixture, page, list } = show([...rows, variant(3, 8, { variantName: 'Size: 1kg / Flavor: Berry' }), variant(4, 9)]);
      list.pick(size.values[0]);
      expect(list.shown().map((v) => v.id)).toEqual([1, 3]);
      list.bulk.price = 45;
      list.bulk.expiryDate = '2028-01-01';
      list.applyBulk();
      expect(page.variants().map((v) => v.price)).toEqual([45, 50, 45, 50]);
      expect(page.variants().map((v) => v.stockQuantity)).toEqual([5, 0, 8, 9]);
      expect(page.hasUnsavedChanges()).toBeTrue();

      list.showAll();
      list.toggleSoldOut();
      list.shown()[0].stockQuantity = 7;
      fixture.detectChanges();
      expect(list.shown().map((v) => v.id)).toEqual([2]);

      page.variants().forEach((v) => page.undoVariant(v));
      expect(page.hasUnsavedChanges()).toBeFalse();
      expect(page.variants().map((v) => v.price)).toEqual([50, 50, 50, 50]);
    });

    it('opens the details of a row when a hidden field has an error', () => {
      const { fixture, page } = show();
      const alert = () => (fixture.nativeElement as HTMLElement).querySelector('#v-min-1');
      expect(alert()).toBeNull();
      page.variants()[0].minimumStockAlert = null as never;
      page.saveVariant(page.variants()[0]);
      http.expectNone((r) => r.method === 'PUT');
      text(fixture);
      expect(alert()?.getAttribute('aria-invalid')).toBe('true');
    });
  });

  it('warns about the stock before a product gets variants, then counts only the variants', async () => {
    const page = open(product([], 'Simple'));
    expect(page.stockTotal()).toBe(20);
    const question = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(false);
    await page.convertToVariable();
    expect(question.calls.mostRecent().args[0].message).toContain('start at 0');
    http.expectNone((r) => r.url.startsWith(url));

    question.and.resolveTo(true);
    await page.convertToVariable();
    http.expectOne((r) => r.url !== url && r.url.startsWith(url)).flush({});
    http.expectOne(url).flush(product([]));
    expect(page.stockTotal()).toBe(0);
    expect(page.hasUnsavedChanges()).toBeFalse();
  });
});

describe('Offer products', () => {
  const found = (id: number, productType: string) => ({ id, title: `P${id}`, productType });

  it('lets staff choose one variant, and marks what is in the offer', fakeAsync(() => {
    const fixture = create(OfferProductPickerComponent);
    const ref = fixture.componentRef as ComponentRef<OfferProductPickerComponent>;
    ref.setInput('taken', [{ productId: 1 }, { productId: 2, productVariantId: 21 }]);
    const picker = fixture.componentInstance;
    picker.search('wh');
    picker.search('whey');
    tick(250);
    const lists = http.match((r) => r.url === `${api}/products`);
    expect(lists.map((r) => r.request.params.get('search'))).toEqual(['whey']); // One request, not one a letter.
    lists[0].flush({ items: [found(1, 'Simple'), found(2, 'Variable'), found(3, 'Simple')] });
    expect(picker.found()!.map((p) => picker.isDone(p))).toEqual([true, false, false]);

    picker.toggle(picker.found()![1]);
    expect(picker.product()).toBeNull(); // Its variants are still on their way.
    http.expectOne(`${api}/products/2`).flush({
      id: 2, variants: [{ id: 21, variantName: 'Vanilla' }, { id: 22, variantName: 'Chocolate' }, { id: 23, variantName: 'Old', isDeleted: true }],
    });
    fixture.detectChanges();
    const chips = [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.admin-chip')];
    expect(chips.map((o) => o.textContent!.trim())).toEqual(['All variants', 'Vanilla', 'Chocolate']);
    expect(chips.map((o) => o.disabled)).toEqual([false, true, false]);

    chips[2].click();
    expect(picker.product()).toEqual({ productId: 2, productVariantId: 22 });
    picker.toggle(picker.found()![2]);
    expect(picker.product()).toEqual({ productId: 3, productVariantId: undefined });
  }));

  it('adds a product to a combo, changes it and prices the combo by what it saves', () => {
    const fixture = create(AdminComboOfferFormComponent, 4);
    const page = fixture.componentInstance;
    fixture.detectChanges();
    const combo = {
      id: 4, name: 'Pack', nameAr: 'باقة', imageUrl: '', comboPrice: 80, startDate: '2026-12-01T00:00:00', endDate: '2099-01-01T00:00:00',
      isActive: true, state: 'live', items: [],
    };
    http.expectOne(`${api}/combo-offers/4`).flush(combo);
    fixture.detectChanges();
    const products = fixture.debugElement.query(By.directive(AdminComboOfferProductsComponent)).componentInstance as AdminComboOfferProductsComponent;
    products.picker().toggle(found(2, 'Variable') as AdminProductListItem);
    http.expectOne(`${api}/products/2`).flush({ id: 2, variants: [{ id: 22, price: 45 }, { id: 23, price: 50 }] });
    products.picker().setVariant(22);
    products.add();
    const post = http.expectOne(`${api}/combo-offers/4/items`);
    expect(post.request.body).toEqual({ productId: 2, productVariantId: 22, quantity: 1, isRequired: true });
    const item = { id: 1, productId: 2, productVariantId: 22, productTitle: 'Whey', variantName: 'Chocolate', normalPrice: 45, quantity: 1, isRequired: true, displayOrder: 0 };
    post.flush(item);
    expect(products.picker().chosen()).toBeNull();
    expect(text(fixture)).toMatch(/Whey ?Chocolate/);

    // The pack costs 80, one piece 45: not cheaper until a second piece goes in.
    expect(text(fixture)).toContain('This combo is not cheaper.');
    const quantity = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('[data-offer-item] input[type="number"]')!;
    quantity.value = '2';
    quantity.dispatchEvent(new Event('input'));
    expect(text(fixture)).toContain('these products cost AED 90.00.');
    expect(text(fixture)).not.toContain('This combo is not cheaper.');
    expect(page.hasUnsavedChanges()).toBeTrue();

    page.setSaving(20);
    expect(page.comboPrice).toBe(72);
    page.submit();
    const put = http.expectOne(`${api}/combo-offers/4`);
    expect(put.request.body.comboPrice).toBe(72);
    put.flush(combo);
    const change = http.expectOne(`${api}/combo-offers/4/items/1`);
    expect(change.request.body).toEqual({ quantity: 2, displayOrder: 0, isRequired: true });
    change.flush({ ...item, quantity: 2 });
    expect(page.hasUnsavedChanges()).toBeFalse();
  });

  it('tells a missing combo from a failed load, which can be tried again', () => {
    const fixture = create(AdminComboOfferFormComponent, 4);
    const page = fixture.componentInstance;
    fixture.detectChanges();
    http.expectOne(`${api}/combo-offers/4`).flush({}, { status: 503, statusText: 'x' });
    expect(page.error()).toBe(page.t('loadRecordError'));
    page.retry();
    expect(page.error()).toBeNull();
    http.expectOne(`${api}/combo-offers/4`).flush({}, { status: 404, statusText: 'x' });
    expect(page.error()).toBe(page.t('comboOfferNotFound'));
  });
});

describe('Offer announcement', () => {
  const url = `${api}/flash-sales/3/announcement`;
  const sent = { status: 'sent', startedAt: '2026-12-25T08:00:00Z', recipients: 5, sent: 4, failed: 1 };

  function open(inputs: Record<string, unknown> = {}) {
    const fixture = create(OfferAnnouncementComponent);
    const all = { offer: 'flash-sales', offerId: 3, live: true, hasItems: true, dirty: false, ...inputs };
    for (const [name, value] of Object.entries(all)) fixture.componentRef.setInput(name, value);
    fixture.detectChanges();
    return fixture;
  }

  it('is ready only for a saved offer that is live and has products', () => {
    const fixture = open({ live: false });
    const page = fixture.componentInstance;
    http.expectOne(url).flush(null, { status: 204, statusText: 'x' });
    expect(page.blocked()).toBe('announceNeedsLive');
    fixture.componentRef.setInput('live', true);
    expect(page.blocked()).toBeNull();
    fixture.componentRef.setInput('dirty', true);
    expect(page.blocked()).toBe('announceNeedsSave');
    fixture.componentRef.setInput('hasItems', false);
    expect(page.blocked()).toBe('announceNeedsItems');
  });

  it('asks first, follows the sending to its end, then stops asking the server', fakeAsync(() => {
    const fixture = open();
    http.expectOne(url).flush(null, { status: 204, statusText: 'x' });
    const question = spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(false);
    void fixture.componentInstance.send();
    tick();
    http.expectNone(url);
    question.and.resolveTo(true);
    void fixture.componentInstance.send();
    tick();
    http.expectOne((r) => r.method === 'POST' && r.url === url).flush({ ...sent, status: 'sending', sent: 0, failed: 0 });
    expect(fixture.componentInstance.busy()).toBeTrue();
    tick(3000);
    http.expectOne(url).flush({}, { status: 503, statusText: 'x' });
    tick(3000);
    http.expectOne(url).flush(sent);
    expect(text(fixture)).toContain('Sent to 4 of 5 subscribers.');
    expect(text(fixture)).toContain('1 emails failed.');
    tick(10_000);
    http.expectNone(url);
    expect(fixture.componentInstance.busy()).toBeFalse();
  }));
});

describe('Admin content and frame', () => {
  it('asks before it deletes the banner video', async () => {
    const page = create(AdminVideoBannerComponent).componentInstance;
    const question = spyOn(TestBed.inject(UiConfirmService), 'danger').and.resolveTo(false);
    await page.removeVideo();
    http.expectNone((r) => r.method === 'DELETE');
    question.and.resolveTo(true);
    await page.removeVideo();
    http.expectOne((r) => r.method === 'DELETE');
  });

  it('does not claim "no theme" when the theme could not be read', () => {
    const fixture = create(AdminStorefrontThemeComponent);
    fixture.detectChanges();
    http.expectOne((r) => r.url.startsWith(api)).flush({}, { status: 503, statusText: 'x' });
    expect(text(fixture)).toContain(fixture.componentInstance.t('loadRecordError'));
    expect(text(fixture)).not.toContain(fixture.componentInstance.t('seasonThemeActive'));
  });

  it('writes the order history in the reader language', () => {
    const page = create(AdminOrderDetailComponent).componentInstance;
    page.auditLogs.set([{ action: 'Ship Order', actionDate: '2026-12-01T00:00:00' }, { action: 'Something new', actionDate: '2026-12-01T00:00:00' }] as never);
    expect(page.auditTimelineItems().map((i) => i.title)).toEqual(['Ship Order', 'Something new']);
    TestBed.inject(LocaleService).setLocale('ar');
    expect(page.auditTimelineItems().map((i) => i.title)).toEqual(['شحن الطلب', 'Something new']);
    TestBed.inject(LocaleService).setLocale('en');
  });

  it('links only pages that exist in the path at the top', () => {
    const shell = create(AdminShellComponent).componentInstance;
    shell.currentUrl.set('/admin/cities/5/areas');
    expect(shell.breadcrumbs().map((c) => c.link)).toEqual(['/admin/dashboard', '/admin/cities', null]);
    shell.currentUrl.set('/admin/orders/5');
    expect(shell.breadcrumbs().map((c) => c.label).at(-1)).toBe('#5');
  });

  it('the top bar shows how many chats wait for an answer', () => {
    const shell = create(AdminShellComponent);
    const alert = () => {
      shell.detectChanges();
      return (shell.nativeElement as HTMLElement).querySelector('#staff-chat-alert')!;
    };
    expect(alert().getAttribute('aria-label')).toBe('Live chat');
    expect(alert().getAttribute('href')).toBe('/admin/live-chat');

    TestBed.inject(AdminChatService).unread.set(3);
    expect(alert().getAttribute('aria-label')).toBe('New chat messages: 3');
    expect(alert().textContent).toContain('3');
    expect(alert().classList).toContain('is-new');
    shell.destroy();
  });
});
