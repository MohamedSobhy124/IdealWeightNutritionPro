import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminServiceListItem } from '../../../core/models/admin-service.models';
import { AdminServiceService } from '../../../core/services/admin-service.service';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiFilterBarComponent,
  UiPageHeaderComponent,
  type UiTableColumn,
  UiActionMenuComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { LatestRequest } from '../../../core/utils/list-query';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { serviceTypeLabel } from '../../../core/utils/status-label';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    UiActionMenuComponent,
    RouterLink,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiFilterBarComponent,
  ],
  templateUrl: './admin-services.component.html',
  styleUrl: './admin-services.component.css',
})
export class AdminServicesComponent implements OnInit {
  private readonly servicesApi = inject(AdminServiceService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  readonly router = inject(Router);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly services = signal<AdminServiceListItem[]>([]);
  readonly showInactive = signal(true);
  readonly busyId = signal<number | null>(null);
  private readonly latest = new LatestRequest();

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'imageUrl', header: this.t('image'), noExport: true, hideOnMobile: true },
      { key: 'title', header: this.t('titleEn'), sortable: true },
      { key: 'price', header: this.t('price'), align: 'end' },
      { key: 'serviceType', header: this.t('serviceType'), hideOnMobile: true },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.latest.run(this.servicesApi.list(this.showInactive()), {
      next: (items) => {
        this.services.set(items);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(apiErrorMessage(err, this.t('loadServicesError')));
        this.loading.set(false);
      },
    });
  }

  typeLabel(type: string): string {
    return serviceTypeLabel(type, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  toggleShowInactive(): void {
    this.showInactive.update((v) => !v);
    this.load();
  }

  toggleActive(service: AdminServiceListItem): void {
    this.busyId.set(service.id);
    this.servicesApi.toggle(service.id).subscribe({
      next: () => {
        this.toast.success(this.t(service.isActive ? 'turnedOff' : 'turnedOn'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }

  async deleteService(id: number): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('confirmDeleteService'), this.t('actionCannotBeUndone')))) return;
    this.servicesApi.delete(id).subscribe({
      next: () => {
        this.toast.success(this.t('deletedToast'));
        this.load();
      },
      error: (err) => this.toast.failure(err, this.t('deleteFailed')),
    });
  }

  title(item: AdminServiceListItem): string {
    return this.locale.pick(item.title, item.titleAr ?? item.title);
  }
}
