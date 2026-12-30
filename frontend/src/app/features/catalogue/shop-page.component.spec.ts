import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { UI } from '../../core/i18n/ui-text';
import { CustomerSearchSuggestComponent } from '../../layout/customer-search-suggest.component';
import { ShopPageComponent } from './shop-page.component';

const product = {
  id: 1, slug: 'whey', title: 'Gold Whey', titleAr: 'واى', price: 100, listPrice: 100, inStock: true, imageUrl: '/x.webp', isNew: false, isTrending: false,
};
const answer = (closestMatches: boolean | undefined, items: object[] = [product]) => ({
  items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1, closestMatches,
});

describe('closest search results', () => {
  function answerProducts(body: object) {
    for (const request of TestBed.inject(HttpTestingController).match((r) => r.url.endsWith('/products'))) request.flush(body);
  }

  function shopNote(body: object): string | undefined {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({ search: 'whey protein' })), snapshot: { queryParamMap: convertToParamMap({}) } } },
      ],
    });
    const fixture = TestBed.createComponent(ShopPageComponent);
    fixture.detectChanges();
    answerProducts(body);
    fixture.detectChanges();
    return (fixture.nativeElement as HTMLElement).querySelector('[role="status"] .shop-closest')?.textContent ?? undefined;
  }

  it('says on the shop page when products are only close matches', () => {
    expect(shopNote(answer(true))).toBeTruthy();
  });

  it('says nothing for full matches, an older API or an empty list', () => {
    for (const body of [answer(false), answer(undefined), answer(true, [])]) {
      expect(shopNote(body)).toBeUndefined();
      TestBed.resetTestingModule();
    }
  });

  it('names the group in the search suggestions', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const fixture = TestBed.createComponent(CustomerSearchSuggestComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    const input = host.querySelector('input')!;
    input.value = 'whey protein';
    input.dispatchEvent(new Event('input'));
    await new Promise((resolve) => setTimeout(resolve, 300));
    answerProducts(answer(true));
    for (const request of TestBed.inject(HttpTestingController).match((r) => r.url.includes('flash'))) request.flush([]);
    fixture.detectChanges();
    const heading = host.querySelector('[role="listbox"] li')!.textContent!.trim();
    expect([UI.searchSuggestClosest.en, UI.searchSuggestClosest.ar] as string[]).toContain(heading);
  });
});
