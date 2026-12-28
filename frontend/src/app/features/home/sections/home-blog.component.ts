import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { BlogPostSummary } from '../../../core/models/blog.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';

/** Latest blog posts as a compact, swipeable row; renders nothing when there are none. */
@Component({
  selector: 'app-home-blog',
  standalone: true,
  imports: [IwnDatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (posts().length > 0) {
      <section class="hb" [attr.aria-label]="t('homeBlogTitle')">
        <div class="hb__head">
          <h2 class="hb__title display-title">
            {{ t('homeBlogTitle') }}
          </h2>
          <a class="hb__all" routerLink="/blog">
            {{ t('viewAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
          </a>
        </div>
        <ul class="hb__row">
          @for (post of posts().slice(0, 4); track post.id) {
            <li class="hb__item">
              <a class="bp" [routerLink]="['/blog', post.slug]">
                <span class="bp__media" aria-hidden="true">
                  @if (post.imageUrl) {
                    <img [src]="catalogue.resolveImageUrl(post.imageUrl, 480)" alt="" width="480" height="270" loading="lazy" />
                  } @else {
                    <span class="material-icons">article</span>
                  }
                  @if (pick(post.category, post.categoryAr)) {
                    <span class="bp__cat">{{ pick(post.category, post.categoryAr) }}</span>
                  }
                </span>
                <span class="bp__body">
                  <span class="bp__title">{{ pick(post.title, post.titleAr) }}</span>
                  <span class="bp__excerpt">{{ pick(post.excerpt, post.excerptAr) }}</span>
                  <span class="bp__meta">
                    <span class="material-icons" aria-hidden="true">schedule</span>
                    {{ post.publishedDate | iwnDate }} · {{ post.readTime }} {{ t('minRead') }}
                  </span>
                </span>
              </a>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .hb__head { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-bottom: 0.65rem; }
    .hb__title { min-width: 0; margin: 0; font-size: 1.25rem; font-weight: 800; line-height: 1.3; color: rgb(var(--rgb-ink-900)); }
    .hb__all { display: inline-flex; align-items: center; flex: none; min-height: 2.75rem; color: rgb(var(--rgb-brand-700)); font-size: 0.875rem; font-weight: 700; text-decoration: none; white-space: nowrap; }
    .hb__all:hover { text-decoration: underline; }
    .hb__all .material-icons { font-size: 18px; }

    .hb__row {
      display: flex; gap: 0.75rem; margin: 0; padding: 0.1rem 0.1rem 0.5rem; list-style: none;
      overflow-x: auto; overscroll-behavior-x: contain; scroll-snap-type: x mandatory; scrollbar-width: none;
    }
    .hb__row::-webkit-scrollbar { display: none; }
    .hb__item { flex: 0 0 74%; min-width: 0; scroll-snap-align: start; }

    .bp {
      display: flex; flex-direction: column; height: 100%; overflow: hidden; border-radius: 0.75rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.7); background: rgb(var(--rgb-surface-raised));
      color: rgb(var(--rgb-ink-900)); text-decoration: none;
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    @media (hover: hover) {
      .bp:hover { border-color: rgb(var(--rgb-brand-400)); box-shadow: var(--shadow-card); }
      .bp:hover .bp__media img { transform: scale(1.05); }
      .bp:hover .bp__title { color: rgb(var(--rgb-brand-700)); }
    }
    .bp:active { transform: scale(0.98); }
    .bp__media {
      position: relative; display: grid; place-items: center; aspect-ratio: 16 / 9; overflow: hidden;
      background: rgb(var(--rgb-photo)); color: rgb(var(--rgb-brand-solid));
    }
    .bp__media img { width: 100%; height: 100%; object-fit: cover; transition: transform 0.5s ease; }
    .bp__media > .material-icons { font-size: 2.5rem; }
    .bp__cat {
      position: absolute; top: 0.5rem; inset-inline-start: 0.5rem; max-width: calc(100% - 1rem);
      padding: 0.15rem 0.55rem; border-radius: 999px; background: rgb(var(--rgb-brand-solid)); color: #fff;
      font-size: 0.68rem; font-weight: 800; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
    }
    .bp__body { display: flex; flex: 1; flex-direction: column; gap: 0.3rem; padding: 0.7rem 0.8rem 0.8rem; }
    .bp__title {
      font-size: 0.9rem; font-weight: 800; line-height: 1.3; transition: color 0.2s ease;
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
    }
    .bp__excerpt {
      font-size: 0.75rem; line-height: 1.45; color: rgb(var(--rgb-ink-600));
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
    }
    .bp__meta {
      display: inline-flex; align-items: center; gap: 0.25rem; margin-top: auto; padding-top: 0.3rem;
      font-size: 0.7rem; font-weight: 600; color: rgb(var(--rgb-ink-500));
    }
    .bp__meta .material-icons { font-size: 14px; }

    @media (min-width: 640px) {
      .hb__title { font-size: 1.5rem; }
      .hb__item { flex-basis: 42%; }
    }
    @media (min-width: 1024px) {
      .hb__row { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); overflow: visible; }
    }
    @media (prefers-reduced-motion: reduce) {
      .bp, .bp__media img, .bp__title { transition: none; }
      .bp:hover, .bp:active, .bp:hover .bp__media img { transform: none; }
    }
  `,
})
export class HomeBlogComponent {
  protected readonly locale = inject(LocaleService);
  protected readonly catalogue = inject(CatalogueService);
  readonly posts = input<BlogPostSummary[]>([]);

  pick(en: string, ar: string | null | undefined): string {
    return this.locale.pick(en ?? '', ar || en || '');
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
