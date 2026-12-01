import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminProductContent } from '../../../core/models/admin-product.models';
import { LocaleService } from '../../../core/services/locale.service';
import { UiFormFieldComponent } from '../../../shared/ui';

/**
 * Bilingual description, suggested use, health notes and specification fields.
 * Used by both the create and edit product screens. It edits `content` in place and
 * registers its controls with the parent `<form>`, so the parent's dirty state still works.
 */
@Component({
  selector: 'admin-product-content-fields',
  changeDetection: ChangeDetectionStrategy.Default,
  standalone: true,
  imports: [FormsModule, UiFormFieldComponent],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
      <ui-form-field [label]="t('descriptionEn')" [required]="true" [for]="idPrefix() + '-desc'" [error]="errorFor()(idPrefix() + '-desc')">
        <textarea [id]="idPrefix() + '-desc'" class="ui-textarea" rows="4" dir="ltr"
          [(ngModel)]="content().description" name="description" (ngModelChange)="changed()"></textarea>
      </ui-form-field>
      <ui-form-field [label]="t('descriptionAr')" [required]="true" [for]="idPrefix() + '-desc-ar'" [error]="errorFor()(idPrefix() + '-desc-ar')">
        <textarea [id]="idPrefix() + '-desc-ar'" class="ui-textarea" rows="4" dir="rtl"
          [(ngModel)]="content().descriptionAr" name="descriptionAr" (ngModelChange)="changed()"></textarea>
      </ui-form-field>
    </div>

    <details class="group mt-4 rounded-xl border border-ink-100" [open]="hasOptionalContent()">
      <summary class="flex cursor-pointer list-none items-center justify-between gap-3 px-4 py-3">
        <span>
          <span class="block text-sm font-semibold text-ink-900">{{ t('moreDetails') }}</span>
          <span class="block text-xs text-ink-500">{{ t('moreDetailsHint') }}</span>
        </span>
        <span class="material-icons text-ink-400 transition-transform group-open:rotate-180" aria-hidden="true">expand_more</span>
      </summary>
      <div class="grid grid-cols-1 gap-4 border-t border-ink-100 p-4 sm:grid-cols-2">
        @for (f of optionalFields; track f.key) {
          <ui-form-field [label]="t(f.key)" [for]="idPrefix() + '-' + f.key">
            <textarea [id]="idPrefix() + '-' + f.key" class="ui-textarea" rows="3" [attr.dir]="f.rtl ? 'rtl' : 'ltr'"
              [(ngModel)]="content()[f.key]" [name]="f.key" (ngModelChange)="changed()"></textarea>
          </ui-form-field>
        }
      </div>
    </details>
  `,
})
export class AdminProductContentFieldsComponent {
  private readonly locale = inject(LocaleService);

  readonly content = input.required<AdminProductContent>();
  readonly idPrefix = input('pc');
  readonly errorFor = input<(id: string) => string | null>(() => null);
  /** Optional hook so OnPush parents (snapshot-based dirty checks) can react to edits. */
  readonly onChange = input<(() => void) | null>(null);

  readonly optionalFields = [
    { key: 'suggestedUse', rtl: false },
    { key: 'suggestedUseAr', rtl: true },
    { key: 'healthNotes', rtl: false },
    { key: 'healthNotesAr', rtl: true },
    { key: 'specification', rtl: false },
    { key: 'specificationAr', rtl: true },
  ] as const;

  private openedOnce = false;

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  /** Open the section when it already holds text (edit screen); never force it closed afterwards. */
  hasOptionalContent(): boolean {
    if (this.openedOnce) return true;
    const c = this.content();
    this.openedOnce = this.optionalFields.some((f) => !!c[f.key]?.trim());
    return this.openedOnce;
  }

  changed(): void {
    this.onChange()?.();
  }
}
