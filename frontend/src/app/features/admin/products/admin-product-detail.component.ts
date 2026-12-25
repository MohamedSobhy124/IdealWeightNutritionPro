import { ChangeDetectionStrategy, Component, computed, HostListener, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HasUnsavedChanges } from '../../../core/guards/unsaved-changes.guard';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminBrand, AdminCategory } from '../../../core/models/admin-catalogue.models';
import {
  AdminProductContent,
  AdminProductDetail,
  AdminProductImage,
  AdminProductOption,
  AdminProductVariant,
  UpdateAdminProductVariantRequest,
} from '../../../core/models/admin-product.models';
import { AdminCatalogueService } from '../../../core/services/admin-catalogue.service';
import { AdminProductService } from '../../../core/services/admin-product.service';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiBadgeComponent,
  UiCardComponent,
  UiLoadErrorComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  type UiFormError,
  type UiFormSection,
} from '../../../shared/ui';
import { AdminProductContentFieldsComponent } from './admin-product-content-fields.component';
import { previewSlug, SLUG_MAX_LENGTH, stockEdit, TITLE_AR_MAX_LENGTH } from './product-form.utils';
import { isNotFound } from '../../../core/utils/load-failure';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
    UiBadgeComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    IwnCurrencyPipe,
    AdminProductContentFieldsComponent,
  ],
  templateUrl: './admin-product-detail.component.html',
  styleUrl: './admin-product-detail.component.css',
})
export class AdminProductDetailComponent implements OnInit, HasUnsavedChanges {
  private readonly route = inject(ActivatedRoute);
  private readonly productsApi = inject(AdminProductService);
  private readonly adminCatalogue = inject(AdminCatalogueService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);
  private readonly router = inject(Router);

  readonly product = signal<AdminProductDetail | null>(null);
  readonly variants = signal<AdminProductVariant[]>([]);
  readonly options = signal<AdminProductOption[]>([]);
  readonly images = signal<AdminProductImage[]>([]);
  readonly uploading = signal(false);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly converting = signal(false);
  readonly generating = signal(false);
  readonly optionBusy = signal(false);
  readonly variantBusyId = signal<number | null>(null);
  readonly variantImageUploadingId = signal<number | null>(null);
  readonly infoImageUploading = signal(false);
  readonly error = signal<string | null>(null);
  readonly formErrors = signal<UiFormError[]>([]);
  readonly addOptionOpen = signal(false);
  /** All categories/brands incl. deleted; the selects show active ones plus the product's current one. */
  private readonly allCategories = signal<AdminCategory[]>([]);
  private readonly allBrands = signal<AdminBrand[]>([]);
  readonly slugMax = SLUG_MAX_LENGTH;
  readonly titleArMax = TITLE_AR_MAX_LENGTH;
  readonly fieldErrorFn = (id: string) => this.fieldError(id);
  /** Bumped by the content-fields child so the OnPush form bar re-reads the dirty state. */
  readonly contentTick = signal(0);
  readonly onContentChange = () => this.contentTick.update((n) => n + 1);
  /** JSON of the main form fields as last loaded/saved; compared to detect unsaved edits. */
  private savedSnapshot = '';

  /** Units for sale: a product with variants has only what its variants hold. */
  readonly stockTotal = computed(() => {
    const product = this.product();
    if (product?.productType !== 'Variable') return product?.stockQuantity ?? 0;
    return product.variants.reduce((sum, variant) => sum + variant.stockQuantity, 0);
  });

  title = '';
  titleAr = '';
  slug = '';
  categoryId: number | null = null;
  brandId: number | null = null;
  content: AdminProductContent = { description: '', descriptionAr: '' };
  price = 0;
  listPrice = 0;
  storeCost: number | null = null;
  stockQuantity = 0;
  minimumStockAlert = 5;
  isNew = false;
  isTrending = false;
  allowFreeDelivery = false;
  freeDeliveryMinimumAmount = 0;
  isDeleted = false;
  expiryDate = '';

  newOptionName = '';
  newOptionNameAr = '';
  newOptionOrder = 0;
  newValueText: Record<number, string> = {};
  newValueTextAr: Record<number, string> = {};
  newValueOrder: Record<number, number> = {};

