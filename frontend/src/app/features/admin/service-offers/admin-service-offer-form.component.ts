import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UnsavedChangesForm } from '../../../core/guards/unsaved-changes-form';
import { AdminPromoCodeListItem } from '../../../core/models/admin-promo.models';
import { AdminServiceListItem } from '../../../core/models/admin-service.models';
import { UpsertAdminServiceOfferRequest } from '../../../core/models/admin-service-offer.models';
import { AdminPromoService } from '../../../core/services/admin-promo.service';
import { AdminServiceService } from '../../../core/services/admin-service.service';
import { AdminServiceOfferService } from '../../../core/services/admin-service-offer.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { endsBeforeStart, localDateInput, toDateInput } from '../../../core/utils/date-input';
import { isNotFound } from '../../../core/utils/load-failure';
import { DiscountFieldsComponent, DiscountType } from '../discount-fields.component';
import { OfferScheduleComponent } from '../offer-schedule.component';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    DiscountFieldsComponent,
    OfferScheduleComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
  ],
  templateUrl: './admin-service-offer-form.component.html',
  styleUrl: './admin-service-offer-form.component.css',
})
export class AdminServiceOfferFormComponent extends UnsavedChangesForm implements OnInit {
  private readonly offersApi = inject(AdminServiceOfferService);
  private readonly servicesApi = inject(AdminServiceService);
  private readonly promoApi = inject(AdminPromoService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);

  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  readonly saveError = signal<string | null>(null);
  readonly isEdit = signal(false);
  readonly services = signal<AdminServiceListItem[]>([]);
  readonly promos = signal<AdminPromoCodeListItem[]>([]);

  offerId: number | null = null;
  serviceSubscriptionId: number | null = null;
  promoCodeId: number | null = null;
  discountType: DiscountType = 'Percentage';
  discountValue = 0;
  startDate = '';
  endDate = '';
  isActive = true;

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  serviceLabel(s: AdminServiceListItem): string {
    return this.locale.pick(s.title, s.titleAr ?? s.title);
  }

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    this.servicesApi.list(true).subscribe({
      next: (items) => this.services.set(items),
      error: () => this.services.set([]),
    });

    this.promoApi.list().subscribe({
      next: (items) => this.promos.set(items.filter((p) => p.isActive)),
      error: () => this.promos.set([]),
    });

    const idParam = this.route.snapshot.paramMap.get('id');
    if (idParam && idParam !== 'new') {
      const id = Number(idParam);
      if (!id) {
        this.error.set(this.t('invalidServiceOffer'));
        this.loading.set(false);
        return;
      }
      this.isEdit.set(true);
      this.offerId = id;
      this.offersApi.get(id).subscribe({
        next: (offer) => {
          this.applyOffer(offer);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(this.t(isNotFound(err) ? 'serviceOfferNotFound' : 'loadRecordError'));
          this.loading.set(false);
        },
      });
    } else {
      const serviceIdParam = this.route.snapshot.queryParamMap.get('serviceSubscriptionId');
      if (serviceIdParam) {
        const sid = Number(serviceIdParam);
        if (sid) this.serviceSubscriptionId = sid;
      }
      this.startDate = localDateInput();
      this.endDate = localDateInput(1);
      this.loading.set(false);
    }
  }

  private applyOffer(offer: {
    serviceSubscriptionId: number;
    promoCodeId?: number | null;
    discountType: unknown;
    discountValue: number;
    startDate: string;
    endDate: string;
    isActive: boolean;
  }): void {
    this.serviceSubscriptionId = offer.serviceSubscriptionId;
    this.promoCodeId = offer.promoCodeId ?? null;
    const dt = String(offer.discountType);
    this.discountType = dt === 'FixedAmount' || dt === '2' ? 'FixedAmount' : 'Percentage';
    this.discountValue = offer.discountValue;
    this.startDate = toDateInput(offer.startDate);
    this.endDate = toDateInput(offer.endDate);
    this.isActive = offer.isActive;
  }

  submit(): void {
    if (!this.serviceSubscriptionId || !this.startDate || !this.endDate) {
      this.saveError.set(this.t('serviceOfferRequiredFields'));
      return;
    }
    if (endsBeforeStart(this.startDate, this.endDate)) {
      this.saveError.set(this.t('offerEndBeforeStart'));
      return;
    }

    const request: UpsertAdminServiceOfferRequest = {
      serviceSubscriptionId: this.serviceSubscriptionId,
      promoCodeId: this.promoCodeId ?? undefined,
      discountType: this.discountType,
      discountValue: this.discountValue,
      startDate: new Date(this.startDate).toISOString(),
      endDate: new Date(this.endDate).toISOString(),
      isActive: this.isActive,
    };

    this.submitting.set(true);
    this.saveError.set(null);

    const op =
      this.isEdit() && this.offerId != null
        ? this.offersApi.update(this.offerId, request)
        : this.offersApi.create(request);

    op.subscribe({
      next: (offer) => {
        this.submitting.set(false);
        this.markSaved();
        this.toast.success(this.t('saved'));
        if (!this.isEdit()) {
          void this.router.navigate(['/admin/service-offers', offer.id]);
        }
      },
      error: (err) => {
        this.saveError.set(apiErrorMessage(err, this.t('saveFailed')));
        this.submitting.set(false);
      },
    });
  }

  cancel(): void {
    void this.router.navigate(['/admin/service-offers']);
  }
}
