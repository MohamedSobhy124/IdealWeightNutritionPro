import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  PLATFORM_ID,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';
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

/** Homepage hero: full-bleed video banner with copy, CTAs, category chips and live promo cards. */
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
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  protected readonly nav = inject(StorefrontNavService);

  readonly media = input.required<HomeHeroMedia>();
  readonly promos = input<HomeHeroPromo[]>([]);
  /** Average of real featured reviews; 0 hides the rating line. */
  readonly rating = input(0);
  readonly ratingText = input('');

  /** Reduced-motion users get the still photo; everyone can pause (WCAG 2.2.2). */
  protected readonly reducedMotion =
    this.isBrowser && !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  protected readonly userPaused = signal(false);
  protected readonly showVideo = computed(() => !!this.media().video && !this.reducedMotion);
  protected readonly chips = computed(() => this.nav.categories().slice(0, 5));

  private inView = true;

  constructor() {
    this.nav.ensureLoaded();
    if (!this.isBrowser || typeof IntersectionObserver === 'undefined') return;
    const io = new IntersectionObserver(([entry]) => {
      this.inView = entry.isIntersecting;
      this.applyPlayback();
    }, { threshold: 0.15 });
    queueMicrotask(() => io.observe(this.host.nativeElement));
    inject(DestroyRef).onDestroy(() => io.disconnect());
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected categoryName(c: { name: string; nameAr: string }): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  protected togglePlayback(): void {
    this.userPaused.update((paused) => !paused);
    this.applyPlayback();
  }

  /** Plays only while visible and not paused by the user. */
  protected applyPlayback(): void {
    const video = this.host.nativeElement.querySelector('video') as HTMLVideoElement | null;
    if (!video) return;
    if (this.userPaused() || !this.inView) video.pause();
    else void video.play().catch(() => undefined);
  }
}
