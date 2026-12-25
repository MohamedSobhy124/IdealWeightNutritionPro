import { ChangeDetectionStrategy, Component, computed, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { PAGE_STATUS } from '../../core/seo/page-status';
import { LocaleService } from '../../core/services/locale.service';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';

/** Friendly 404: illustration, product search and a few category shortcuts back into the shop. */
@Component({
  selector: 'app-not-found',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="nf ui-fade-in">
      <div class="nf__art" aria-hidden="true">
        <span class="nf__blob nf__blob--a"></span>
        <span class="nf__blob nf__blob--b"></span>
        <svg viewBox="0 0 220 140" class="nf__svg">
          <defs>
            <linearGradient id="nf-g" x1="0" x2="1" y1="0" y2="1">
              <stop offset="0" stop-color="rgb(11 106 86)" />
              <stop offset="1" stop-color="rgb(14 150 170)" />
            </linearGradient>
          </defs>
          <text x="110" y="104" text-anchor="middle" font-family="Outfit, Manrope, sans-serif" font-size="108" font-weight="800" fill="url(#nf-g)">404</text>
          <circle cx="182" cy="30" r="9" fill="rgb(200 240 78)" />
          <circle cx="34" cy="118" r="6" fill="rgb(219 68 110)" opacity="0.8" />
        </svg>
      </div>

      <h1 class="nf__title display-title">{{ t('pageNotFound') }}</h1>
      <p class="nf__lead">{{ t('notFoundLead') }}</p>

      <form class="nf__search" role="search" (submit)="search($event, q.value)">
        <span class="material-icons" aria-hidden="true">search</span>
        <input #q type="search" [placeholder]="t('searchProductsNav')" [attr.aria-label]="t('searchProducts')" />
        <button type="submit" class="ui-btn-gradient">{{ t('searchProducts') }}</button>
      </form>

      @if (chips().length) {
        <nav class="nf__chips" [attr.aria-label]="t('megaShopByCategory')">
          @for (c of chips(); track c.id) {
            <a routerLink="/shop" [queryParams]="{ categoryId: c.id }">{{ c.label }}</a>
          }
        </nav>
      }

      <div class="nf__actions">
        <a routerLink="/" class="ui-btn-secondary">{{ t('backToHome') }}</a>
        <a routerLink="/shop" class="ui-btn-primary">{{ t('shopNow') }}</a>
      </div>
    </section>
  `,
  styles: [
    `
      .nf {
        position: relative;
        display: flex;
        flex-direction: column;
        align-items: center;
        gap: 0.75rem;
        overflow: hidden;
        margin: 1rem auto;
        max-width: 44rem;
        border-radius: 2rem;
        border: 1px solid rgb(var(--rgb-ink-200) / 0.55);
        background: var(--grad-mesh);
        padding: 2.5rem 1.25rem 3rem;
        text-align: center;
      }
      .nf__art { position: relative; width: min(18rem, 80%); }
      .nf__svg { position: relative; display: block; width: 100%; height: auto; }
      .nf__blob { position: absolute; border-radius: 999px; filter: blur(30px); opacity: 0.6; }
      .nf__blob--a { width: 9rem; height: 9rem; inset-block-start: 0; inset-inline-start: 0; background: rgb(var(--rgb-sky) / 0.45); }
      .nf__blob--b { width: 7rem; height: 7rem; inset-block-end: 0; inset-inline-end: 0; background: rgb(var(--rgb-lime) / 0.5); }
      @media (prefers-reduced-motion: no-preference) {
        .nf__svg { animation: float 6s ease-in-out infinite; }
      }
      .nf__title { margin: 0; font-size: clamp(1.5rem, 4vw, 2.1rem); color: rgb(var(--rgb-ink-900)); }
      .nf__lead { margin: 0; max-width: 30rem; color: rgb(var(--rgb-ink-600)); line-height: 1.6; }
      .nf__search {
        display: flex;
        align-items: center;
        gap: 0.5rem;
        width: 100%;
        max-width: 30rem;
        margin-top: 0.75rem;
        border-radius: 999px;
        border: 1px solid var(--border);
        background: rgb(var(--rgb-surface-raised));
        padding: 0.3rem 0.3rem 0.3rem 1rem;
        box-shadow: var(--shadow-card);
      }
      :host-context([dir='rtl']) .nf__search { padding: 0.3rem 1rem 0.3rem 0.3rem; }
      .nf__search .material-icons { color: rgb(var(--rgb-ink-400)); }
      .nf__search input {
        flex: 1;
        min-width: 0;
        border: 0;
        background: transparent;
        color: var(--text);
        font: inherit;
        outline: none;
      }
      .nf__search button { min-height: 2.6rem; border-radius: 999px; padding-inline: 1.1rem; }
      .nf__chips { display: flex; flex-wrap: wrap; justify-content: center; gap: 0.45rem; margin-top: 0.25rem; }
      .nf__chips a {
        border-radius: 999px;
        border: 1px solid rgb(var(--rgb-brand-200));
        background: rgb(var(--rgb-surface-raised) / 0.8);
        padding: 0.4rem 0.9rem;
        font-size: 0.82rem;
        font-weight: 700;
        color: rgb(var(--rgb-brand-700));
        text-decoration: none;
      }
      .nf__chips a:hover { background: rgb(var(--rgb-brand-50)); }
      .nf__actions { display: flex; flex-wrap: wrap; justify-content: center; gap: 0.6rem; margin-top: 0.75rem; }
      .nf__actions a { text-decoration: none; }
      @keyframes float {
        0%, 100% { transform: translateY(0); }
        50% { transform: translateY(-8px); }
      }
    `,
  ],
})
export class NotFoundComponent implements OnInit {
  private readonly locale = inject(LocaleService);
  private readonly nav = inject(StorefrontNavService);
  private readonly router = inject(Router);
  private readonly status = inject(PAGE_STATUS, { optional: true });

  protected readonly chips = computed(() =>
    this.nav
      .categories()
      .slice(0, 6)
      .map((c) => ({ id: c.id, label: this.locale.pick(c.name, c.nameAr) })),
  );

  ngOnInit(): void {
    if (this.status) this.status.code = 404;
    this.nav.ensureLoaded();
  }

  protected search(event: Event, query: string): void {
    event.preventDefault();
    const q = query.trim();
    void this.router.navigate(['/shop'], { queryParams: q ? { search: q } : {} });
  }

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
