import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ReturnListItem } from '../../core/models/return.models';
import { LocaleService } from '../../core/services/locale.service';
import { ReturnService } from '../../core/services/return.service';
import { statusLabel } from '../../core/utils/status-label';
import {
  UiBadgeComponent,
  UiEmptyStateComponent, UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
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
    UiSkeletonComponent,
    UiEmptyStateComponent, UiLoadErrorComponent,
    UiBadgeComponent,
  ],
  templateUrl: './my-returns.component.html',
  styleUrl: './my-returns.component.css',
})
export class MyReturnsComponent implements OnInit {
  private readonly returns = inject(ReturnService);
  readonly locale = inject(LocaleService);

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly items = signal<ReturnListItem[]>([]);
  readonly statusVariant = statusVariant;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.returns.listMine().subscribe({
      next: (list) => {
        this.items.set(list);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
