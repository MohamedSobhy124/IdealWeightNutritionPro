import { Routes } from '@angular/router';
import { UiKey } from '../../core/i18n/ui-text';

export const SERVICES_ROUTES: Routes = [
  {
    path: '',
    data: { seoTitle: 'seoServicesTitle' satisfies UiKey, seoDescription: 'seoServicesDescription' satisfies UiKey },
    loadComponent: () =>
      import('./service-list.component').then((m) => m.ServiceListComponent),
  },
  {
    path: 'confirmation/:purchaseId',
    data: { seoNoIndex: true },
    loadComponent: () =>
      import('./service-confirmation.component').then((m) => m.ServiceConfirmationComponent),
  },
  {
    path: ':id/checkout',
    data: { seoNoIndex: true },
    loadComponent: () =>
      import('./service-checkout-page.component').then((m) => m.ServiceCheckoutPageComponent),
  },
  {
    path: ':id',
    data: { seoDynamic: true },
    loadComponent: () =>
      import('./service-detail.component').then((m) => m.ServiceDetailComponent),
  },
];
