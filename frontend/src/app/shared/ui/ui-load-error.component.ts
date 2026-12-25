import { ChangeDetectionStrategy, Component, OnInit, inject, input, output } from '@angular/core';
import { UI } from '../../core/i18n/ui-text';
import { PAGE_STATUS } from '../../core/seo/page-status';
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
      <ui-empty-state icon="cloud_off" [title]="title() ?? pick('loadFailed')" [danger]="true" [mainHeading]="mainHeading()">
        <button type="button" class="ui-btn-secondary" (click)="retry.emit()">
          <span class="material-icons !text-[18px]" aria-hidden="true">refresh</span>{{ pick('tryAgain') }}
        </button>
      </ui-empty-state>
    </div>
  `,
})
export class UiLoadErrorComponent implements OnInit {
  private readonly locale = inject(LocaleService);
  private readonly pageStatus = inject(PAGE_STATUS, { optional: true });

  /** Replaces the general text. */
  readonly title = input<string | null>(null);
  /** When the whole page could not be loaded. */
  readonly mainHeading = input(false);
  readonly retry = output<void>();

  ngOnInit(): void {
    // "Try again later", so search engines do not keep this text as the page.
    if (this.pageStatus && this.mainHeading()) this.pageStatus.code = 503;
  }

  protected pick(key: 'loadFailed' | 'tryAgain'): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
