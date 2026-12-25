import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ReturnRequest } from '../../core/models/return.models';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { ReturnService } from '../../core/services/return.service';
import { buildReturnTimeline } from '../../core/utils/return-timeline';
import { isNotFound } from '../../core/utils/load-failure';
import { returnConditionLabel, statusLabel } from '../../core/utils/status-label';
import {
  UiBadgeComponent,
  UiCardComponent,
  UiEmptyStateComponent,
  UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiOrderLineComponent,
  UiSkeletonComponent,
  UiTimelineComponent,
  statusVariant,
} from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    IwnDatePipe,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiOrderLineComponent,
    UiCardComponent,
    UiBadgeComponent,
    UiTimelineComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent,
    UiLoadErrorComponent,
  ],
  templateUrl: './return-detail.component.html',
  styleUrl: './return-detail.component.css',
})
export class ReturnDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly returns = inject(ReturnService);
  readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly failed = signal(false);
  readonly item = signal<ReturnRequest | null>(null);
  private id = 0;
  /** Guests: secure order token from the order email link. */
  readonly accessToken = signal<string | null>(null);
  readonly statusVariant = statusVariant;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  labelCondition(condition: string): string {
    return returnConditionLabel(condition, (key) => this.t(key));
  }

  timelineItems(status: string, requestDate: string) {
    return buildReturnTimeline(status, requestDate, (key) => this.t(key));
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!Number.isFinite(id) || id <= 0) {
      this.error.set(this.t('invalidReturn'));
      this.loading.set(false);
      return;
    }

    const token = this.route.snapshot.queryParamMap.get('token');
    this.accessToken.set(token);
    this.id = id;
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.returns.get(this.id, this.accessToken()).subscribe({
      next: (ret) => {
        this.item.set(ret);
        this.loading.set(false);
      },
      error: (error) => {
        if (isNotFound(error)) this.error.set(this.t('returnNotFound'));
        else this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
