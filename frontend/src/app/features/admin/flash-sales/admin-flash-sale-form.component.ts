import { ChangeDetectionStrategy, Component, inject, OnInit, signal, viewChild } from '@angular/core';

import { FormsModule } from '@angular/forms';

import { ActivatedRoute, Router } from '@angular/router';
import {
  UiBadgeComponent,
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
} from '../../../shared/ui';

import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UnsavedChangesForm } from '../../../core/guards/unsaved-changes-form';

import {

  AdminFlashSaleItem,

  UpsertAdminFlashSaleRequest,

} from '../../../core/models/admin-flash-sale.models';

import { AdminFlashSaleService } from '../../../core/services/admin-flash-sale.service';
import { AdminMediaService } from '../../../core/services/admin-service.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { endsBeforeStart, localDateInput, toDateInput } from '../../../core/utils/date-input';
import { CAMPAIGN_LABEL, CAMPAIGN_VARIANT, CampaignState } from '../../../core/utils/campaign-status';
import { isNotFound } from '../../../core/utils/load-failure';
import { OfferAnnouncementComponent } from '../offer-announcement.component';
import { OfferScheduleComponent } from '../offer-schedule.component';
import { PictureCardComponent } from '../picture-card.component';
import { AdminFlashSaleProductsComponent } from './admin-flash-sale-products.component';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    UiBadgeComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    OfferAnnouncementComponent,
    AdminFlashSaleProductsComponent,
    OfferScheduleComponent,
    PictureCardComponent,
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
  ],
  templateUrl: './admin-flash-sale-form.component.html',
  styleUrl: './admin-flash-sale-form.component.css',
})
export class AdminFlashSaleFormComponent extends UnsavedChangesForm implements OnInit {

  private readonly flashApi = inject(AdminFlashSaleService);
  private readonly mediaApi = inject(AdminMediaService);

  private readonly route = inject(ActivatedRoute);

  private readonly router = inject(Router);

  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);



  readonly loading = signal(true);

  readonly submitting = signal(false);

  readonly error = signal<string | null>(null);

  readonly saveError = signal<string | null>(null);

  readonly isEdit = signal(false);

  readonly items = signal<AdminFlashSaleItem[]>([]);

  private readonly products = viewChild(AdminFlashSaleProductsComponent);

  readonly stateVariant = CAMPAIGN_VARIANT;
  readonly stateLabel = CAMPAIGN_LABEL;

  /** Where the saved offer stands, by the server's clock. */
  readonly state = signal<CampaignState | null>(null);

  readonly uploadingImage = signal(false);



  flashSaleId: number | null = null;

  name = '';

  nameAr = '';

  description = '';

  descriptionAr = '';

  imageUrl = '';

  startDate = '';

  endDate = '';

  isActive = true;



  override hasUnsavedChanges(): boolean {
    return super.hasUnsavedChanges() || !!this.products()?.hasEdits();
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

    const idParam = this.route.snapshot.paramMap.get('id');

    if (idParam && idParam !== 'new') {

      const id = Number(idParam);

      if (!id) {

        this.error.set(this.t('invalidFlashSale'));

        this.loading.set(false);

        return;

      }

      this.isEdit.set(true);

      this.flashSaleId = id;

      this.flashApi.get(id).subscribe({

        next: (sale) => {

          this.applySale(sale);

          this.items.set(sale.items);
          this.state.set(sale.state);

          this.loading.set(false);

          // Straight from creating it: the products are the next step.
          if (this.route.snapshot.fragment === 'products') setTimeout(() => this.products()?.picker().focus());

        },

        error: (err) => {

          this.error.set(this.t(isNotFound(err) ? 'flashSaleNotFound' : 'loadRecordError'));

          this.loading.set(false);

        },

      });

    } else {

      this.startDate = localDateInput();

      this.endDate = localDateInput(0, 1);

      this.loading.set(false);

    }

  }



  private applySale(sale: {

    name: string;

    nameAr?: string;

    description?: string;

    descriptionAr?: string;

    imageUrl: string;

    startDate: string;

    endDate: string;

    isActive: boolean;

  }): void {

    this.name = sale.name;

    this.nameAr = sale.nameAr ?? '';

    this.description = sale.description ?? '';

    this.descriptionAr = sale.descriptionAr ?? '';

    this.imageUrl = sale.imageUrl;

    this.startDate = toDateInput(sale.startDate);

    this.endDate = toDateInput(sale.endDate);

    this.isActive = sale.isActive;

  }



  submit(): void {

    if (!this.name.trim() || !this.nameAr.trim() || !this.startDate || !this.endDate) {

      this.saveError.set(this.t('flashSaleRequiredFields'));

      return;

    }

    if (endsBeforeStart(this.startDate, this.endDate)) {

      this.saveError.set(this.t('offerEndBeforeStart'));

      return;

    }



    const request: UpsertAdminFlashSaleRequest = {

      name: this.name.trim(),

      nameAr: this.nameAr.trim(),

      description: this.description.trim() || undefined,

      descriptionAr: this.descriptionAr.trim() || undefined,

      imageUrl: this.imageUrl.trim(),

      startDate: new Date(this.startDate).toISOString(),

      endDate: new Date(this.endDate).toISOString(),

      isActive: this.isActive,

    };



    this.submitting.set(true);

    this.saveError.set(null);



    const op =

      this.isEdit() && this.flashSaleId != null

        ? this.flashApi.update(this.flashSaleId, request)

        : this.flashApi.create(request);



    op.subscribe({

      next: (sale) => {

        this.markSaved();
        this.state.set(sale.state);

        const saved = (all: boolean) => {
          this.submitting.set(false);
          if (all) this.toast.success(this.t('saved'));
        };

        const products = this.products();
        if (products) {
          products.saveEdits().subscribe(saved);
          return;
        }

        saved(true);
        void this.router.navigate(['/admin/flash-sales', sale.id], { fragment: 'products' });

      },

      error: (err) => {

        this.saveError.set(apiErrorMessage(err, this.t('saveFailed')));

        this.submitting.set(false);

      },

    });

  }



  uploadImage(file: File): void {
    if (!this.flashSaleId) return;

    this.uploadingImage.set(true);
    this.mediaApi.uploadFlashSaleImage(this.flashSaleId, file).subscribe({
      next: (res) => {
        this.imageUrl = res.imageUrl;
        this.uploadingImage.set(false);
      },
      error: (err) => {
        this.saveError.set(apiErrorMessage(err, this.t('uploadFailed')));
        this.uploadingImage.set(false);
      },
    });
  }

  cancel(): void {
    void this.router.navigate(['/admin/flash-sales']);
  }
}
