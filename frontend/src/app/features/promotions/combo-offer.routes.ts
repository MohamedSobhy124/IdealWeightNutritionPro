import { Routes } from '@angular/router';
import { UiKey } from '../../core/i18n/ui-text';

export const COMBO_OFFER_ROUTES: Routes = [
  {
    path: '',
    data: { seoTitle: 'seoCombosTitle' satisfies UiKey, seoDescription: 'seoCombosDescription' satisfies UiKey },
    loadComponent: () =>
      import('./combo-offer-list.component').then((m) => m.ComboOfferListComponent),
  },
  {
    path: ':id',
    data: { seoDynamic: true, pagePerRecord: true },
    loadComponent: () =>
      import('./combo-offer-detail.component').then((m) => m.ComboOfferDetailComponent),
  },
];
