import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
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
});
