import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { UiRatingStarsComponent } from '../../shared/ui';
import { FlashSaleCountdownComponent } from '../promotions/flash-sale-countdown.component';

export interface HomeHeroMedia {
  /** Admin video banner URL, when one is uploaded. */
  video: string | null;
  /** Poster or store photo; always set, used as the LCP image. */
  image: string;
}

export interface HomeHeroPromo {
  kind: 'flash' | 'combo';
  title: string;
  link: unknown[];
  image: string | null;
  endDate?: string;
  savings?: number;
}

/** Homepage hero: editorial copy + CTAs on the night stage, media with live promo cards. */
@Component({
  selector: 'app-home-hero',
  standalone: true,
  imports: [RouterLink, UiRatingStarsComponent, FlashSaleCountdownComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-hero.component.html',
  styleUrl: './home-hero.component.css',
})
export class HomeHeroComponent {
  private readonly locale = inject(LocaleService);

  readonly media = input.required<HomeHeroMedia>();
  readonly promos = input<HomeHeroPromo[]>([]);
  /** Average of real featured reviews; 0 hides the rating line. */
  readonly rating = input(0);
  readonly ratingText = input('');

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
