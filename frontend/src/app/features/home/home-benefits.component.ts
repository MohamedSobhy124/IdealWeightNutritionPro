import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { STORE_BRANCHES } from '../../core/utils/store-branches';

/**
 * Slim reassurance strip under the hero. Each item maps to something the
 * storefront actually offers: original products, UAE delivery, the checkout's
 * pay-later / COD methods (Tabby, Tamara, COD in payment-labels.ts), and the
 * physical branches.
 */
@Component({
  selector: 'app-home-benefits',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="bn" [attr.aria-label]="t('homeBenefitsLabel')">
      @for (item of items(); track item.icon; let i = $index) {
        <li class="bn__item" [attr.data-tone]="tones[i % tones.length]">
          <span class="bn__icon" aria-hidden="true"><span class="material-icons">{{ item.icon }}</span></span>
          <span class="min-w-0">
            <span class="bn__title">{{ item.title }}</span>
            <span class="bn__lead">{{ item.lead }}</span>
          </span>
        </li>
      }
    </ul>
  `,
  styles: `
    :host { display: block; }
    .bn {
      display: flex;
      gap: 0.75rem;
      margin: 0;
      padding: 0;
      list-style: none;
      overflow-x: auto;
      scroll-snap-type: x mandatory;
      scrollbar-width: none;
    }
    .bn::-webkit-scrollbar { display: none; }
    .bn__item {
      display: flex;
      flex: 0 0 78%;
      align-items: center;
      gap: 0.75rem;
      scroll-snap-align: start;
      --tone: var(--rgb-brand-50);
      --tone-ink: var(--rgb-brand-600);
      border-radius: 1.25rem;
      border: 1px solid rgb(var(--tone-ink) / 0.16);
      background: linear-gradient(135deg, rgb(var(--tone) / 0.85), rgb(var(--rgb-surface-raised)) 70%);
      padding: 0.85rem 1rem;
      transition: transform 0.25s var(--ease-out), box-shadow 0.25s ease;
    }
    .bn__item[data-tone='sky'] { --tone: var(--rgb-sky-soft); --tone-ink: var(--rgb-sky-fg); }
    .bn__item[data-tone='berry'] { --tone: var(--rgb-berry-soft); --tone-ink: var(--rgb-berry-fg); }
    .bn__item[data-tone='sun'] { --tone: var(--rgb-sun-soft); --tone-ink: var(--rgb-sun-fg); }
    @media (hover: hover) {
      .bn__item:hover { transform: translateY(-2px); box-shadow: 0 14px 28px -18px rgb(var(--tone-ink) / 0.55); }
    }
    @media (min-width: 640px) { .bn__item { flex-basis: 46%; } }
    @media (min-width: 1024px) {
      .bn { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); overflow: visible; }
    }
    .bn__icon {
      display: flex;
      height: 2.6rem;
      width: 2.6rem;
      flex-shrink: 0;
      align-items: center;
      justify-content: center;
      border-radius: 999px;
      background: rgb(var(--tone-ink));
      color: #fff;
      box-shadow: 0 8px 18px -10px rgb(var(--tone-ink) / 0.9);
    }
    :host-context(.dark) .bn__icon { color: rgb(var(--rgb-ink-50)); }
    .bn__title { display: block; font-size: 0.88rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .bn__lead { display: block; font-size: 0.76rem; line-height: 1.4; color: rgb(var(--rgb-ink-500)); }
  `,
})
export class HomeBenefitsComponent {
  private readonly locale = inject(LocaleService);
  protected readonly tones = ['brand', 'sky', 'berry', 'sun'];

  protected readonly items = computed(() => {
    this.locale.locale();
    return [
      { icon: 'verified', title: this.t('heroPointOriginal'), lead: this.t('homeBenefitOriginalLead') },
      { icon: 'local_shipping', title: this.t('whyUaeTitle'), lead: this.t('homeBenefitDeliveryLead') },
      { icon: 'credit_card', title: this.t('homeBenefitPayTitle'), lead: this.t('homeBenefitPayLead') },
      {
        icon: 'storefront',
        title: this.t('homeBenefitBranchesTitle').replace('{n}', String(STORE_BRANCHES.length)),
        lead: this.t('homeBenefitBranchesLead'),
      },
    ];
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
