import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { Observable } from 'rxjs';
import { HasUnsavedChanges } from '../../../core/guards/unsaved-changes.guard';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminCategory, UpsertAdminCategoryRequest } from '../../../core/models/admin-catalogue.models';
import { AdminCatalogueService } from '../../../core/services/admin-catalogue.service';
import { AdminMediaService } from '../../../core/services/admin-service.service';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiActionMenuComponent,
  UiAlertComponent,
  UiFormFieldComponent,
  UiModalComponent,
  UiPageHeaderComponent,
  type UiMenuItem,
  type UiTableColumn,
  type UiTableTab,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { LatestRequest } from '../../../core/utils/list-query';
import { FormPanel } from '../form-panel';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    FormsModule,
    UiPageHeaderComponent,
    UiFormFieldComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiActionMenuComponent,
    UiAlertComponent,
    UiModalComponent,
  ],
  templateUrl: './admin-categories.component.html',
  styleUrl: './admin-categories.component.css',
})
export class AdminCategoriesComponent implements OnInit, HasUnsavedChanges {
  private readonly catalogueApi = inject(AdminCatalogueService);
  private readonly mediaApi = inject(AdminMediaService);
  readonly catalogue = inject(CatalogueService);
  readonly uploadingImage = signal(false);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  readonly items = signal<AdminCategory[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  /** Validation/save problem shown inside the drawer. */
  readonly formError = signal<string | null>(null);
  readonly busyId = signal<number | null>(null);
  private readonly form = viewChild(NgForm);
  readonly panel = new FormPanel(this.form);
  readonly editingId = signal<number | null>(null);

  private readonly latest = new LatestRequest();
  name = '';
  nameAr = '';
  description = '';
  descriptionAr = '';
  imageUrl = '';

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
        hideable: false,
        value: (row) => this.categoryName(row as unknown as AdminCategory),
        searchText: (row) => {
          const item = row as unknown as AdminCategory;
          return `${item.name} ${item.nameAr}`;
        },
      },
      {
        key: 'status',
        header: this.t('productStatus'),
        mobile: 'secondary',
        value: (row) => ((row as unknown as AdminCategory).isDeleted ? this.t('deleted') : this.t('active')),
      },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  categoryName(c: AdminCategory): string {
    return this.locale.pick(c.name, c.nameAr);
  }

  readonly tabs = computed<UiTableTab[]>(() => {
    this.locale.isArabic();
    return [
      { value: 'active', label: this.t('active') },
      { value: 'deleted', label: this.t('deleted') },
      { value: 'all', label: this.t('productFilterAll') },
    ];
  });

  readonly activeTab = signal<'active' | 'deleted' | 'all'>('active');

  onTab(value: string): void {
    this.activeTab.set(value === 'all' || value === 'deleted' ? value : 'active');
    this.load();
  }

  rowMenu(item: AdminCategory): UiMenuItem[] {
    return [
      { id: 'edit', label: this.t('edit'), icon: 'edit' },
      { id: 'delete', label: this.t('remove'), icon: 'delete_outline', danger: true, dividerBefore: true, hidden: item.isDeleted },
      { id: 'restore', label: this.t('restoreProduct'), icon: 'restore_from_trash', dividerBefore: true, hidden: !item.isDeleted },
    ];
  }

  onRowAction(id: string, item: AdminCategory): void {
    if (id === 'edit') this.openEdit(item);
    if (id === 'delete') void this.remove(item);
    if (id === 'restore') this.run(item, this.catalogueApi.restoreCategory(item.id), 'restoredToast');
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    const tab = this.activeTab();
    this.latest.run(this.catalogueApi.listCategories(tab !== 'active'), {
      next: (items) => {
        this.items.set(tab === 'deleted' ? items.filter((item) => item.isDeleted) : items);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(apiErrorMessage(err, this.t('loadCategoriesError')));
        this.loading.set(false);
      },
    });
  }

  openCreate(): void {
    this.editingId.set(null);
    this.name = '';
    this.nameAr = '';
    this.description = '';
    this.descriptionAr = '';
    this.imageUrl = '';
    this.panel.show();
    this.formError.set(null);
  }

  openEdit(item: AdminCategory): void {
    this.editingId.set(item.id);
    this.name = item.name;
    this.nameAr = item.nameAr;
    this.description = item.description;
    this.descriptionAr = item.descriptionAr;
    this.imageUrl = item.imageUrl ?? '';
    this.panel.show();
    this.formError.set(null);
  }

  hasUnsavedChanges(): boolean {
    return this.panel.dirty();
  }

  submit(): void {
    if (!this.name.trim() || !this.nameAr.trim()) {
      this.formError.set(this.t('categoryRequiredFields'));
      return;
    }

    const request: UpsertAdminCategoryRequest = {
      name: this.name.trim(),
      nameAr: this.nameAr.trim(),
      description: this.description.trim(),
      descriptionAr: this.descriptionAr.trim(),
      imageUrl: this.imageUrl.trim() || undefined,
    };

    const editId = this.editingId();
    this.busyId.set(editId ?? -1);
    this.formError.set(null);

    const op =
      editId != null
        ? this.catalogueApi.updateCategory(editId, request)
        : this.catalogueApi.createCategory(request);

    op.subscribe({
      next: () => {
        this.panel.hide();
        this.busyId.set(null);
        this.toast.success(this.t('saved'));
        this.load();
      },
      error: (err) => {
        this.formError.set(apiErrorMessage(err, this.t('saveFailed')));
        this.busyId.set(null);
      },
    });
  }

  onImageSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    const id = this.editingId();
    if (!file || id == null) return;
    this.uploadingImage.set(true);
    this.formError.set(null);
    this.mediaApi.uploadCategoryImage(id, file).subscribe({
      next: (res) => {
        this.imageUrl = res.imageUrl;
        this.uploadingImage.set(false);
        this.load();
      },
      error: (err) => {
        this.formError.set(apiErrorMessage(err, this.t('uploadFailed')));
        this.uploadingImage.set(false);
      },
    });
    input.value = '';
  }

  async remove(item: AdminCategory): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('confirmDeleteCategory'), this.categoryName(item) + '. ' + this.t('deleteCanRestore'), this.t('remove')))) return;
    this.run(item, this.catalogueApi.deleteCategory(item.id), 'deletedToast');
  }

  private run(item: AdminCategory, request: Observable<unknown>, done: AdminUiKey): void {
    this.busyId.set(item.id);
    request.subscribe({
      next: () => {
        this.toast.success(this.t(done));
        this.busyId.set(null);
        this.load();
      },
      error: (err: unknown) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }
}
