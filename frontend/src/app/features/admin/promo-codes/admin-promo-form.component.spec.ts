import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../../environments/environment';
import { ComboOfferSummary } from '../../../core/models/combo-offer.models';
import { ServiceSubscriptionSummary } from '../../../core/models/service.models';
import { AdminPromoFormComponent } from './admin-promo-form.component';

describe('AdminPromoFormComponent pickers', () => {
  it('finds combos and services in other spellings and word orders', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const form = TestBed.createComponent(AdminPromoFormComponent).componentInstance;
    form.allCombos.set([{ id: 1, name: 'Whey Pack', nameAr: 'باقة واى' }, { id: 2, name: 'Amino Pack' }] as ComboOfferSummary[]);
    form.allServices.set([{ id: 3, title: 'Body Scan', titleAr: 'فحص الجسم' }, { id: 4, title: 'Diet Plan', titleAr: 'خطة تغذية' }] as ServiceSubscriptionSummary[]);
    const combos = (search: string) => {
      form.comboSearch = search;
      form.filterCombos();
      return form.comboResults().map((c) => c.id);
    };
    const services = (search: string) => {
      form.serviceSearch = search;
      form.filterServices();
      return form.serviceResults().map((s) => s.id);
    };

    expect(combos('واي باقه')).toEqual([1]);
    expect(combos('pack amino')).toEqual([2]);
    expect(combos(' ')).toEqual([1, 2]);
    expect(services('تغذيه خطه')).toEqual([4]);
    expect(services('omega')).toEqual([]);
  });

  it('keeps the choices and the exclusions of each kind apart', () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 5 }) } } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const url = `${environment.apiBaseUrl}/admin/promo-codes`;
    const fixture = TestBed.createComponent(AdminPromoFormComponent);
    const form = fixture.componentInstance;
    fixture.detectChanges();
    http.expectOne(`${url}/5`).flush({ code: 'A', description: 'A', discountType: 'Percentage', discountValue: 5, startDate: '2026-12-01', endDate: '2026-12-31', isActive: true });
    const exclusions = (...ids: number[]) =>
      http.expectOne(`${url}/5/exclusions`).flush({ products: [], comboOffers: ids.map((id) => ({ id: id + 100, comboOfferId: id, name: `C${id}` })), services: [] });
    exclusions(1);
    form.allCombos.set([{ id: 1, name: 'C1' }, { id: 2, name: 'C2' }] as ComboOfferSummary[]);

    form.openExclusions('combos');
    fixture.detectChanges();
    expect(form.choices('combos').map((r) => r.id)).toEqual([2]);
    expect(form.excluded('combos')).toEqual([{ id: 101, label: 'C1' }]);
    form.exclude('combos', 2);
    http.expectOne((r) => r.method === 'POST').flush(null);
    exclusions(1, 2);
    expect(form.choices('combos')).toEqual([]);
    form.include('combos', 101);
    expect(http.expectOne((r) => r.method === 'DELETE').request.url).toContain('/101');
    fixture.detectChanges();
    expect(form.hasUnsavedChanges()).toBeFalse(); // Exclusions save themselves.
  });
});
