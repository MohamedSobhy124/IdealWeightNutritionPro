import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';

interface DiscoverCard {
  id: string;
  icon: string;
  tone: string;
  title: string;
  lead: string;
  link: string;
  image: string | null;
}

/**
 * One row of small teaser cards for the non-shop parts of the site (services,
 * blog, our stores), replacing the big sections that used to sit on the home
 * page. A card whose page has no content (e.g. no services yet) is hidden.
 */
@Component({
  selector: 'app-home-discover',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="dc" [attr.aria-label]="t('homeDiscoverTitle')">
      <h2 class="dc__title display-title">
        <span class="dc__icon" aria-hidden="true"><span class="material-icons">explore</span></span>
        {{ t('homeDiscoverTitle') }}
      </h2>
      <ul class="dc__row">
        @for (card of cards(); track card.id) {
          <li class="dc__item">
            <a class="dcard" [routerLink]="card.link" [attr.data-tone]="card.tone">
              <span class="dcard__media" aria-hidden="true">
                @if (card.image) {
                  <img [src]="card.image" alt="" width="320" height="200" loading="lazy" />
                }
                <span class="dcard__badge"><span class="material-icons">{{ card.icon }}</span></span>
              </span>
              <span class="dcard__body">
                <span class="dcard__name">{{ card.title }}</span>
                <span class="dcard__lead">{{ card.lead }}</span>
              </span>
              <span class="dcard__go material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
            </a>
          </li>
        }
      </ul>
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .dc__title {
      display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.65rem; font-size: 1.0625rem; font-weight: 800;
      line-height: 1.25; color: rgb(var(--rgb-ink-900));
    }
    .dc__icon {
      display: grid; place-items: center; flex: none; width: 1.9rem; height: 1.9rem; border-radius: 0.65rem;
      background: linear-gradient(135deg, rgb(var(--rgb-sky)), rgb(var(--rgb-brand-500))); color: #fff;
    }
    .dc__icon .material-icons { font-size: 1.1rem; }
    .dc__row {
      display: flex; gap: 0.75rem; margin: 0; padding: 0.1rem 0.1rem 0.4rem; list-style: none;
      overflow-x: auto; overscroll-behavior-x: contain; scroll-snap-type: x mandatory; scrollbar-width: none;
    }
    .dc__row::-webkit-scrollbar { display: none; }
    .dc__item { flex: 0 0 72%; scroll-snap-align: start; }
    .dc__item:only-child { flex-basis: 100%; }
    @media (min-width: 640px) {
      .dc__title { font-size: 1.375rem; }
      .dc__row { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); overflow: visible; }
      /* A lone card becomes a wide banner: picture beside the text. */
      .dc__item:only-child { grid-column: 1 / -1; }
      .dc__item:only-child .dcard { flex-direction: row; align-items: stretch; }
      .dc__item:only-child .dcard__media { flex: 0 0 38%; aspect-ratio: auto; min-height: 8rem; }
      .dc__item:only-child .dcard__badge { bottom: auto; top: 50%; inset-inline-start: auto; inset-inline-end: -1.15rem; translate: 0 -50%; }
      .dc__item:only-child .dcard__body { justify-content: center; padding: 1rem 3rem 1rem 1.75rem; }
      :host-context([dir='rtl']) .dc__item:only-child .dcard__body { padding: 1rem 1.75rem 1rem 3rem; }
      .dc__item:only-child .dcard__go { bottom: 50%; translate: 0 50%; }
    }

    .dcard {
      --tone: var(--rgb-brand-50);
      --tone-ink: var(--rgb-brand-600);
      position: relative; display: flex; flex-direction: column; height: 100%; overflow: hidden;
      border-radius: 1.1rem; border: 1px solid rgb(var(--tone-ink) / 0.16);
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-ink-900)); text-decoration: none;
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    .dcard[data-tone='sky'] { --tone: var(--rgb-sky-soft); --tone-ink: var(--rgb-sky-fg); }
    .dcard[data-tone='berry'] { --tone: var(--rgb-berry-soft); --tone-ink: var(--rgb-berry-fg); }
    .dcard[data-tone='violet'] { --tone: var(--rgb-violet-soft); --tone-ink: var(--rgb-violet-fg); }
    @media (hover: hover) {
      .dcard:hover { transform: translateY(-2px); box-shadow: 0 16px 28px -20px rgb(var(--tone-ink) / 0.8); }
    }
    .dcard:active { transform: scale(0.98); }
    .dcard__media {
      position: relative; display: block; aspect-ratio: 16 / 8; background: rgb(var(--tone)); overflow: hidden;
    }
    .dcard__media img { width: 100%; height: 100%; object-fit: cover; }
    .dcard__badge {
      position: absolute; bottom: -1rem; inset-inline-start: 0.85rem; display: grid; place-items: center;
      width: 2.3rem; height: 2.3rem; border-radius: 0.75rem; background: rgb(var(--tone-ink)); color: #fff;
      box-shadow: 0 0 0 3px rgb(var(--rgb-surface-raised));
    }
    .dcard__media:not(:has(img)) .dcard__badge { bottom: auto; top: 50%; inset-inline-start: 50%; translate: -50% -50%; width: 3rem; height: 3rem; box-shadow: none; }
    :host-context([dir='rtl']) .dcard__media:not(:has(img)) .dcard__badge { translate: 50% -50%; }
    .dcard__badge .material-icons { font-size: 1.2rem; }
    .dcard__body { display: flex; flex-direction: column; gap: 0.2rem; padding: 1.3rem 2.5rem 0.85rem 0.9rem; }
    :host-context([dir='rtl']) .dcard__body { padding: 1.3rem 0.9rem 0.85rem 2.5rem; }
    .dcard__name { font-size: 0.9rem; font-weight: 800; }
    .dcard__lead {
      font-size: 0.75rem; line-height: 1.45; color: rgb(var(--rgb-ink-600));
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
    }
    .dcard__go {
      position: absolute; bottom: 0.85rem; inset-inline-end: 0.85rem; font-size: 18px; color: rgb(var(--tone-ink));
      transition: translate 0.2s ease;
    }
    .dcard:hover .dcard__go { translate: 3px 0; }
    :host-context([dir='rtl']) .dcard:hover .dcard__go { translate: -3px 0; }
    @media (prefers-reduced-motion: reduce) {
      .dcard, .dcard__go { transition: none; }
      .dcard:hover, .dcard:active { transform: none; }
    }
  `,
})
export class HomeDiscoverComponent {
  private readonly locale = inject(LocaleService);

  readonly hasServices = input(false);
  readonly serviceImage = input<string | null>(null);
  readonly hasBlog = input(false);
  readonly blogImage = input<string | null>(null);
  readonly storeImage = input<string | null>(null);

  readonly cards = computed((): DiscoverCard[] => {
    const cards: DiscoverCard[] = [];
    if (this.hasServices()) {
      cards.push({ id: 'services', icon: 'event_available', tone: 'sky', title: this.t('homeDiscoverServices'), lead: this.t('homeDiscoverServicesLead'), link: '/services', image: this.serviceImage() });
    }
    if (this.hasBlog()) {
      cards.push({ id: 'blog', icon: 'menu_book', tone: 'berry', title: this.t('homeDiscoverBlog'), lead: this.t('homeDiscoverBlogLead'), link: '/blog', image: this.blogImage() });
    }
    cards.push({ id: 'stores', icon: 'storefront', tone: 'violet', title: this.t('homeDiscoverStores'), lead: this.t('homeDiscoverStoresLead'), link: '/about', image: this.storeImage() });
    return cards;
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
