import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable, of } from 'rxjs';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  UiAlertComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
} from '../../../shared/ui';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UnsavedChangesForm } from '../../../core/guards/unsaved-changes-form';
import {
  AdminPromoCodeUsage,
  PromoCodeExclusions,
  PromoExcludedComboOffer,
  PromoExcludedProduct,
  PromoExcludedService,
  UpsertAdminPromoCodeRequest,
} from '../../../core/models/admin-promo.models';
import { AdminProductListItem } from '../../../core/models/admin-product.models';
import { ComboOfferSummary } from '../../../core/models/combo-offer.models';
import { ServiceSubscriptionSummary } from '../../../core/models/service.models';
import { AdminProductService } from '../../../core/services/admin-product.service';
import { AdminPromoService } from '../../../core/services/admin-promo.service';
import { ComboOfferService } from '../../../core/services/combo-offer.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { ServiceSubscriptionService } from '../../../core/services/service-subscription.service';
import { hasSearchWords } from '../../../core/utils/search-text';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { isNotFound } from '../../../core/utils/load-failure';
import { endsBeforeStart, localDateInput, toDateInput } from '../../../core/utils/date-input';
import { LatestRequest } from '../../../core/utils/list-query';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { DiscountFieldsComponent, DiscountType } from '../discount-fields.component';
import { OfferScheduleComponent } from '../offer-schedule.component';

type ExclusionKind = 'products' | 'combos' | 'services';

interface ExclusionRow {
  id: number;
  label: string;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    DiscountFieldsComponent,
    OfferScheduleComponent,
    UiAlertComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    RouterLink,
    IwnDatePipe,
    IwnCurrencyPipe,
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
  ],
  templateUrl: './admin-promo-form.component.html',
  styleUrl: './admin-promo-form.component.css',
})
export class AdminPromoFormComponent extends UnsavedChangesForm implements OnInit {
  private readonly promoApi = inject(AdminPromoService);
  private readonly productsApi = inject(AdminProductService);
  private readonly combosApi = inject(ComboOfferService);
  private readonly servicesApi = inject(ServiceSubscriptionService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);

  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  readonly saveError = signal<string | null>(null);
  readonly exclusionMessage = signal<string | null>(null);
  readonly exclusionError = signal(false);
  readonly isEdit = signal(false);

  readonly exclusions = signal<PromoCodeExclusions | null>(null);
  readonly usages = signal<AdminPromoCodeUsage[]>([]);
  readonly productResults = signal<AdminProductListItem[]>([]);
  readonly comboResults = signal<ComboOfferSummary[]>([]);
  readonly serviceResults = signal<ServiceSubscriptionSummary[]>([]);
  readonly allCombos = signal<ComboOfferSummary[]>([]);
  readonly allServices = signal<ServiceSubscriptionSummary[]>([]);

  readonly exclusionTab = signal<ExclusionKind>('products');
  readonly exclusionKinds: { key: ExclusionKind; label: AdminUiKey }[] = [
    { key: 'products', label: 'productsTitle' },
    { key: 'combos', label: 'comboOffersTitle' },
    { key: 'services', label: 'servicesTitle' },
  ];
  private readonly productSearches = new LatestRequest();

  promoId: number | null = null;
  productSearch = '';
  comboSearch = '';
  serviceSearch = '';

  code = '';
  description = '';
  discountType: DiscountType = 'Percentage';
  discountValue = 0;
  minimumOrderAmount: number | null = null;
  maximumDiscountAmount: number | null = null;
  startDate = '';
  endDate = '';
  usageLimit: number | null = null;
  usageLimitPerUser: number | null = null;
  isActive = true;
  excludeDiscountedItems = false;
  excludeAllServices = true;

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    this.combosApi.listActive().subscribe({ next: (items) => this.allCombos.set(items) });
    this.servicesApi.listServices().subscribe({ next: (items) => this.allServices.set(items) });

