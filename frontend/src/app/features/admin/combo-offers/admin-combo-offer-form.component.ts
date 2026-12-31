import { ChangeDetectionStrategy, Component, inject, OnInit, signal, viewChild } from '@angular/core';

import { FormsModule } from '@angular/forms';

import { ActivatedRoute, Router } from '@angular/router';

import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UnsavedChangesForm } from '../../../core/guards/unsaved-changes-form';

import {

  AdminComboOfferImage,
  AdminComboOfferItem,

  UpsertAdminComboOfferRequest,

} from '../../../core/models/admin-combo-offer.models';

import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { AdminComboOfferService } from '../../../core/services/admin-combo-offer.service';
import { AdminMediaService } from '../../../core/services/admin-service.service';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiBadgeComponent,
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  UiAlertComponent,
  UiErrorSummaryComponent,
  UiFormBarComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { CAMPAIGN_LABEL, CAMPAIGN_VARIANT, CampaignState } from '../../../core/utils/campaign-status';
import { endsBeforeStart, localDateInput, toDateInput } from '../../../core/utils/date-input';
import { isNotFound } from '../../../core/utils/load-failure';
import { OfferAnnouncementComponent } from '../offer-announcement.component';
import { OfferScheduleComponent } from '../offer-schedule.component';
import { PictureCardComponent } from '../picture-card.component';
import { UploadButtonComponent } from '../upload-button.component';
import { AdminComboOfferProductsComponent } from './admin-combo-offer-products.component';



@Component({

  changeDetection: ChangeDetectionStrategy.OnPush,

  standalone: true,

  imports: [
    UiAlertComponent,
    UiErrorSummaryComponent,
    UiFormBarComponent,
    OfferAnnouncementComponent,
    OfferScheduleComponent,
    PictureCardComponent,
    UploadButtonComponent,
    AdminComboOfferProductsComponent,
    UiBadgeComponent,
    FormsModule,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiCardComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
  ],

  templateUrl: './admin-combo-offer-form.component.html',

  styleUrl: './admin-combo-offer-form.component.css',

})

export class AdminComboOfferFormComponent extends UnsavedChangesForm implements OnInit {

  private readonly comboApi = inject(AdminComboOfferService);
  private readonly mediaApi = inject(AdminMediaService);
  readonly catalogue = inject(CatalogueService);

  private readonly route = inject(ActivatedRoute);

