import { Routes } from '@angular/router';
import { UiKey } from '../../core/i18n/ui-text';

export const FLASH_SALE_ROUTES: Routes = [
  {
    path: '',
    data: { seoTitle: 'seoFlashSalesTitle' satisfies UiKey, seoDescription: 'seoFlashSalesDescription' satisfies UiKey },
    loadComponent: () =>
      import('./flash-sale-list.component').then((m) => m.FlashSaleListComponent),
  },
  {
    path: ':id',
    data: { seoDynamic: true, pagePerRecord: true },
    loadComponent: () =>
      import('./flash-sale-detail.component').then((m) => m.FlashSaleDetailComponent),
  },
];