  // ---- Form layout, dirty state, validation -----------------------------
  readonly sections = computed<UiFormSection[]>(() => {
    const errors = this.formErrors();
    const count = (ids: string[]) => errors.filter((e) => e.fieldId && ids.includes(e.fieldId)).length;
    const list: UiFormSection[] = [
      { id: 'pd-basic', label: this.t('sectionBasicInfo'), errors: count(['pd-title', 'pd-title-ar', 'pd-slug', 'pd-category', 'pd-desc', 'pd-desc-ar']) },
      { id: 'pd-pricing', label: this.t('sectionPricing'), errors: count(['pd-price', 'pd-list', 'pd-stock']) },
      { id: 'pd-status', label: this.t('sectionVisibility') },
    ];
    if (this.product()?.productType === 'Simple') {
      list.push({ id: 'pd-variant-setup', label: this.t('sectionVariantSetup') });
    } else {
      list.push({ id: 'pd-options', label: this.t('productOptions') });
      if (this.variants().length) {
        list.push({ id: 'pd-variants', label: this.t('variants'), errors: errors.filter((e) => e.fieldId?.startsWith('v-')).length });
      }
    }
    list.push({ id: 'pd-images', label: this.t('images') });
    return list;
  });

  discountPercent(): number {
    if (!this.listPrice || this.price >= this.listPrice) return 0;
    return Math.round((1 - this.price / this.listPrice) * 100);
  }

  private formSnapshot(): string {
    return JSON.stringify([
      this.title, this.titleAr, this.slug, this.categoryId, this.brandId, this.content,
      this.price, this.listPrice, this.storeCost, !this.isVariable() && this.stockQuantity !== this.product()?.stockQuantity, this.minimumStockAlert,
      this.isNew, this.isTrending, this.allowFreeDelivery, this.freeDeliveryMinimumAmount, this.isDeleted, this.expiryDate,
    ]);
  }

  hasUnsavedChanges(): boolean {
    this.contentTick();
    return !!this.product() && !this.saving() && (this.formSnapshot() !== this.savedSnapshot || this.changedVariants().length > 0);
  }

  /** Rows edited since they were loaded or saved. */
  private changedVariants(): AdminProductVariant[] {
    return this.variants().filter((variant) => this.isVariantChanged(variant));
  }

  isVariantChanged(variant: AdminProductVariant): boolean {
    const row = (v: AdminProductVariant) =>
      JSON.stringify([v.price, v.listPrice || 0, v.stockQuantity, v.minimumStockAlert, v.expiryDate || '']);
    const loaded = this.loadedVariant(variant.id);
    return !!loaded && row(loaded) !== row(variant);
  }

  /** One edited row for the API. The API keeps the old list price when none is sent, so a cleared one is 0. */
  private variantRequest(variant: AdminProductVariant): UpdateAdminProductVariantRequest {
    return {
      id: variant.id,
      price: variant.price,
      listPrice: variant.listPrice || 0,
      ...stockEdit(this.loadedVariant(variant.id)?.stockQuantity, variant.stockQuantity),
      minimumStockAlert: variant.minimumStockAlert,
      sku: variant.sku,
      expiryDate: variant.expiryDate || undefined,
    };
  }

