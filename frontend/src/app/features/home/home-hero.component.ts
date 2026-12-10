import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  PLATFORM_ID,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { FlashSaleCountdownComponent } from '../promotions/flash-sale-countdown.component';

export interface HomeHeroMedia {
  /** Admin video banner URL, when one is uploaded. */
  video: string | null;
  /** Poster or store photo; always set. */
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

/** A real product shown floating on the store banner. */
export interface HomeHeroShowcase {
  image: string;
  link: unknown[];
}

type BannerSlide =
  | { id: string; kind: 'brand' }
  | ({ id: string } & HomeHeroPromo);

/**
 * Compact banner slider at the top of the home page. One banner per live
 * promotion (real flash sales / combos only) plus the store banner (admin
 * video or photo) last. Short on phones so products show in the first screen.
 */
@Component({
  selector: 'app-home-hero',
  standalone: true,
  imports: [RouterLink, FlashSaleCountdownComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-hero.component.html',
  styleUrl: './home-hero.component.css',
})
export class HomeHeroComponent {
  private readonly locale = inject(LocaleService);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly media = input.required<HomeHeroMedia>();
  readonly promos = input<HomeHeroPromo[]>([]);
  /** Up to three real products floating on the store banner. */
  readonly showcase = input<HomeHeroShowcase[]>([]);
  /** Best real discount on sale right now (whole %); 5+ shows an "Up to N% off" chip. */
  readonly maxDiscount = input(0);

  protected readonly intervalMs = 6000;

  /** Reduced-motion users get the still photo and no autoplay; everyone can pause (WCAG 2.2.2). */
  protected readonly reducedMotion =
    this.isBrowser && !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  protected readonly userPaused = signal(false);
  protected readonly hovering = signal(false);
  protected readonly showVideo = computed(() => !!this.media().video && !this.reducedMotion);

  protected readonly slides = computed<BannerSlide[]>(() => [
    ...this.promos().map((p, i) => ({ ...p, id: `${p.kind}-${i}` })),
    { id: 'brand', kind: 'brand' },
  ]);
  protected readonly active = signal(0);
  private readonly pageVisible = signal(true);
  private readonly inView = signal(true);
  protected readonly autoplaying = computed(
    () =>
      this.isBrowser &&
      !this.reducedMotion &&
      this.slides().length > 1 &&
      !this.userPaused() &&
      !this.hovering() &&
      this.pageVisible() &&
      this.inView(),
  );

  private timer: ReturnType<typeof setTimeout> | null = null;
  private pointerStartX: number | null = null;

  constructor() {
    if (!this.isBrowser) return;
    const destroyRef = inject(DestroyRef);

    effect(() => {
      if (this.active() >= this.slides().length) this.active.set(0);
    });

    effect(() => {
      const playing = this.autoplaying();
      this.active();
      this.clearTimer();
      if (playing) this.timer = setTimeout(() => this.step(1), this.intervalMs);
    });

    // The store video only plays while its banner is the one showing.
    effect(() => {
      this.active();
      this.userPaused();
      queueMicrotask(() => this.applyPlayback());
    });

    const onVisibility = () => this.pageVisible.set(document.visibilityState === 'visible');
    document.addEventListener('visibilitychange', onVisibility);

    let io: IntersectionObserver | null = null;
    if (typeof IntersectionObserver !== 'undefined') {
      io = new IntersectionObserver(([entry]) => {
        this.inView.set(entry.isIntersecting);
        this.applyPlayback();
      }, { threshold: 0.15 });
      queueMicrotask(() => io?.observe(this.host.nativeElement));
    }

    destroyRef.onDestroy(() => {
      this.clearTimer();
      io?.disconnect();
      document.removeEventListener('visibilitychange', onVisibility);
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected slideLabel(i: number): string {
    return this.t('slideNumber').replace('{n}', String(i + 1));
  }

  protected goTo(i: number): void {
    this.active.set(i);
  }

  protected step(delta: number): void {
    const n = this.slides().length;
    if (n < 2) return;
    this.active.update((i) => (i + delta + n) % n);
  }

  protected onPointerDown(event: PointerEvent): void {
    if (event.pointerType === 'mouse') return;
    this.pointerStartX = event.clientX;
  }

  /** Swipe between banners on touch; "next" follows reading direction. */
  protected onPointerUp(event: PointerEvent): void {
    if (this.pointerStartX === null) return;
    const dx = event.clientX - this.pointerStartX;
    this.pointerStartX = null;
    if (Math.abs(dx) < 40) return;
    const rtl = this.host.nativeElement.closest('[dir="rtl"]') !== null;
    const forward = rtl ? dx > 0 : dx < 0;
    this.step(forward ? 1 : -1);
  }

  protected togglePlayback(): void {
    this.userPaused.update((paused) => !paused);
  }

  protected applyPlayback(): void {
    const video = this.host.nativeElement.querySelector('video') as HTMLVideoElement | null;
    if (!video) return;
    const brandIndex = this.slides().findIndex((s) => s.kind === 'brand');
    if (this.userPaused() || !this.inView() || this.active() !== brandIndex) video.pause();
    else void video.play().catch(() => undefined);
  }

  private clearTimer(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}
