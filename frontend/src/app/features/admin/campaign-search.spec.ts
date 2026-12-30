import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { UiTableColumn } from '../../shared/ui/ui-data-table.component';
import { AdminComboOffersComponent } from './combo-offers/admin-combo-offers.component';
import { AdminFlashSalesComponent } from './flash-sales/admin-flash-sales.component';

describe('Combo and flash sale lists', () => {
  it('search the names in both languages, whatever the screen shows', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    for (const list of [
      TestBed.createComponent(AdminComboOffersComponent).componentInstance,
      TestBed.createComponent(AdminFlashSalesComponent).componentInstance,
    ]) {
      const columns: UiTableColumn[] = list.cols;
      const text = columns.find((c) => c.key === 'title')!.searchText!;
      expect(text({ name: 'Whey Pack', nameAr: 'باقة واى' })).toBe('Whey Pack باقة واى');
      expect(String(text({ name: 'Whey Pack', nameAr: null })).trim()).toBe('Whey Pack');
    }
  });
});
