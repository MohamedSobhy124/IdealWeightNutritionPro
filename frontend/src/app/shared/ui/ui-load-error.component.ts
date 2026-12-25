import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { UI } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { UiEmptyStateComponent } from './ui-empty-state.component';

/** Shown where content could not be loaded, with a button that tries again. */
@Component({
  selector: 'ui-load-error',
  standalone: true,
  imports: [UiEmptyStateComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div role="alert">
      <ui-empty-state icon="cloud_off" [title]="title() ?? pick('loadFailed')" [danger]="true">
        <button type="button" class="ui-btn-secondary" (click)="retry.emit()">
          <span class="material-icons !text-[18px]" aria-hidden="true">refresh</span>{{ pick('tryAgain') }}
        </button>
      </ui-empty-state>
    </div>
  `,
})
export class UiLoadErrorComponent {
  private readonly locale = inject(LocaleService);

  /** Replaces the general text. */
  readonly title = input<string | null>(null);
  readonly retry = output<void>();

  protected pick(key: 'loadFailed' | 'tryAgain'): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
