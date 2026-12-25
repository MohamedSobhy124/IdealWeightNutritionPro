import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UnsavedChangesForm } from '../../../core/guards/unsaved-changes-form';
import { AdminBrand, AdminCategory } from '../../../core/models/admin-catalogue.models';
import { AdminProductContent } from '../../../core/models/admin-product.models';
import { AdminCatalogueService } from '../../../core/services/admin-catalogue.service';
import { AdminProductService } from '../../../core/services/admin-product.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiCardComponent,
  UiLoadErrorComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  type UiFormError,
} from '../../../shared/ui';
import { AdminProductContentFieldsComponent } from './admin-product-content-fields.component';
import { previewSlug, SLUG_MAX_LENGTH, TITLE_AR_MAX_LENGTH } from './product-form.utils';
import { apiErrorMessage } from '../../../core/utils/api-error';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    AdminProductContentFieldsComponent,
  ],
  templateUrl: './admin-product-create.component.html',
  styleUrl: './admin-product-create.component.css',
})
export class AdminProductCreateComponent extends UnsavedChangesForm implements OnInit {
  private readonly productsApi = inject(AdminProductService);
  private readonly adminCatalogue = inject(AdminCatalogueService);
  private readonly router = inject(Router);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);

  readonly categories = signal<AdminCategory[]>([]);
  readonly brands = signal<AdminBrand[]>([]);
  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  readonly formErrors = signal<UiFormError[]>([]);
  readonly slugMax = SLUG_MAX_LENGTH;
  readonly titleArMax = TITLE_AR_MAX_LENGTH;

  title = '';
  titleAr = '';
  content: AdminProductContent = {
    description: '',
    descriptionAr: '',
    suggestedUse: '',
    suggestedUseAr: '',
    healthNotes: '',
    healthNotesAr: '',
    specification: '',
    specificationAr: '',
  };
  /** When false the slug follows the title and the server generates the unique value. */
  slugManual = false;
  slug = '';
  productType: 'Simple' | 'Variable' = 'Simple';
  categoryId: number | null = null;
  brandId: number | null = null;
  price = 0;
  listPrice = 0;
  storeCost: number | null = null;
  stockQuantity = 0;
  minimumStockAlert = 5;
  isNew = false;
  isTrending = false;
  allowFreeDelivery = false;
  freeDeliveryMinimumAmount = 0;
  expiryDate = '';

  readonly fieldErrorFn = (id: string) => this.fieldError(id);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    // Admin endpoints with includeDeleted=false, so deleted categories/brands are never offered.
    forkJoin({
      categories: this.adminCatalogue.listCategories(false),
      brands: this.adminCatalogue.listBrands(false),
    }).subscribe({
      next: ({ categories, brands }) => {
        const activeCategories = categories.filter((c) => !c.isDeleted);
        this.categories.set(activeCategories);
        this.brands.set(brands.filter((b) => !b.isDeleted));
        if (activeCategories.length > 0) this.categoryId = activeCategories[0].id;
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('loadCategoriesError'));
        this.loading.set(false);
      },
    });
  }

  categoryLabel(c: AdminCategory | AdminBrand): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  slugValue(): string {
    return this.slugManual ? this.slug : previewSlug(this.title);
  }

  toggleSlugManual(): void {
    if (!this.slugManual) this.slug = previewSlug(this.title);
    this.slugManual = !this.slugManual;
  }

  submit(): void {
    const errors = this.validate();
    this.formErrors.set(errors);
    const categoryId = this.categoryId;
    if (errors.length || categoryId == null) return;

    this.submitting.set(true);
    const trimOrNull = (v?: string | null) => (v && v.trim() ? v.trim() : null);

    this.productsApi
      .create({
        title: this.title.trim(),
        titleAr: this.titleAr.trim(),
        description: this.content.description.trim(),
        descriptionAr: this.content.descriptionAr.trim(),
        suggestedUse: trimOrNull(this.content.suggestedUse),
        suggestedUseAr: trimOrNull(this.content.suggestedUseAr),
        healthNotes: trimOrNull(this.content.healthNotes),
        healthNotesAr: trimOrNull(this.content.healthNotesAr),
        specification: trimOrNull(this.content.specification),
        specificationAr: trimOrNull(this.content.specificationAr),
        productType: this.productType,
        slug: this.slugManual && this.slug.trim() ? this.slug.trim() : undefined,
        categoryId,
        brandId: this.brandId ?? undefined,
        price: this.price,
        listPrice: this.listPrice > 0 ? this.listPrice : this.price,
        storeCost: this.storeCost,
        stockQuantity: this.stockQuantity,
        minimumStockAlert: this.minimumStockAlert,
        isNew: this.isNew,
        isTrending: this.isTrending,
        allowFreeDelivery: this.allowFreeDelivery,
        freeDeliveryMinimumAmount: this.freeDeliveryMinimumAmount,
        expiryDate: this.expiryDate || undefined,
      })
      .subscribe({
        next: (product) => {
          this.submitting.set(false);
          this.markSaved();
          this.toast.success(this.t('productCreated'));
          // Variable products land on the options builder; simple ones on the editor top.
          void this.router.navigate(['/admin/products', product.id], {
            fragment: this.productType === 'Variable' ? 'pd-options' : undefined,
          });
        },
        error: (err) => {
          this.toast.error(apiErrorMessage(err, this.t('saveFailed')));
          this.submitting.set(false);
        },
      });
  }

  private validate(): UiFormError[] {
    const errors: UiFormError[] = [];
    const bad = (n: unknown) => n === null || n === undefined || n === '' || Number.isNaN(Number(n)) || Number(n) < 0;
    if (!this.title.trim()) errors.push({ fieldId: 'pc-title', message: this.t('titleRequired') });
    if (!this.titleAr.trim()) errors.push({ fieldId: 'pc-title-ar', message: this.t('titleArRequired') });
    else if (this.titleAr.trim().length > TITLE_AR_MAX_LENGTH) errors.push({ fieldId: 'pc-title-ar', message: this.t('titleArTooLong') });
    if (!this.content.description.trim()) errors.push({ fieldId: 'pc-desc', message: this.t('descriptionRequired') });
    if (!this.content.descriptionAr.trim()) errors.push({ fieldId: 'pc-desc-ar', message: this.t('descriptionArRequired') });
    if (this.slugManual && this.slug.trim().length > SLUG_MAX_LENGTH) errors.push({ fieldId: 'pc-slug', message: this.t('slugTooLong') });
    if (this.categoryId == null) errors.push({ fieldId: 'pc-category', message: this.t('categoryRequired') });
    if (bad(this.price)) errors.push({ fieldId: 'pc-price', message: this.t('priceRequired') });
    if (this.productType === 'Simple' && bad(this.stockQuantity)) errors.push({ fieldId: 'pc-stock', message: this.t('stockRequired') });
    if (this.allowFreeDelivery && bad(this.freeDeliveryMinimumAmount)) {
      errors.push({ fieldId: 'pc-free-min', message: this.t('freeDeliveryMinimumInvalid') });
    }
    return errors;
  }

  fieldError(id: string): string | null {
    return this.formErrors().find((e) => e.fieldId === id)?.message ?? null;
  }

  cancel(): void {
    void this.router.navigate(['/admin/products']);
  }
}
