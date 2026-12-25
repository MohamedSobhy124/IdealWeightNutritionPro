import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { LocaleService } from '../../../core/services/locale.service';
import { SEASONAL_THEMES, StorefrontThemeId, StorefrontThemeService } from '../../../core/services/storefront-theme.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent } from '../../../shared/ui';

/** Admin switch for the storefront's seasonal theme (ribbon + accent). */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [IwnDatePipe, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent],
  template: `
    <ui-page-header [title]="t('seasonThemeTitle')" [subtitle]="t('seasonThemeLead')" />
    @if (loading()) {
      <ui-skeleton height="14rem" />
    } @else if (error()) {
      <div class="ui-card">
        <ui-load-error [title]="error()!" (retry)="load()" />
      </div>
    } @else {
      <div class="st-grid">
        <button type="button" class="st-opt" [class.is-on]="current() === 'none'" [disabled]="busy()" (click)="choose('none')">
          <span class="st-swatch st-swatch--none"><span class="material-icons">block</span></span>
          <span class="st-name">{{ t('seasonThemeNone') }}</span>
          <span class="st-greet">{{ t('seasonThemeNoneLead') }}</span>
          @if (current() === 'none') { <span class="st-on">{{ t('seasonThemeActive') }}</span> }
        </button>
        @for (s of themes; track s.id) {
          <button type="button" class="st-opt" [class.is-on]="current() === s.id" [disabled]="busy()" (click)="choose(s.id)">
            <span class="st-swatch" [attr.data-season]="s.id"><span class="material-icons">{{ s.icon }}</span></span>
            <span class="st-name">{{ locale.pick(s.name.en, s.name.ar) }}</span>
            <span class="st-greet">{{ locale.pick(s.greeting.en, s.greeting.ar) }}</span>
            @if (current() === s.id) { <span class="st-on">{{ t('seasonThemeActive') }}</span> }
          </button>
        }
      </div>
      @if (updatedAt()) {
        <p class="mt-4 text-xs text-ink-500">{{ t('seasonThemeUpdated') }} {{ updatedAt() | iwnDate: 'dateTime' }}</p>
      }
    }
  `,
  styles: `
    .st-grid { display: grid; gap: 0.75rem; grid-template-columns: repeat(auto-fill, minmax(14rem, 1fr)); }
    .st-opt {
      position: relative; display: flex; flex-direction: column; align-items: flex-start; gap: 0.35rem; padding: 1rem;
      border: 1.5px solid rgb(var(--rgb-ink-200)); border-radius: 1rem; background: rgb(var(--rgb-surface-raised));
      font: inherit; text-align: start; cursor: pointer; transition: border-color 0.2s, box-shadow 0.2s;
    }
    .st-opt:hover { border-color: rgb(var(--rgb-brand-500) / 0.6); }
    .st-opt.is-on { border-color: rgb(var(--rgb-brand-600)); box-shadow: 0 0 0 3px rgb(var(--rgb-brand-500) / 0.2); }
    .st-opt:disabled { cursor: progress; opacity: 0.7; }
    .st-swatch {
      display: grid; place-items: center; width: 100%; height: 3.5rem; border-radius: 0.75rem; color: #fef3c7;
      background: linear-gradient(90deg, #1e1b4b, #4c1d95 50%, #1e1b4b);
    }
    .st-swatch[data-season='eid'] { background: linear-gradient(90deg, #065f46, #0f766e 50%, #065f46); }
    .st-swatch[data-season='national-day'] { background: linear-gradient(90deg, #00732f 0 25%, #fff 25% 50%, #111 50% 75%, #c8102e 75%); color: #fff; }
    .st-swatch[data-season='national-day'] .material-icons { padding: 0.2rem; border-radius: 999px; background: rgb(0 0 0 / 0.55); }
    .st-swatch[data-season='summer'] { background: linear-gradient(90deg, #f97316, #facc15 50%, #f97316); color: #431407; }
    .st-swatch[data-season='new-year'] { background: linear-gradient(90deg, #0f172a, #1e3a8a 50%, #0f172a); color: #fde68a; }
    .st-swatch[data-season='white-friday'] { background: linear-gradient(90deg, #111827, #374151 50%, #111827); color: #fff; }
    .st-swatch--none { background: rgb(var(--rgb-ink-100)); color: rgb(var(--rgb-ink-500)); }
    .st-name { font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .st-greet { font-size: 0.78rem; color: rgb(var(--rgb-ink-600)); }
    .st-on {
      position: absolute; top: 0.5rem; inset-inline-end: 0.5rem; padding: 0.1rem 0.55rem; border-radius: 999px;
      background: rgb(var(--rgb-brand-solid)); color: #fff; font-size: 0.7rem; font-weight: 800;
    }
  `,
})
export class AdminStorefrontThemeComponent implements OnInit {
  private readonly api = inject(StorefrontThemeService);
  private readonly toast = inject(UiToastService);
  readonly locale = inject(LocaleService);

  readonly themes = SEASONAL_THEMES;
  readonly current = signal<StorefrontThemeId>('none');
  readonly updatedAt = signal<string | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getAdmin().subscribe({
      next: (res) => {
        this.current.set(res.theme);
        this.updatedAt.set(res.updatedAt ?? null);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('loadRecordError'));
        this.loading.set(false);
      },
    });
  }

  choose(theme: StorefrontThemeId): void {
    if (theme === this.current() || this.busy()) return;
    this.busy.set(true);
    this.api.setAdmin(theme).subscribe({
      next: (res) => {
        this.current.set(res.theme);
        this.updatedAt.set(res.updatedAt ?? null);
        this.busy.set(false);
        this.toast.success(this.t('seasonThemeSaved'));
      },
      error: (err) => {
        this.busy.set(false);
        this.toast.failure(err, this.t('seasonThemeFailed'));
      },
    });
  }
}
