import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { ServiceSubscriptionService } from '../../core/services/service-subscription.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ServicePurchaseSummary } from '../../core/models/service-purchase.models';
import { serviceBalance } from '../../core/utils/service-balance';
import { serviceTypeLabel, statusLabel } from '../../core/utils/status-label';
import {
  UiBadgeComponent,
  UiEmptyStateComponent, UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  statusVariant,
} from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    IwnDatePipe,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent, UiLoadErrorComponent,
    UiBadgeComponent,
  ],
  templateUrl: './my-subscriptions.component.html',
  styleUrl: './my-subscriptions.component.css',
})
export class MySubscriptionsComponent implements OnInit {
  private readonly servicesApi = inject(ServiceSubscriptionService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);

  readonly purchases = signal<ServicePurchaseSummary[]>([]);
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly statusVariant = statusVariant;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  displayTitle(purchase: ServicePurchaseSummary): string {
    return this.locale.pick(purchase.serviceTitle, purchase.serviceTitleAr);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  typeLabel(type: string | null | undefined): string {
    return serviceTypeLabel(type, (key) => this.t(key));
  }

  balance(purchase: ServicePurchaseSummary): string | null {
    return serviceBalance(purchase, this.locale);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.servicesApi.listMyPurchases().subscribe({
      next: (purchases) => {
        this.purchases.set(purchases);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
