import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';

export interface HomeProductType {
  key: string;
  label: string;
  /** What the shop searches for. */
  term: string;
  image: string;
}

/** Quick links to product types (creatine, collagen...), each with a real product photo. */
@Component({
  selector: 'app-home-types',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (types().length > 1) {
      <nav class="pt" [attr.aria-label]="t('homeTypesTitle')">
        <h2 class="pt__title display-title">{{ t('homeTypesTitle') }}</h2>
        <ul class="pt__list">
          @for (type of types(); track type.key) {
            <li>
              <a class="pt__chip" routerLink="/shop" [queryParams]="{ search: type.term }">
                <img [src]="type.image" alt="" width="40" height="40" loading="lazy" />{{ type.label }}
              </a>
            </li>
          }
        </ul>
      </nav>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .pt__title { margin: 0 0 0.6rem; color: rgb(var(--rgb-ink-900)); font-size: 0.9375rem; font-weight: 800; }
    .pt__list { display: flex; gap: 0.5rem; margin: 0; padding: 3px; overflow-x: auto; list-style: none; scrollbar-width: none; }
    .pt__list::-webkit-scrollbar { display: none; }
    .pt__list li { flex: none; }
    .pt__chip {
      display: flex; align-items: center; gap: 0.5rem; min-height: 3rem; padding-block: 0.25rem; padding-inline: 0.3rem 0.95rem;
      border: 1px solid rgb(var(--rgb-ink-200)); border-radius: 999px; background: rgb(var(--rgb-surface-raised));
      color: rgb(var(--rgb-ink-900)); font-size: 0.875rem; font-weight: 700; white-space: nowrap; text-decoration: none; transition: border-color 0.2s ease;
    }
    .pt__chip:hover { border-color: rgb(var(--rgb-brand-500)); color: rgb(var(--rgb-brand-700)); }
    .pt__chip:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 1px; }
    .pt__chip img { width: 2.5rem; height: 2.5rem; padding: 0.2rem; border-radius: 50%; background: #fff; object-fit: contain; }
    @media (min-width: 1024px) {
      .pt { display: flex; align-items: center; gap: 1rem; }
      .pt__title { flex: none; margin: 0; }
      .pt__list { flex-wrap: wrap; overflow: visible; }
    }
  `,
})
export class HomeTypesComponent {
  private readonly locale = inject(LocaleService);
  readonly types = input<HomeProductType[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