    const idParam = this.route.snapshot.paramMap.get('id');
    if (idParam && idParam !== 'new') {
      const id = Number(idParam);
      if (!id) {
        this.error.set(this.t('invalidPromoCode'));
        this.loading.set(false);
        return;
      }
      this.isEdit.set(true);
      this.promoId = id;
      this.promoApi.get(id).subscribe({
        next: (promo) => {
          this.applyPromo(promo);
          this.loadExclusions();
          this.loadUsages();
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(this.t(isNotFound(err) ? 'promoCodeNotFound' : 'loadRecordError'));
          this.loading.set(false);
        },
      });
    } else {
      this.startDate = localDateInput();
      this.endDate = localDateInput(1);
      this.loading.set(false);
    }
  }

  private applyPromo(promo: {
    code: string;
    description: string;
    discountType: unknown;
    discountValue: number;
    minimumOrderAmount?: number;
    maximumDiscountAmount?: number;
    startDate: string;
    endDate: string;
    usageLimit?: number;
    usageLimitPerUser?: number;
    isActive: boolean;
    excludeDiscountedItems: boolean;
    excludeAllServices: boolean;
  }): void {
    this.code = promo.code;
    this.description = promo.description;
    const dt = String(promo.discountType);
    this.discountType = dt === 'FixedAmount' || dt === '2' ? 'FixedAmount' : 'Percentage';
    this.discountValue = promo.discountValue;
    this.minimumOrderAmount = promo.minimumOrderAmount ?? null;
    this.maximumDiscountAmount = promo.maximumDiscountAmount ?? null;
    this.startDate = toDateInput(promo.startDate);
    this.endDate = toDateInput(promo.endDate);
    this.usageLimit = promo.usageLimit ?? null;
    this.usageLimitPerUser = promo.usageLimitPerUser ?? null;
    this.isActive = promo.isActive;
    this.excludeDiscountedItems = promo.excludeDiscountedItems;
    this.excludeAllServices = promo.excludeAllServices;
  }

  loadUsages(): void {
    if (!this.promoId) return;
    this.promoApi.getUsages(this.promoId).subscribe({ next: (u) => this.usages.set(u) });
  }

  loadExclusions(): void {
    if (!this.promoId) return;
    this.promoApi.getExclusions(this.promoId).subscribe({
      next: (ex) => this.exclusions.set(ex),
      error: () => this.exclusions.set({ products: [], comboOffers: [], services: [] }),
    });
  }

  searchProducts(): void {
    const term = this.productSearch.trim();
    if (!term) {
      // Also drops an answer that is still on its way.
      this.productSearches.run(of([]), { next: (none) => this.productResults.set(none) });
      return;
    }
    this.productSearches.run(this.productsApi.list({ search: term, pageSize: 20 }), {
      next: (res) => this.productResults.set(res.items),
      error: (err: unknown) => this.toast.failure(err, this.t('loadProductsError')),
    });
  }

  filterCombos(): void {
    const term = this.comboSearch.trim();
    this.comboResults.set(
      this.allCombos().filter((c) => {
        if (!term) return true;
        return hasSearchWords(`${c.name} ${c.nameAr ?? ''}`, term);
      })
    );
  }

  filterServices(): void {
    const term = this.serviceSearch.trim();
    this.serviceResults.set(
      this.allServices().filter((s) => {
        if (!term) return true;
        return hasSearchWords(`${s.title} ${s.titleAr ?? ''}`, term);
      })
    );
  }

  // ---- One list for each kind of exclusion, shown one at a time

  openExclusions(kind: ExclusionKind): void {
    this.exclusionTab.set(kind);
    this.exclusionMessage.set(null);
    this.searchExclusions(kind, '');
  }

  exclusionTitle(kind: ExclusionKind): AdminUiKey {
    return ({ products: 'promoExcludedProducts', combos: 'promoExcludedCombos', services: 'promoExcludedServices' } as const)[kind];
  }

  exclusionSearch(kind: ExclusionKind): string {
    return { products: this.productSearch, combos: this.comboSearch, services: this.serviceSearch }[kind];
  }

  searchExclusions(kind: ExclusionKind, term: string): void {
    if (kind === 'products') {
      this.productSearch = term;
      this.searchProducts();
    } else if (kind === 'combos') {
      this.comboSearch = term;
      this.filterCombos();
    } else {
      this.serviceSearch = term;
      this.filterServices();
    }
  }

  /** What can still be excluded. Checked against the exclusions here, so a row leaves as soon as it is one. */
  choices(kind: ExclusionKind): ExclusionRow[] {
    const ex = this.exclusions();
    if (kind === 'products') {
      const taken = new Set(ex?.products.map((p) => p.productId));
      return this.productResults().filter((p) => !taken.has(p.id)).map((p) => ({ id: p.id, label: this.productLabel(p) }));
    }
    if (kind === 'combos') {
      const taken = new Set(ex?.comboOffers.map((c) => c.comboOfferId));
      return this.comboResults().filter((c) => !taken.has(c.id)).map((c) => ({ id: c.id, label: this.comboLabel(c) }));
    }
    const taken = new Set(ex?.services.map((s) => s.serviceSubscriptionId));
    return this.serviceResults().filter((s) => !taken.has(s.id)).map((s) => ({ id: s.id, label: this.serviceLabel(s) }));
  }

  excluded(kind: ExclusionKind): ExclusionRow[] {
    const ex = this.exclusions();
    if (!ex) return [];
    if (kind === 'products') return ex.products.map((p) => ({ id: p.id, label: this.productLabel(p) }));
    if (kind === 'combos') return ex.comboOffers.map((c) => ({ id: c.id, label: this.comboLabel(c) }));
    return ex.services.map((s) => ({ id: s.id, label: this.serviceLabel(s) }));
  }

  exclude(kind: ExclusionKind, id: number): void {
    if (!this.promoId) return;
    const add = {
      products: () => this.promoApi.addExcludedProduct(this.promoId!, id),
      combos: () => this.promoApi.addExcludedCombo(this.promoId!, id),
      services: () => this.promoApi.addExcludedService(this.promoId!, id),
    }[kind];
    this.changeExclusions(add(), 'promoExclusionAdded');
  }

  include(kind: ExclusionKind, exclusionId: number): void {
    const remove = {
      products: () => this.promoApi.removeExcludedProduct(exclusionId),
      combos: () => this.promoApi.removeExcludedCombo(exclusionId),
      services: () => this.promoApi.removeExcludedService(exclusionId),
    }[kind];
    this.changeExclusions(remove(), null);
  }

  private changeExclusions(request: Observable<unknown>, done: AdminUiKey | null): void {
    request.subscribe({
      next: () => {
        this.exclusionMessage.set(done && this.t(done));
        this.exclusionError.set(false);
        this.loadExclusions();
      },
      error: (err: unknown) => {
        this.exclusionMessage.set(apiErrorMessage(err, this.t('actionFailed')));
        this.exclusionError.set(true);
      },
    });
  }

  productLabel(p: AdminProductListItem | PromoExcludedProduct): string {
    const titleAr = 'titleAr' in p ? p.titleAr : undefined;
    return this.locale.pick(p.title, titleAr ?? p.title);
  }

  comboLabel(c: ComboOfferSummary | PromoExcludedComboOffer): string {
    return this.locale.pick(c.name, c.nameAr ?? c.name);
  }

  serviceLabel(s: ServiceSubscriptionSummary | PromoExcludedService): string {
    return this.locale.pick(s.title, s.titleAr ?? s.title);
  }

  submit(): void {
    if (!this.code.trim() || !this.description.trim() || !this.startDate || !this.endDate) {
      this.saveError.set(this.t('promoRequiredFields'));
      return;
    }
    if (endsBeforeStart(this.startDate, this.endDate)) {
      this.saveError.set(this.t('offerEndBeforeStart'));
      return;
    }

    const request: UpsertAdminPromoCodeRequest = {
      code: this.code.trim().toUpperCase(),
      description: this.description.trim(),
      discountType: this.discountType,
      discountValue: this.discountValue,
      minimumOrderAmount: this.minimumOrderAmount ?? undefined,
      maximumDiscountAmount: this.maximumDiscountAmount ?? undefined,
      startDate: new Date(this.startDate).toISOString(),
      endDate: new Date(this.endDate).toISOString(),
      usageLimit: this.usageLimit ?? undefined,
      usageLimitPerUser: this.usageLimitPerUser ?? undefined,
      isActive: this.isActive,
      excludeDiscountedItems: this.excludeDiscountedItems,
      excludeAllServices: this.excludeAllServices,
    };

    this.submitting.set(true);
    this.saveError.set(null);

    const op =
      this.isEdit() && this.promoId != null
        ? this.promoApi.update(this.promoId, request)
        : this.promoApi.create(request);

    op.subscribe({
      next: (promo) => {
        this.submitting.set(false);
        this.markSaved();
        this.toast.success(this.t('saved'));
        if (!this.isEdit()) {
          void this.router.navigate(['/admin/promo-codes', promo.id]);
        }
      },
      error: (err) => {
        this.saveError.set(apiErrorMessage(err, this.t('saveFailed')));
        this.submitting.set(false);
      },
    });
  }

  cancel(): void {
    void this.router.navigate(['/admin/promo-codes']);
  }
}
