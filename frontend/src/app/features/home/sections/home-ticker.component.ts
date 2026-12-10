import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { STORE_BRANCHES } from '../../../core/utils/store-branches';

/**
 * One slim line of store promises that scrolls slowly on its own. Each item is
 * something the store really offers (original products, UAE delivery, the
 * checkout's Tabby / Tamara / COD options, the physical branches).
 * Reduced motion shows a still, swipeable row.
 */
@Component({
  selector: 'app-home-ticker',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="tk" [attr.aria-label]="t('homeBenefitsLabel')" role="region">
      <div class="tk__track">
        @for (copy of [0, 1]; track copy) {
          <ul class="tk__list" [attr.aria-hidden]="copy === 1 ? 'true' : null">
            @for (item of loop(); track $index) {
              <li class="tk__item" [attr.data-tone]="item.tone">
                <span class="material-icons" aria-hidden="true">{{ item.icon }}</span>{{ item.label }}
              </li>
            }
          </ul>
        }
      </div>
    </div>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .tk {
      overflow: hidden;
      border-radius: 999px;
      background: rgb(var(--rgb-brand-500) / 0.07);
      border: 1px solid rgb(var(--rgb-brand-500) / 0.12);
      mask-image: linear-gradient(90deg, transparent, #000 6%, #000 94%, transparent);
    }
    .tk__track {
      display: flex;
      width: max-content;
      animation: tk-scroll 48s linear infinite;
    }
    :host-context([dir='rtl']) .tk__track { animation-name: tk-scroll-rtl; }
    .tk:hover .tk__track { animation-play-state: paused; }
    .tk__list {
      display: flex;
      flex: none;
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .tk__item {
      --tone-ink: var(--rgb-brand-600);
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      min-height: 2.25rem;
      padding-inline: 1.1rem;
      font-size: 0.78rem;
      font-weight: 600;
      color: rgb(var(--rgb-ink-800));
      white-space: nowrap;
    }
    .tk__item::after {
      content: '';
      width: 0.3rem;
      height: 0.3rem;
      margin-inline-start: 1.1rem;
      border-radius: 999px;
      background: rgb(var(--rgb-ink-300));
    }
    .tk__item .material-icons { font-size: 17px; color: rgb(var(--tone-ink)); }
    .tk__item[data-tone='sky'] { --tone-ink: var(--rgb-sky-fg); }
    .tk__item[data-tone='sun'] { --tone-ink: var(--rgb-sun-fg); }
    .tk__item[data-tone='violet'] { --tone-ink: var(--rgb-violet-fg); }
    @keyframes tk-scroll { from { transform: translateX(0); } to { transform: translateX(-50%); } }
    @keyframes tk-scroll-rtl { from { transform: translateX(0); } to { transform: translateX(50%); } }

    @media (prefers-reduced-motion: reduce) {
      .tk { overflow-x: auto; scrollbar-width: none; mask-image: none; }
      .tk__track { animation: none; }
      .tk__list[aria-hidden='true'], .tk__item:nth-child(n + 5) { display: none; }
    }
  `,
})
export class HomeTickerComponent {
  private readonly locale = inject(LocaleService);

  readonly items = computed(() => [
    { icon: 'verified', tone: 'brand', label: this.t('heroPointOriginal') },
    { icon: 'local_shipping', tone: 'sky', label: this.t('whyUaeTitle') },
    { icon: 'credit_card', tone: 'sun', label: this.t('homeBenefitPayTitle') },
    {
      icon: 'storefront',
      tone: 'violet',
      label: this.t('homeBenefitBranchesTitle').replace('{n}', String(STORE_BRANCHES.length)),
    },
  ]);

  /** Each copy repeats the items so one copy is wider than a desktop screen (seamless loop). */
  readonly loop = computed(() => [...this.items(), ...this.items()]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
