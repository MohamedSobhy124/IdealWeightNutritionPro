import { ChangeDetectionStrategy, Component, inject, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { HasUnsavedChanges } from '../../../core/guards/unsaved-changes.guard';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import {
  AdminCity,
  AdminRemoteArea,
  UpsertAdminRemoteAreaRequest,
} from '../../../core/models/admin-delivery.models';
import { AdminDeliveryService } from '../../../core/services/admin-delivery.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import {
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiFormFieldComponent,
  UiModalComponent,
  UiPageHeaderComponent,
  type UiTableColumn,
  UiAlertComponent,
  UiActionMenuComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { FormPanel } from '../form-panel';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    UiActionMenuComponent,
    UiAlertComponent,
    FormsModule,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiFormFieldComponent,
    UiModalComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
  ],
  templateUrl: './admin-city-areas.component.html',
  styleUrl: './admin-city-areas.component.css',
})
export class AdminCityAreasComponent implements OnInit, HasUnsavedChanges {
  private readonly deliveryApi = inject(AdminDeliveryService);
  private readonly route = inject(ActivatedRoute);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  readonly city = signal<AdminCity | null>(null);
  readonly items = signal<AdminRemoteArea[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly busyId = signal<number | null>(null);
  private readonly form = viewChild(NgForm);
  readonly panel = new FormPanel(this.form);
  readonly editingId = signal<number | null>(null);

  cityId: number | null = null;
  name = '';
  nameAr = '';
  deliveryCharge = 0;
  isActive = true;
  displayOrder = 0;

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      {
        key: 'title',
        header: this.t('title'),
        sortable: true,
        mobile: 'primary',
        value: (row) => this.areaName(row as unknown as AdminRemoteArea),
        searchText: (row) => {
          const item = row as unknown as AdminRemoteArea;
          return `${item.name} ${item.nameAr ?? ''}`;
        },
      },
      { key: 'deliveryCharge', header: this.t('deliveryCharge'), align: 'end' },
      {
        key: 'status',
        header: this.t('productStatus'),
        mobile: 'secondary',
        value: (row) => ((row as unknown as AdminRemoteArea).isActive ? this.t('active') : this.t('inactive')),
      },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  areaName(a: AdminRemoteArea): string {
    return this.locale.pick(a.name, a.nameAr ?? a.name);
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('invalidCity'));
      this.loading.set(false);
      return;
    }
    this.cityId = id;
    this.load();
  }

  load(): void {
    if (!this.cityId) return;
    this.loading.set(true);
    this.error.set(null);
    this.deliveryApi.listCities().subscribe({
      next: (cities) => {
        const found = cities.find((c) => c.id === this.cityId) ?? null;
        this.city.set(found);
        if (!found) {
          this.error.set(this.t('cityNotFound'));
          this.loading.set(false);
          return;
        }
        this.deliveryApi.listRemoteAreas(this.cityId!).subscribe({
          next: (areas) => {
            this.items.set(areas);
            this.loading.set(false);
          },
          error: (err) => {
            this.error.set(apiErrorMessage(err, this.t('loadRemoteAreasError')));
            this.loading.set(false);
          },
        });
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, this.t('loadCitiesError')));
        this.loading.set(false);
      },
    });
  }

  openCreate(): void {
    this.editingId.set(null);
    this.name = '';
    this.nameAr = '';
    this.deliveryCharge = 0;
    this.isActive = true;
    this.displayOrder = 0;
    this.panel.show();
    this.message.set(null);
  }

  openEdit(item: AdminRemoteArea): void {
    this.editingId.set(item.id);
    this.name = item.name;
    this.nameAr = item.nameAr ?? '';
    this.deliveryCharge = item.deliveryCharge;
    this.isActive = item.isActive;
    this.displayOrder = item.displayOrder;
    this.panel.show();
    this.message.set(null);
  }

  hasUnsavedChanges(): boolean {
    return this.panel.dirty();
  }

  submit(): void {
    if (!this.cityId || !this.name.trim()) {
      this.message.set(this.t('remoteAreaRequiredFields'));
      return;
    }

    const request: UpsertAdminRemoteAreaRequest = {
      name: this.name.trim(),
      nameAr: this.nameAr.trim() || undefined,
      deliveryCharge: this.deliveryCharge,
      isActive: this.isActive,
      displayOrder: this.displayOrder,
    };

    const editId = this.editingId();
    this.busyId.set(editId ?? -1);
    this.message.set(null);

    const op =
      editId != null
        ? this.deliveryApi.updateRemoteArea(this.cityId, editId, request)
        : this.deliveryApi.createRemoteArea(this.cityId, request);

    op.subscribe({
      next: () => {
        this.panel.hide();
        this.busyId.set(null);
        this.toast.success(this.t('saved'));
        this.load();
      },
      error: (err) => {
        this.message.set(apiErrorMessage(err, this.t('saveFailed')));
        this.busyId.set(null);
      },
    });
  }

  async remove(item: AdminRemoteArea): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('confirmDeleteRemoteArea'), `${this.areaName(item)}. ${this.t('actionCannotBeUndone')}`))) return;
    this.busyId.set(item.id);
    this.deliveryApi.deleteRemoteArea(item.id).subscribe({
      next: () => {
        this.toast.success(this.t('deletedToast'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }
}
