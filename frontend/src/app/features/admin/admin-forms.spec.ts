import { ComponentRef, Type } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminChatService } from '../../core/services/admin-chat.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { AdminShellComponent } from './admin-shell.component';
import { AdminComboOfferFormComponent } from './combo-offers/admin-combo-offer-form.component';
import { OfferAnnouncementComponent } from './offer-announcement.component';
import { OfferProduct, OfferProductPickerComponent } from './offer-product-picker.component';
import { AdminOrderDetailComponent } from './orders/admin-order-detail.component';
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

  it('lets staff choose one variant, and hides only simple products that are in the offer', () => {
    const fixture = create(OfferProductPickerComponent);
    const ref = fixture.componentRef as ComponentRef<OfferProductPickerComponent>;
    ref.setInput('taken', [{ productId: 1 }, { productId: 2, productVariantId: 21 }]);
    const picker = fixture.componentInstance;
    const added: OfferProduct[] = [];
    picker.add.subscribe((p) => added.push(p));
    picker.term = 'whey';
    picker.search();
    http.expectOne((r) => r.url === `${api}/products`).flush({ items: [found(1, 'Simple'), found(2, 'Variable'), found(3, 'Simple')] });
    expect(picker.results().map((p) => p.id)).toEqual([2, 3]);

    picker.choose(picker.results()[0]);
    http.expectOne(`${api}/products/2`).flush({
      id: 2, variants: [{ id: 21, variantName: 'Vanilla' }, { id: 22, variantName: 'Chocolate' }, { id: 23, variantName: 'Old', isDeleted: true }],
    });
    fixture.detectChanges();
    const options = [...(fixture.nativeElement as HTMLElement).querySelectorAll('option')];
    expect(options.map((o) => o.textContent!.trim())).toEqual(['All variants', 'Vanilla', 'Chocolate']);
    expect(options.map((o) => o.disabled)).toEqual([false, true, false]);

    picker.variantId = 22;
    picker.emit(picker.results()[0]);
    picker.emit(picker.results()[1]);
    expect(added).toEqual([{ productId: 2, productVariantId: 22 }, { productId: 3, productVariantId: undefined }]);
  });

  it('sends the variant with a combo item and shows its name', () => {
    const fixture = create(AdminComboOfferFormComponent, 4);
    fixture.detectChanges();
    const combo = {
      id: 4, name: 'Pack', nameAr: 'باقة', imageUrl: '', comboPrice: 80, startDate: '2026-12-01T00:00:00', endDate: '2099-01-01T00:00:00',
      isActive: true, state: 'live', items: [],
    };
    http.expectOne(`${api}/combo-offers/4`).flush(combo);
    fixture.componentInstance.addItem({ productId: 2, productVariantId: 22 });
    const post = http.expectOne(`${api}/combo-offers/4/items`);
    expect(post.request.body.productVariantId).toBe(22);
    post.flush({ id: 1, productId: 2, productVariantId: 22, productTitle: 'Whey', variantName: 'Chocolate', normalPrice: 45, quantity: 1, isRequired: true });
    expect(text(fixture)).toMatch(/Whey ?Chocolate/);

    // The pack costs 80, one piece 45: not cheaper until a second piece goes in.
    expect(text(fixture)).toContain('This combo is not cheaper.');
    const quantity = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('li input[type="number"]')!;
    quantity.value = '2';
    quantity.dispatchEvent(new Event('input'));
    expect(text(fixture)).toContain('these products cost AED 90.00.');
    expect(text(fixture)).not.toContain('This combo is not cheaper.');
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
      return (shell.nativeElement as HTMLElement).querySelector('#admin-chat-alert')!;
    };
    expect(alert().getAttribute('aria-label')).toBe('Live chat');
    expect(alert().getAttribute('href')).toBe('/admin/live-chat');

    TestBed.inject(AdminChatService).unread.set(3);
    expect(alert().getAttribute('aria-label')).toBe('New chat messages: 3');
    expect(alert().textContent).toContain('3');
    expect(alert().classList).toContain('admin-chat-alert--new');
    shell.destroy();
  });
});