  @HostListener('window:beforeunload', ['$event'])
  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  private validate(): UiFormError[] {
    const errors: UiFormError[] = [];
    const bad = (n: unknown) => n === null || n === undefined || n === '' || Number.isNaN(Number(n)) || Number(n) < 0;
    if (!this.title.trim()) errors.push({ fieldId: 'pd-title', message: this.t('titleRequired') });
    if (!this.titleAr.trim()) errors.push({ fieldId: 'pd-title-ar', message: this.t('titleArRequired') });
    else if (this.titleAr.trim().length > TITLE_AR_MAX_LENGTH) errors.push({ fieldId: 'pd-title-ar', message: this.t('titleArTooLong') });
    if (this.slug.trim().length > SLUG_MAX_LENGTH) errors.push({ fieldId: 'pd-slug', message: this.t('slugTooLong') });
    if (this.categoryId == null) errors.push({ fieldId: 'pd-category', message: this.t('categoryRequired') });
    if (!this.content.description.trim()) errors.push({ fieldId: 'pd-desc', message: this.t('descriptionRequired') });
    if (!this.content.descriptionAr.trim()) errors.push({ fieldId: 'pd-desc-ar', message: this.t('descriptionArRequired') });
    if (bad(this.price)) errors.push({ fieldId: 'pd-price', message: this.t('priceRequired') });
    if (bad(this.listPrice)) errors.push({ fieldId: 'pd-list', message: this.t('listPriceRequired') });
    if (this.product()?.productType === 'Simple' && bad(this.stockQuantity)) {
      errors.push({ fieldId: 'pd-stock', message: this.t('stockRequired') });
    }
    if (this.allowFreeDelivery && bad(this.freeDeliveryMinimumAmount)) {
      errors.push({ fieldId: 'pd-free-min', message: this.t('freeDeliveryMinimumInvalid') });
    }
    for (const variant of this.changedVariants()) errors.push(...this.variantErrors(variant));
    return errors;
  }

  private variantErrors(variant: AdminProductVariant): UiFormError[] {
    const bad = (n: unknown) => n == null || n === '' || Number.isNaN(Number(n)) || Number(n) < 0;
    const error = (field: string, key: AdminUiKey): UiFormError => ({
      fieldId: `v-${field}-${variant.id}`,
      message: `${this.variantShortLabel(variant)}: ${this.t(key)}`,
    });
    const errors: UiFormError[] = [];
    if (bad(variant.price)) errors.push(error('price', 'priceRequired'));
    if (bad(variant.stockQuantity)) errors.push(error('stock', 'stockRequired'));
    if (bad(variant.minimumStockAlert)) errors.push(error('min', 'minStockRequired'));
    return errors;
  }

  fieldError(id: string): string | null {
    return this.formErrors().find((e) => e.fieldId === id)?.message ?? null;
  }