  private readonly router = inject(Router);

  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);



  readonly loading = signal(true);

  readonly submitting = signal(false);

  readonly error = signal<string | null>(null);

  readonly saveError = signal<string | null>(null);

  readonly isEdit = signal(false);

  readonly items = signal<AdminComboOfferItem[]>([]);

  private readonly products = viewChild(AdminComboOfferProductsComponent);
  readonly stateVariant = CAMPAIGN_VARIANT;
  readonly stateLabel = CAMPAIGN_LABEL;
  /** Savings offered beside the price, in percent. */
  readonly savings = [10, 15, 20, 25, 30];

  /** Where the saved offer stands, by the server's clock. */
  readonly state = signal<CampaignState | null>(null);

  readonly images = signal<AdminComboOfferImage[]>([]);
  readonly uploadingGallery = signal(false);
  galleryCaption = '';
  readonly uploadingImage = signal(false);



  comboOfferId: number | null = null;

  name = '';

  nameAr = '';

  description = '';

  descriptionAr = '';

  imageUrl = '';

  comboPrice = 0;

  minimumQuantity = 1;
  maximumQuantity: number | null = null;
  displayOrder = 0;
  allowFreeDelivery = false;
  freeDeliveryMinimumAmount: number | null = 0;
  freeDeliveryError: string | null = null;

  startDate = '';

  endDate = '';

  isActive = true;



  override hasUnsavedChanges(): boolean {
    return super.hasUnsavedChanges() || !!this.products()?.hasEdits();
  }

  /** What the products cost today without the combo. */
  boughtSeparately(): number {
    return this.products()?.boughtSeparately() ?? 0;
  }

  priceAt(percentOff: number): number {
    return Math.round(this.boughtSeparately() * (100 - percentOff)) / 100;
  }

  setSaving(percentOff: number): void {
    this.comboPrice = this.priceAt(percentOff);
    this.ngForm()?.form.markAsDirty();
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

        this.error.set(this.t('invalidComboOffer'));

        this.loading.set(false);

        return;

      }

      this.isEdit.set(true);

      this.comboOfferId = id;

      this.comboApi.get(id).subscribe({

        next: (combo) => {

          this.applyCombo(combo);

          this.items.set(combo.items);
          this.state.set(combo.state);
          this.images.set(combo.images ?? []);

          this.loading.set(false);

          // Straight from creating it: the products are the next step.
          if (this.route.snapshot.fragment === 'products') setTimeout(() => this.products()?.picker().focus());

        },

        error: (err) => {

          this.error.set(this.t(isNotFound(err) ? 'comboOfferNotFound' : 'loadRecordError'));

          this.loading.set(false);

        },

      });

    } else {

      this.startDate = localDateInput();

      this.endDate = localDateInput(1);

      this.loading.set(false);

    }

  }



  private applyCombo(combo: {

    name: string;

    nameAr?: string;

    description?: string;

    descriptionAr?: string;

    imageUrl: string;

    comboPrice: number;

    minimumQuantity: number;
    maximumQuantity?: number;
    displayOrder: number;
    allowFreeDelivery?: boolean;
    freeDeliveryMinimumAmount?: number;

    startDate: string;

    endDate: string;

    isActive: boolean;

  }): void {

    this.name = combo.name;

    this.nameAr = combo.nameAr ?? '';

    this.description = combo.description ?? '';

    this.descriptionAr = combo.descriptionAr ?? '';

    this.imageUrl = combo.imageUrl;

    this.comboPrice = combo.comboPrice;

    this.minimumQuantity = combo.minimumQuantity || 1;
    this.maximumQuantity = combo.maximumQuantity || null;
    this.displayOrder = combo.displayOrder ?? 0;
    this.allowFreeDelivery = combo.allowFreeDelivery ?? false;
    this.freeDeliveryMinimumAmount = combo.freeDeliveryMinimumAmount ?? 0;

    this.startDate = toDateInput(combo.startDate);

    this.endDate = toDateInput(combo.endDate);

    this.isActive = combo.isActive;

  }



  addGalleryImage(file: File): void {
    if (!this.comboOfferId) return;
    this.uploadingGallery.set(true);
    this.comboApi.addImage(this.comboOfferId, file, this.galleryCaption).subscribe({
      next: (img) => {
        this.images.update((list) => [...list, img]);
        if (!this.imageUrl) this.imageUrl = img.imageUrl;
        this.galleryCaption = '';
        this.uploadingGallery.set(false);
      },
      error: (err) => {
        this.saveError.set(apiErrorMessage(err, this.t('uploadFailed')));
        this.uploadingGallery.set(false);
      },
    });
  }

  deleteGalleryImage(img: AdminComboOfferImage): void {
    if (!this.comboOfferId) return;
    this.comboApi.deleteImage(this.comboOfferId, img.id).subscribe({
      next: () => {
        this.images.update((list) => list.filter((i) => i.id !== img.id));
        if (this.imageUrl === img.imageUrl) this.imageUrl = this.images()[0]?.imageUrl ?? '';
      },
      error: () => this.saveError.set(this.t('deleteFailed')),
    });
  }

  submit(): void {
    this.freeDeliveryError = null;
    if (this.allowFreeDelivery && !isValidMinimum(this.freeDeliveryMinimumAmount)) {
      this.freeDeliveryError = this.t('freeDeliveryMinimumInvalid');
      this.saveError.set(this.freeDeliveryError);
      return;
    }

    if (!this.name.trim() || !this.nameAr.trim() || !this.startDate || !this.endDate || this.comboPrice <= 0) {

      this.saveError.set(this.t('comboOfferRequiredFields'));

      return;

    }

    if (endsBeforeStart(this.startDate, this.endDate)) {

      this.saveError.set(this.t('offerEndBeforeStart'));

      return;

    }



    const request: UpsertAdminComboOfferRequest = {

      name: this.name.trim(),

      nameAr: this.nameAr.trim(),

      description: this.description.trim() || undefined,

      descriptionAr: this.descriptionAr.trim() || undefined,

      imageUrl: this.imageUrl.trim(),

      comboPrice: this.comboPrice,

      startDate: new Date(this.startDate).toISOString(),

      endDate: new Date(this.endDate).toISOString(),

      minimumQuantity: this.minimumQuantity || 1,
      maximumQuantity: this.maximumQuantity ?? undefined,
      displayOrder: this.displayOrder || 0,
      allowFreeDelivery: this.allowFreeDelivery,
      freeDeliveryMinimumAmount: this.allowFreeDelivery ? Number(this.freeDeliveryMinimumAmount) : 0,

      isActive: this.isActive,

    };



    this.submitting.set(true);

    this.saveError.set(null);



    const op =

      this.isEdit() && this.comboOfferId != null

        ? this.comboApi.update(this.comboOfferId, request)

        : this.comboApi.create(request);



    op.subscribe({

      next: (combo) => {

        this.markSaved();
        this.state.set(combo.state);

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
        void this.router.navigate(['/admin/combo-offers', combo.id], { fragment: 'products' });

      },

      error: (err) => {

        this.saveError.set(apiErrorMessage(err, this.t('saveFailed')));

        this.submitting.set(false);

      },

    });

  }



  uploadImage(file: File): void {
    if (!this.comboOfferId) return;

    this.uploadingImage.set(true);
    this.mediaApi.uploadComboOfferImage(this.comboOfferId, file).subscribe({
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
    void this.router.navigate(['/admin/combo-offers']);
  }
}

/** A free-delivery minimum is a number of 0 or more (0 = always free). */
function isValidMinimum(value: unknown): boolean {
  return value !== null && value !== undefined && value !== '' && !Number.isNaN(Number(value)) && Number(value) >= 0;
}
