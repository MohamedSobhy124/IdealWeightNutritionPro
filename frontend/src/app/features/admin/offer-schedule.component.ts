import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { addDays, daysBetween } from '../../core/utils/date-input';
import { UiCardComponent, UiFormFieldComponent } from '../../shared/ui';

/** On or off, and from when to when: the same card for every dated offer. Its fields belong to the form around it. */
@Component({
  selector: 'admin-offer-schedule',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiCardComponent, UiFormFieldComponent],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    <ui-card [heading]="t('sectionSchedule')">
      <label class="admin-switch-row mb-4">
        <span>
          <strong>{{ t('active') }}</strong>
          <small>{{ t(activeHint()) }}</small>
        </span>
        <input type="checkbox" class="ui-switch" [(ngModel)]="active" name="isActive" />
      </label>

      <div class="grid grid-cols-2 gap-3">
        <ui-form-field [label]="t('promoStartDate')" [required]="true">
          <input class="ui-input" type="date" [(ngModel)]="start" name="startDate" required />
        </ui-form-field>
        <ui-form-field [label]="t('promoEndDate')" [required]="true">
          <input class="ui-input" type="date" [min]="start()" [(ngModel)]="end" name="endDate" required />
        </ui-form-field>
      </div>

      <div class="mt-3 grid grid-cols-4 gap-1.5" role="group" [attr.aria-label]="t('offerDuration')">
        @for (length of durations(); track length) {
          <button type="button" class="admin-chip admin-chip--fill" [attr.aria-pressed]="days() === length" [disabled]="!start()" (click)="setDays(length)">
            {{ daysText(length) }}
          </button>
        }
      </div>

      @if ((days() ?? 1) < 1) {
        <p class="ui-error mt-3" role="alert">{{ t('offerEndBeforeStart') }}</p>
      } @else {
        <p class="ui-help mt-3">{{ t('campaignEndHint') }}</p>
      }
    </ui-card>
  `,
})
export class OfferScheduleComponent {
  private readonly locale = inject(LocaleService);
  private readonly form = inject(NgForm);

  readonly start = model.required<string>();
  readonly end = model.required<string>();
  readonly active = model.required<boolean>();
  readonly activeHint = input<AdminUiKey>('offerActiveHint');
  /** Lengths offered beside the dates, in days. */
  readonly durations = input([7, 14, 30, 90]);

  readonly days = computed(() => daysBetween(this.start(), this.end()));

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  setDays(days: number): void {
    this.end.set(addDays(this.start(), days - 1));
    this.form.form.markAsDirty();
  }

  daysText(days: number): string {
    const ar = days === 1 ? 'يوم' : days <= 10 ? `${days} أيام` : `${days} يومًا`;
    return this.locale.pick(days === 1 ? '1 day' : `${days} days`, ar);
  }
}
