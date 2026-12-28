import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { FlashSaleSummary } from '../core/models/flash-sale.models';
import { AuthService } from '../core/services/auth.service';
import { LocaleService } from '../core/services/locale.service';
import { CustomerSearchSuggestComponent } from '../layout/customer-search-suggest.component';
import { HomeFlashDealsComponent } from './home/sections/home-flash-deals.component';
import { FlashSaleDetailComponent } from './promotions/flash-sale-detail.component';
import { OffersPageComponent } from './promotions/offers-page.component';

const sale: FlashSaleSummary = { id: 1, name: 'Sale', nameAr: 'تخفيضات', imageUrl: '', startDate: '2026-01-01', endDate: '2030-01-01', productCount: 2 };

@Component({
  standalone: true,
  imports: [HomeFlashDealsComponent],
  template: `<ng-template #card /><app-home-flash-deals [sale]="sale" saleName="x" [cardTemplate]="card" />`,
})
class HomeRowComponent {
  readonly sale = sale;
}

@Component({ standalone: true, template: '' })
class BlankComponent {}

const line = (id: number, title: string, titleAr: string | null) => ({
  id, productId: id * 10, title, titleAr, slug: `p${id}`, imageUrl: '', normalPrice: 20, flashSalePrice: 10, availableQuantity: 50, discountPercent: 50,
});
const product = {
  id: 7, slug: 'p7', title: 'Protein', titleAr: 'بروتين', price: 10, listPrice: 20, inStock: false, imageUrl: '', isNew: false, isTrending: false,
  categoryId: 3, categoryName: 'Sport', brandName: 'Brand', brandNameAr: 'علامة',
};

/** CUS-28: names and labels follow the language of the page. */
describe('The language of names', () => {
  let http: HttpTestingController;
  let locale: LocaleService;

  const answer = (path: string, body: object) => http.match((r) => new URL(r.url, location.origin).pathname.endsWith(path)).forEach((r) => r.flush(body));

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'flash-sales/:id', component: FlashSaleDetailComponent },
          { path: 'offers', component: OffersPageComponent },
          { path: '**', component: BlankComponent },
        ]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    locale = TestBed.inject(LocaleService);
    locale.setLocale('ar');
  });
  // The language is remembered by the browser, which all tests share.
  afterEach(() => locale.setLocale('en'));

  it('the flash sale row on the home page shows the Arabic name, and the English one without it', () => {
    const fixture = TestBed.createComponent(HomeRowComponent);
    fixture.detectChanges();
    answer('/flash-sales/1', { ...sale, items: [line(1, 'Protein', 'بروتين'), line(2, 'Creatine', null)] });
    fixture.detectChanges();
    const names = () => [...fixture.nativeElement.querySelectorAll('.fc__name')].map((e: Element) => e.textContent!.trim());
    const pictures = () => [...fixture.nativeElement.querySelectorAll('.fc img')].map((e) => (e as HTMLImageElement).alt);

    expect(names()).toEqual(['بروتين', 'Creatine']);
    expect(pictures()).toEqual(['بروتين', 'Creatine']);

    locale.setLocale('en');
    fixture.detectChanges();
    expect(names()).toEqual(['Protein', 'Creatine']);
    expect(pictures()).toEqual(['Protein', 'Creatine']);
  });

  it('a product card shows the Arabic brand and says "sold out" in Arabic', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/offers', OffersPageComponent);
    answer('/discounted-products', [product]);
    answer('/flash-sales', []);
    answer('/product-prices', []);
    http.match((r) => r.url.includes('/combo')).forEach((r) => r.flush([]));
    harness.detectChanges();
    const card = () => harness.routeNativeElement!.querySelector('ui-product-card')!;

    expect(card().querySelector('.product-card__brand')!.textContent).toBe('علامة');
    expect(card().querySelector('.product-card__stock')!.textContent!.trim()).toBe('غير متوفر');

    locale.setLocale('en');
    harness.detectChanges();
    expect(card().querySelector('.product-card__brand')!.textContent).toBe('Brand');
    expect(card().querySelector('.product-card__stock')!.textContent!.trim()).toBe('Out of stock');
  });

  it('the search box names the brand, or the category of a product without one', fakeAsync(() => {
    const fixture = TestBed.createComponent(CustomerSearchSuggestComponent);
    fixture.detectChanges();
    answer('/categories', [{ id: 3, name: 'Sport', nameAr: 'رياضة' }]);
    answer('/brands', []);
    const box = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    box.value = 'prot';
    box.dispatchEvent(new Event('focus'));
    box.dispatchEvent(new Event('input'));
    tick(300);
    answer('/products', { items: [product, { ...product, id: 8, slug: 'p8', brandName: null, brandNameAr: null }] });
    answer('/product-prices', []);
    fixture.detectChanges();

    const text = () => (fixture.nativeElement as HTMLElement).textContent!;
    expect(text()).toContain('علامة');
    expect(text()).toContain('رياضة');
    expect(text()).not.toMatch(/Brand|Sport/);
  }));

  describe('on the flash sale page', () => {
    let harness: RouterTestingHarness;
    const heart = () => harness.routeNativeElement!.querySelector('.product-card__wish') as HTMLButtonElement;

    async function openSale(signedIn: boolean) {
      spyOn(TestBed.inject(AuthService), 'isAuthenticated').and.returnValue(signedIn);
      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/flash-sales/1', FlashSaleDetailComponent);
      answer('/wishlist/product-ids', { productIds: [] });
      answer('/flash-sales/1', { ...sale, items: [line(1, 'Protein', 'بروتين')] });
      harness.detectChanges();
    }

    it('the heart saves the product and says what it does in Arabic', async () => {
      await openSale(true);
      expect(heart().getAttribute('aria-label')).toBe('أضف إلى المفضلة');
      expect(harness.routeNativeElement!.querySelector('nav')!.getAttribute('aria-label')).toBe('مسار التنقل');

      heart().click();
      const sent = http.expectOne((r) => r.url.endsWith('/wishlist/toggle'));
      // The product, not the number of the line in the sale.
      expect(sent.request.body).toEqual({ productId: 10 });
      harness.detectChanges();
      expect(heart().disabled).toBeTrue();
      sent.flush({ isInWishlist: true, wishlistCount: 1 });
      harness.detectChanges();
      expect(heart().disabled).toBeFalse();
      expect(heart().getAttribute('aria-pressed')).toBe('true');
      expect(heart().getAttribute('aria-label')).toBe('إزالة من المفضلة');
    });

    it('the heart can be pressed again after a failure', async () => {
      await openSale(true);
      heart().click();
      http.expectOne((r) => r.url.endsWith('/wishlist/toggle')).flush(null, { status: 500, statusText: 'x' });
      harness.detectChanges();
      expect(heart().disabled).toBeFalse();
      expect(heart().getAttribute('aria-pressed')).toBe('false');
    });

    it('the heart leads to the sign-in page when signed out', async () => {
      await openSale(false);
      heart().click();
      await harness.fixture.whenStable();
      http.expectNone((r) => r.url.endsWith('/wishlist/toggle'));
      expect(TestBed.inject(Router).url).toBe('/auth/login?returnUrl=%2Fflash-sales%2F1');
    });
  });
});
