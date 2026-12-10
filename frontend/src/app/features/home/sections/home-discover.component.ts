import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { STORE_BRANCHES, STORE_CONTACT } from '../../../core/utils/store-branches';

/**
 * "Visit our branches" banner: store photo with the real branch list,
 * one-tap directions (Google Maps) and a call button.
 */
@Component({
  selector: 'app-home-discover',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="vs" [attr.aria-label]="t('whyBranchesTitle')">
      <div class="vs__media">
        @if (storeImage()) {
          <img [src]="storeImage()" alt="" width="640" height="400" loading="lazy" />
        }
        <span class="vs__shade" aria-hidden="true"></span>
        <div class="vs__intro">
          <span class="vs__chip">
            <span class="material-icons" aria-hidden="true">storefront</span>{{ t('homeBenefitBranchesTitle').replace('{n}', '' + branches().length) }}
          </span>
          <h2 class="vs__title display-title">{{ t('whyBranchesTitle') }}</h2>
          <p class="vs__lead">{{ t('whyBranchesLead') }}</p>
        </div>
      </div>

      <div class="vs__panel">
        <ul class="vs__list">
          @for (b of branches(); track b.map; let i = $index) {
            <li class="vs__branch">
              <span class="vs__pin" [attr.data-tone]="i % 2" aria-hidden="true"><span class="material-icons">location_on</span></span>
              <span class="vs__info">
                <span class="vs__name">{{ b.name }}</span>
                <span class="vs__addr">{{ b.address }}</span>
              </span>
              <a class="vs__dir" [href]="b.map" target="_blank" rel="noopener" [attr.aria-label]="t('homeBranchesDirections') + ' – ' + b.name">
                <span class="material-icons" aria-hidden="true">directions</span><span class="vs__dir-text">{{ t('homeBranchesDirections') }}</span>
              </a>
            </li>
          }
        </ul>
        <div class="vs__actions">
          <a class="vs__call" [href]="contact.phoneHref">
            <span class="material-icons" aria-hidden="true">call</span>{{ t('homeBranchesCall') }}
            <span class="vs__phone" dir="ltr">{{ contact.phoneDisplay }}</span>
          </a>
          <a class="vs__more" routerLink="/about">
            {{ t('ourBranches') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
          </a>
        </div>
      </div>
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .vs {
      display: grid;
      overflow: hidden;
      border-radius: 1.4rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.6);
      background: rgb(var(--rgb-surface-raised));
      box-shadow: 0 20px 40px -32px rgb(var(--rgb-forest-deep) / 0.7);
    }

    /* Photo side with the heading on top of it */
    .vs__media {
      position: relative;
      display: flex;
      align-items: flex-end;
      min-height: 11.5rem;
      overflow: hidden;
      background: var(--grad-brand);
      color: #fff;
    }
    .vs__media img {
      position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover;
      transition: transform 0.8s ease;
    }
    @media (hover: hover) { .vs:hover .vs__media img { transform: scale(1.04); } }
    .vs__shade {
      position: absolute; inset: 0;
      background: linear-gradient(0deg, rgb(var(--rgb-forest-deep) / 0.92) 0%, rgb(var(--rgb-forest-deep) / 0.45) 55%, rgb(var(--rgb-forest-deep) / 0.05) 100%);
    }
    .vs__intro { position: relative; display: flex; flex-direction: column; align-items: flex-start; gap: 0.3rem; padding: 1rem 1.1rem; }
    .vs__chip {
      display: inline-flex; align-items: center; gap: 0.25rem; padding: 0.2rem 0.6rem; border-radius: 999px;
      background: rgb(var(--rgb-lime)); color: rgb(var(--rgb-forest-deep)); font-size: 0.7rem; font-weight: 800;
    }
    .vs__chip .material-icons { font-size: 14px; }
    .vs__title { margin: 0; font-size: 1.25rem; font-weight: 800; line-height: 1.2; color: #fff; }
    .vs__lead { margin: 0; font-size: 0.8rem; line-height: 1.45; color: rgb(255 255 255 / 0.85); }

    /* Branch list + actions */
    .vs__panel { display: flex; flex-direction: column; gap: 0.75rem; padding: 0.9rem; }
    .vs__list { display: flex; flex-direction: column; gap: 0.5rem; margin: 0; padding: 0; list-style: none; }
    .vs__branch {
      display: flex; align-items: center; gap: 0.65rem; padding: 0.6rem 0.65rem; border-radius: 1rem;
      background: rgb(var(--rgb-ink-100) / 0.5); border: 1px solid rgb(var(--rgb-ink-200) / 0.5);
    }
    .vs__pin {
      display: grid; place-items: center; flex: none; width: 2.4rem; height: 2.4rem; border-radius: 0.8rem;
      background: rgb(var(--rgb-violet-soft)); color: rgb(var(--rgb-violet-fg));
    }
    .vs__pin[data-tone='1'] { background: rgb(var(--rgb-sky-soft)); color: rgb(var(--rgb-sky-fg)); }
    .vs__pin .material-icons { font-size: 1.3rem; }
    .vs__info { display: flex; flex: 1; flex-direction: column; min-width: 0; }
    .vs__name { font-size: 0.88rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .vs__addr {
      font-size: 0.72rem; color: rgb(var(--rgb-ink-600));
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
    }
    .vs__dir {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.25rem; flex: none;
      min-width: 2.75rem; min-height: 2.75rem; padding: 0 0.7rem; border-radius: 999px;
      background: rgb(var(--rgb-brand-600)); color: #fff; font-size: 0.75rem; font-weight: 800; text-decoration: none;
      transition: filter 0.2s ease, transform 0.15s ease;
    }
    .vs__dir .material-icons { font-size: 18px; }
    .vs__dir:hover { filter: brightness(1.08); }
    .vs__dir:active { transform: scale(0.95); }
    .vs__dir-text { display: none; }

    .vs__actions { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.5rem; }
    .vs__call {
      display: inline-flex; align-items: center; gap: 0.35rem; min-height: 2.75rem; padding: 0.3rem 1rem;
      border-radius: 999px; background: var(--grad-brand); color: #fff; font-size: 0.82rem; font-weight: 800;
      text-decoration: none; box-shadow: 0 10px 20px -12px rgb(var(--rgb-brand-600) / 0.9);
      transition: filter 0.2s ease, transform 0.15s ease;
    }
    .vs__call .material-icons { font-size: 18px; }
    .vs__call:hover { filter: brightness(1.06); }
    .vs__call:active { transform: scale(0.97); }
    .vs__phone { font-weight: 600; opacity: 0.9; font-size: 0.75rem; }
    .vs__more {
      display: inline-flex; align-items: center; gap: 0.15rem; min-height: 2.75rem; padding: 0 0.4rem;
      color: rgb(var(--rgb-brand-700)); font-size: 0.8rem; font-weight: 700; text-decoration: none;
    }
    .vs__more .material-icons { font-size: 18px; }
    .vs__more:hover { text-decoration: underline; }

    @media (min-width: 400px) {
      .vs__dir-text { display: inline; }
    }
    @media (min-width: 768px) {
      .vs { grid-template-columns: 1.05fr 1fr; }
      .vs__media { min-height: 15rem; }
      .vs__shade {
        background: linear-gradient(0deg, rgb(var(--rgb-forest-deep) / 0.9) 0%, rgb(var(--rgb-forest-deep) / 0.35) 60%, rgb(var(--rgb-forest-deep) / 0.1) 100%);
      }
      .vs__intro { padding: 1.4rem 1.5rem; }
      .vs__title { font-size: 1.6rem; }
      .vs__lead { font-size: 0.88rem; max-width: 26rem; }
      .vs__panel { justify-content: center; padding: 1.25rem 1.4rem; }
    }
    @media (prefers-reduced-motion: reduce) {
      .vs__media img, .vs__dir, .vs__call { transition: none; }
      .vs:hover .vs__media img, .vs__dir:active, .vs__call:active { transform: none; }
    }
  `,
})
export class HomeDiscoverComponent {
  private readonly locale = inject(LocaleService);

  readonly storeImage = input<string | null>(null);

  readonly contact = STORE_CONTACT;
  readonly branches = computed(() =>
    STORE_BRANCHES.map((b) => ({ name: this.t(b.nameKey), address: this.t(b.addressKey), map: b.mapUrl })),
  );

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