  cancel(): void {
    void this.router.navigate(['/admin/products']);
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('invalidProduct'));
      this.loading.set(false);
      return;
    }

    this.loadProduct(id);
    this.adminCatalogue.listCategories(true).subscribe({ next: (list) => this.allCategories.set(list) });
    this.adminCatalogue.listBrands(true).subscribe({ next: (list) => this.allBrands.set(list) });
  }

  readonly categoryOptions = computed(() => {
    const current = this.product()?.categoryId;
    return this.allCategories().filter((c) => !c.isDeleted || c.id === current);
  });

  readonly brandOptions = computed(() => {
    const current = this.product()?.brandId;
    return this.allBrands().filter((b) => !b.isDeleted || b.id === current);
  });

  optionLabelOf(item: AdminCategory | AdminBrand): string {
    return this.locale.pick(item.name, item.nameAr || item.name);
  }

  /** Clears the slug so the server regenerates it from the current English title. */
  regenerateSlug(): void {
    this.slug = '';
  }

  slugPreview(): string {
    return previewSlug(this.title);
  }

  loadProduct(id: number): void {
    this.productsApi.get(id).subscribe({
      next: (product) => {
        this.applyProduct(product);
        if (product.productType === 'Variable') {
          this.loadOptions(id);
        }
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(this.t(isNotFound(err) ? 'productNotFound' : 'loadRecordError'));
        this.loading.set(false);
      },
    });
  }

  /** Fills empty fields and cuts dates to what a date box holds, so an untouched row equals the loaded one. */
  private forEditing(variants: AdminProductVariant[]): AdminProductVariant[] {
    return variants
      .filter((v) => !v.isDeleted)
      .map((v) => ({
        ...v,
        minimumStockAlert: v.minimumStockAlert ?? 5,
        expiryDate: v.expiryDate ? v.expiryDate.slice(0, 10) : undefined,
      }));
  }

  /** Reads type, variants and options again after they changed on the server. Edits not saved yet stay. */
  private refreshVariants(productId: number, done: () => void): void {
    this.productsApi.get(productId).subscribe({
      next: (fresh) => {
        const edited = new Map(this.changedVariants().map((v) => [v.id, { now: v, loaded: this.loadedVariant(v.id)! }]));
        const variants = this.forEditing(fresh.variants);
        this.variants.set(variants.map((v) => edited.get(v.id)?.now ?? { ...v }));
        this.product.update((current) =>
          current && {
            ...current,
            productType: fresh.productType,
            stockQuantity: fresh.stockQuantity,
            variants: variants.map((v) => edited.get(v.id)?.loaded ?? v),
          },
        );
        this.loadOptions(productId);
        done();
      },
      error: (err) => {
        this.toast.failure(err, this.t('loadRecordError'));
        done();
      },
    });
  }

  applyProduct(loaded: AdminProductDetail): void {
    const product = { ...loaded, variants: this.forEditing(loaded.variants) };
    this.product.set(product);
    this.title = product.title;
    this.titleAr = product.titleAr ?? '';
    this.slug = product.slugEn ?? '';
    this.categoryId = product.categoryId ?? null;
    this.brandId = product.brandId ?? null;
    this.content = {
      description: product.description ?? '',
      descriptionAr: product.descriptionAr ?? '',
      suggestedUse: product.suggestedUse ?? '',
      suggestedUseAr: product.suggestedUseAr ?? '',
      healthNotes: product.healthNotes ?? '',
      healthNotesAr: product.healthNotesAr ?? '',
      specification: product.specification ?? '',
      specificationAr: product.specificationAr ?? '',
    };
    this.price = product.price;
    this.listPrice = product.listPrice;
    this.storeCost = product.storeCost ?? null;
    this.stockQuantity = product.stockQuantity;
    this.minimumStockAlert = product.minimumStockAlert ?? 5;
    this.isNew = product.isNew;
    this.isTrending = product.isTrending;
    this.allowFreeDelivery = product.allowFreeDelivery;
    this.freeDeliveryMinimumAmount = product.freeDeliveryMinimumAmount ?? 0;
    this.isDeleted = product.isDeleted;
    this.expiryDate = product.expiryDate ? product.expiryDate.slice(0, 10) : '';
    this.variants.set(product.variants.map((v) => ({ ...v })));
    this.options.set(product.options ?? []);
    this.images.set(product.images ?? []);
    this.savedSnapshot = this.formSnapshot();
  }

  loadOptions(productId: number): void {
    this.productsApi.getOptions(productId).subscribe({
      next: (opts) => this.options.set(opts),
    });
  }

  isVariable(): boolean {
    return this.product()?.productType === 'Variable';
  }

  async convertToVariable(): Promise<void> {
    const p = this.product();
    if (!p) return;
    const ok = await this.confirmDialog.ask({
      title: this.t('confirmConvert'),
      message: this.t('confirmConvertMsg'),
      confirmLabel: this.t('convertToVariable'),
      icon: 'call_split',
    });
    if (!ok) return;

    this.converting.set(true);
    this.productsApi.setProductType(p.id, { productType: 'Variable' }).subscribe({
      next: () => {
        this.toast.success(this.t('productTypeConverted'));
        this.refreshVariants(p.id, () => this.converting.set(false));
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.converting.set(false);
      },
    });
  }

  addOption(): void {
    const p = this.product();
    if (!p || !this.newOptionName.trim() || !this.newOptionNameAr.trim()) {
      this.toast.error(this.t('optionRequiredFields'));
      return;
    }

    this.optionBusy.set(true);
    this.productsApi
      .addOption(p.id, {
        name: this.newOptionName.trim(),
        nameAr: this.newOptionNameAr.trim(),
        displayOrder: this.newOptionOrder,
      })
      .subscribe({
        next: () => {
          this.newOptionName = '';
          this.newOptionNameAr = '';
          this.newOptionOrder = 0;
          this.addOptionOpen.set(false);
          this.loadOptions(p.id);
          this.optionBusy.set(false);
        },
        error: (err) => {
          this.toast.failure(err, this.t('actionFailed'));
          this.optionBusy.set(false);
        },
      });
  }

  async removeOption(optionId: number): Promise<void> {
    const p = this.product();
    const option = this.options().find((o) => o.id === optionId);
    const name = option ? this.optionLabel(option) : '';
    const message = `${name} (${option?.values.length ?? 0} ${this.t('values')}). ${this.t('deleteOptionHint')}`;
    if (!p || !(await this.confirmDialog.danger(this.t('confirmDeleteOption'), message, this.t('delete')))) return;

    this.optionBusy.set(true);
    this.productsApi.deleteOption(p.id, optionId).subscribe({
      next: () => {
        // The server also removes the variants that used it.
        this.refreshVariants(p.id, () => this.optionBusy.set(false));
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.optionBusy.set(false);
      },
    });
  }

  addOptionValue(option: AdminProductOption): void {
    const p = this.product();
    const value = (this.newValueText[option.id] ?? '').trim();
    const valueAr = (this.newValueTextAr[option.id] ?? '').trim();
    if (!p || !value || !valueAr) {
      this.toast.error(this.t('optionValueRequiredFields'));
      return;
    }

    this.optionBusy.set(true);
    this.productsApi
      .addOptionValue(p.id, option.id, {
        value,
        valueAr,
        displayOrder: this.newValueOrder[option.id] ?? 0,
      })
      .subscribe({
        next: () => {
          this.newValueText[option.id] = '';
          this.newValueTextAr[option.id] = '';
          this.newValueOrder[option.id] = 0;
          this.loadOptions(p.id);
          this.optionBusy.set(false);
        },
        error: (err) => {
          this.toast.failure(err, this.t('actionFailed'));
          this.optionBusy.set(false);
        },
      });
  }

  async removeOptionValue(valueId: number): Promise<void> {
    const p = this.product();
    const value = this.options().flatMap((o) => o.values.map((v) => ({ option: o, v }))).find((x) => x.v.id === valueId);
    const message = value
      ? `“${this.optionValueLabel(value.v)}” · ${this.optionLabel(value.option)}. ${this.t('deleteOptionValueHint')}`
      : this.t('deleteOptionValueHint');
    if (!p || !(await this.confirmDialog.danger(this.t('confirmDeleteOptionValue'), message, this.t('delete')))) return;

    this.optionBusy.set(true);
    this.productsApi.deleteOptionValue(p.id, valueId).subscribe({
      next: () => {
        // The server also removes the variants that used it.
        this.refreshVariants(p.id, () => this.optionBusy.set(false));
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.optionBusy.set(false);
      },
    });
  }

  generateVariants(): void {
    const p = this.product();
    if (!p) return;

    this.generating.set(true);
    this.productsApi.generateVariants(p.id).subscribe({
      next: (res) => {
        const text = this.t(res.created > 0 ? 'variantsGenerated' : 'variantsUpToDate');
        this.toast.success(text.replace('{created}', String(res.created)).replace('{skipped}', String(res.skipped)));
        this.refreshVariants(p.id, () => this.generating.set(false));
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.generating.set(false);
      },
    });
  }

  saveVariant(variant: AdminProductVariant): void {
    const p = this.product();
    if (!p) return;
    const errors = this.variantErrors(variant);
    this.formErrors.set(errors);
    if (errors.length) return;

    this.variantBusyId.set(variant.id);
    this.productsApi
      .updateVariant(p.id, variant.id, this.variantRequest(variant))
      .subscribe({
        next: (saved) => {
          this.setVariant(this.forEditing([saved])[0]);
          this.toast.success(this.t('variantSaved'));
          this.variantBusyId.set(null);
        },
        error: (err) => {
          this.variantBusyId.set(null);
          if (err?.status === 409) {
            this.showCurrentStock(p.id);
            return;
          }
          this.toast.failure(err, this.t('saveFailed'));
        },
      });
  }

  /** Units were sold or returned since the page was opened: show the real count, keep every other edit. */
  private showCurrentStock(productId: number): void {
    this.productsApi.get(productId).subscribe({
      next: (fresh) => {
        const message = (count: number) => this.t('stockChanged').replace('{count}', String(count));
        const errors: UiFormError[] = [];
        if (this.isVariable()) {
          for (const { id, stockQuantity } of this.forEditing(fresh.variants)) {
            const loaded = this.loadedVariant(id);
            const row = this.variants().find((v) => v.id === id);
            if (!loaded || !row || loaded.stockQuantity === stockQuantity) continue;
            if (row.stockQuantity !== loaded.stockQuantity) {
              errors.push({ fieldId: `v-stock-${id}`, message: `${this.variantShortLabel(row)}: ${message(stockQuantity)}` });
            }
            this.setVariant({ ...row, stockQuantity }, { ...loaded, stockQuantity });
          }
        } else {
          this.product.update((current) => (current ? { ...current, stockQuantity: fresh.stockQuantity } : current));
          this.stockQuantity = fresh.stockQuantity;
          errors.push({ fieldId: 'pd-stock', message: message(fresh.stockQuantity) });
        }
        this.formErrors.set(errors);
        this.toast.error(errors[0]?.message ?? this.t('saveFailed'));
      },
      error: (err) => this.toast.failure(err, this.t('saveFailed')),
    });
  }

  private loadedVariant(id: number): AdminProductVariant | undefined {
    return this.product()?.variants.find((v) => v.id === id);
  }

  /** Puts a row back in the table, and what was loaded for it when that is different. */
  private setVariant(row: AdminProductVariant, loaded: AdminProductVariant = row): void {
    const put = (list: AdminProductVariant[], variant: AdminProductVariant) =>
      list.map((v) => (v.id === variant.id ? { ...v, ...variant } : v));
    this.variants.update((list) => put(list, row));
    this.product.update((current) => current && { ...current, variants: put(current.variants, loaded) });
  }

  onVariantImageSelected(event: Event, variant: AdminProductVariant): void {
    const p = this.product();
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!p || !file) return;
    this.variantImageUploadingId.set(variant.id);
    this.productsApi.uploadVariantImage(p.id, variant.id, file).subscribe({
      next: (result) => {
        variant.imageUrl = result.imageUrl;
        this.variants.update((list) =>
          list.map((v) => (v.id === variant.id ? { ...v, imageUrl: result.imageUrl } : v))
        );
        this.toast.success(this.t('variantImageUploaded'));
        this.variantImageUploadingId.set(null);
        input.value = '';
      },
      error: (err) => {
        this.toast.failure(err, this.t('uploadFailed'));
        this.variantImageUploadingId.set(null);
        input.value = '';
      },
    });
  }

  optionLabel(option: AdminProductOption): string {
    return this.locale.pick(option.name, option.nameAr);
  }

  optionValueLabel(value: { value: string; valueAr: string }): string {
    return this.locale.pick(value.value, value.valueAr);
  }

  /**
   * Variant name in the current language, without option names.
   * "flavor: CHOCOLATE DONUT / size: 1kg" -> "Chocolate Donut · 1kg" (EN) or the Arabic value names (AR).
   * Variants only store the English text, so each part is matched to an option value by name.
   */
  variantShortLabel(variant: AdminProductVariant): string {
    const full = this.variantLabel(variant);
    const norm = (x: string) => x.trim().toLowerCase();
    const parts = full
      .split(/\s*[\/,|]\s*/)
      .filter(Boolean)
      .map((part) => {
        const [maybeOption, ...rest] = part.split(':');
        const valueText = rest.length ? rest.join(':') : maybeOption;
        const optionText = rest.length ? maybeOption : '';
        const options = this.options().filter((o) => !optionText || norm(o.name) === norm(optionText) || norm(o.nameAr) === norm(optionText));
        for (const option of options.length ? options : this.options()) {
          const match = option.values.find((v) => norm(v.value) === norm(valueText) || norm(v.valueAr) === norm(valueText));
          if (match) return this.locale.isArabic() ? match.valueAr || match.value : this.titleCase(match.value);
        }
        return this.locale.isArabic() ? valueText.trim() : this.titleCase(valueText);
      });
    return parts.length ? parts.join(' · ') : full;
  }

  private titleCase(text: string): string {
    return text.trim().toLowerCase().replace(/(^|[\s&-])(\p{L})/gu, (_m, sep: string, ch: string) => sep + ch.toUpperCase());
  }

  variantLabel(variant: AdminProductVariant): string {
    if (variant.variantName) return variant.variantName;
    return variant.sku ? `SKU ${variant.sku}` : `Variant #${variant.id}`;
  }

  save(): void {
    const p = this.product();
    if (!p) return;
    const errors = this.validate();
    this.formErrors.set(errors);
    if (errors.length) return;
    this.saving.set(true);

    this.productsApi
      .update(p.id, {
        title: this.title,
        titleAr: this.titleAr.trim(),
        // Blank = regenerate from the title on the server.
        slug: this.slug.trim(),
        categoryId: this.categoryId ?? undefined,
        brandId: this.brandId,
        description: this.content.description.trim(),
        descriptionAr: this.content.descriptionAr.trim(),
        // Empty strings (not null) so the API clears these instead of leaving them unchanged.
        suggestedUse: this.content.suggestedUse?.trim() ?? '',
        suggestedUseAr: this.content.suggestedUseAr?.trim() ?? '',
        healthNotes: this.content.healthNotes?.trim() ?? '',
        healthNotesAr: this.content.healthNotesAr?.trim() ?? '',
        specification: this.content.specification?.trim() ?? '',
        specificationAr: this.content.specificationAr?.trim() ?? '',
        price: this.price,
        listPrice: this.listPrice,
        storeCost: this.storeCost,
        ...(this.isVariable() ? { variants: this.changedVariants().map((v) => this.variantRequest(v)) } : stockEdit(p.stockQuantity, this.stockQuantity)),
        minimumStockAlert: this.minimumStockAlert,
        isNew: this.isNew,
        isTrending: this.isTrending,
        allowFreeDelivery: this.allowFreeDelivery,
        freeDeliveryMinimumAmount: this.freeDeliveryMinimumAmount,
        isDeleted: this.isDeleted,
        expiryDate: this.expiryDate || null,
      })
      .subscribe({
        next: (updated) => {
          this.applyProduct(updated);
          this.toast.success(this.t('productSaved'));
          this.saving.set(false);
        },
        error: (err) => {
          this.saving.set(false);
          if (err?.status === 409) {
            this.showCurrentStock(p.id);
            return;
          }
          this.toast.failure(err, this.t('saveFailed'));
        },
      });
  }

  onImageSelected(event: Event): void {
    const p = this.product();
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!p || !file) return;

    this.uploading.set(true);
    this.productsApi.uploadImage(p.id, file).subscribe({
      next: (image) => {
        this.images.update((list) => [...list, image]);
        this.product.update((current) =>
          current ? { ...current, imageUrl: current.imageUrl || image.imageUrl, images: [...this.images()] } : current
        );
        this.uploading.set(false);
        input.value = '';
      },
      error: (err) => {
        this.toast.failure(err, this.t('uploadFailed'));
        this.uploading.set(false);
        input.value = '';
      },
    });
  }
  onInfoImageSelected(event: Event): void {
    const p = this.product();
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!p || !file) return;
    this.infoImageUploading.set(true);
    this.productsApi.uploadInfoImage(p.id, file).subscribe({
      next: (image) => {
        this.images.update((list) => [...list, image]);
        this.infoImageUploading.set(false);
        input.value = '';
      },
      error: (err) => {
        this.toast.failure(err, this.t('uploadFailed'));
        this.infoImageUploading.set(false);
        input.value = '';
      },
    });
  }
  updateImageInfo(image: AdminProductImage): void {
    const p = this.product();
    if (!p) return;
    this.productsApi.updateImageInfo(p.id, image.id, image.imageInfo).subscribe({
      next: () => {
        this.toast.success(this.t('saved'));
      },
      error: (err) => {
        this.toast.failure(err, this.t('saveFailed'));
      },
    });
  }

  async removeImage(imageId: number): Promise<void> {
    const p = this.product();
    if (!p || !(await this.confirmDialog.danger(this.t('confirmRemoveImage'), undefined, this.t('remove')))) return;

    this.productsApi.deleteImage(p.id, imageId).subscribe({
      next: () => {
        this.images.update((list) => list.filter((i) => i.id !== imageId));
        this.productsApi.get(p.id).subscribe({
          next: (updated) =>
            this.product.update((current) => current && { ...current, imageUrl: updated.imageUrl, images: updated.images }),
        });
      },
      error: (err) => this.toast.failure(err, this.t('actionFailed')),
    });
  }
}

