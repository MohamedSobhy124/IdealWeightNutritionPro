import { ChangeDetectionStrategy, Component, inject, input, model, output } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { UiCardComponent, UiFormFieldComponent } from '../../shared/ui';
import { UploadButtonComponent } from './upload-button.component';

/** The main picture of an offer or post: preview, upload and address. More about pictures can go inside. */
@Component({
  selector: 'admin-picture-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiCardComponent, UiFormFieldComponent, UploadButtonComponent],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    <ui-card [heading]="t('sectionPicture')">
      @if (url()) {
        <img class="admin-cover" [src]="catalogue.resolveImageUrl(url(), 320)" alt="" />
      } @else {
        <div class="admin-cover admin-cover--empty"><span class="material-icons" aria-hidden="true">image</span></div>
      }
      @if (canUpload()) {
        <admin-upload-button class="mt-3 block" [label]="t('uploadImage')" [busy]="uploading()" (picked)="picked.emit($event)" />
      } @else {
        <p class="ui-help mt-3">{{ t('pictureAfterSave') }}</p>
      }
      <ui-form-field class="mt-3 block" [label]="t('imageUrl')">
        <input class="ui-input" dir="ltr" maxlength="500" [(ngModel)]="url" name="imageUrl" />
      </ui-form-field>
      <ng-content />
    </ui-card>
  `,
})
export class PictureCardComponent {
  readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);

  readonly url = model.required<string>();
  /** A picture can only be sent for something that was saved. */
  readonly canUpload = input.required<boolean>();
  readonly uploading = input(false);
  readonly picked = output<File>();

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }
}
