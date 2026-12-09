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
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';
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

/** A real number shown in the hero's stat strip; 0 hides it. */
export interface HomeHeroStat {
  icon: string;
  label: string;
  value: number;
  /** Digits after the decimal point (ratings). */
  decimals?: number;
  /** Shown after the number, e.g. "+" or "★". */
  suffix?: string;
}

type HeroSlide =
  | { id: string; kind: 'brand' }
  | ({ id: string } & HomeHeroPromo);

/**
 * Homepage hero: full-bleed video banner. The copy rotates through a brand
 * slide plus one slide per live promotion (real flash sales / combos only),
 * with trust badges and a count-up stat strip built from real store numbers.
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
  protected readonly nav = inject(StorefrontNavService);

  readonly media = input.required<HomeHeroMedia>();
  readonly promos = input<HomeHeroPromo[]>([]);
  readonly stats = input<HomeHeroStat[]>([]);

  protected readonly intervalMs = 7000;

  /** Reduced-motion users get the still photo, no autoplay and no count-up; everyone can pause (WCAG 2.2.2). */
  protected readonly reducedMotion =
    this.isBrowser && !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  protected readonly userPaused = signal(false);
  protected readonly hovering = signal(false);
  protected readonly showVideo = computed(() => !!this.media().video && !this.reducedMotion);
  protected readonly chips = computed(() => this.nav.categories().slice(0, 5));

  protected readonly slides = computed<HeroSlide[]>(() => [
    { id: 'brand', kind: 'brand' },
    ...this.promos().map((p, i) => ({ ...p, id: `${p.kind}-${i}` })),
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

  protected readonly trust = computed(() => {
    this.locale.locale();
    return [
      { icon: 'verified', tone: 'lime', label: this.t('heroPointOriginal') },
      { icon: 'local_shipping', tone: 'sky', label: this.t('whyUaeTitle') },
      { icon: 'credit_card', tone: 'sun', label: this.t('homeBenefitPayTitle') },
      { icon: 'lock', tone: 'violet', label: this.t('securePayments') },
    ];
  });

  protected readonly visibleStats = computed(() => this.stats().filter((s) => s.value > 0));
  /** 0 → 1 while the numbers count up; SSR and reduced motion render the final values. */
  private readonly countProgress = signal(1);
  private counted = false;
  private readonly statsEl = viewChild<ElementRef<HTMLElement>>('statsEl');

  private timer: ReturnType<typeof setTimeout> | null = null;
  private pointerStartX: number | null = null;

  constructor() {
    this.nav.ensureLoaded();
    if (!this.isBrowser) return;
    const destroyRef = inject(DestroyRef);

    // Keep the index valid if promotions change after load.
    effect(() => {
      if (this.active() >= this.slides().length) this.active.set(0);
    });

    // One timer per slide; restarts whenever the slide or the pause state changes.
    effect(() => {
      const playing = this.autoplaying();
      this.active();
      this.clearTimer();
      if (playing) this.timer = setTimeout(() => this.step(1), this.intervalMs);
    });

    const onVisibility = () => this.pageVisible.set(document.visibilityState === 'visible');
    document.addEventListener('visibilitychange', onVisibility);

    let io: IntersectionObserver | null = null;
    let statsIo: IntersectionObserver | null = null;
    if (typeof IntersectionObserver !== 'undefined') {
      io = new IntersectionObserver(([entry]) => {
        this.inView.set(entry.isIntersecting);
        this.applyPlayback();
      }, { threshold: 0.15 });
      queueMicrotask(() => io?.observe(this.host.nativeElement));

      // Count up once, the first time the stat strip (with real values) is on screen.
      effect(() => {
        const el = this.statsEl()?.nativeElement;
        if (!el || this.counted || this.reducedMotion) return;
        statsIo?.disconnect();
        statsIo = new IntersectionObserver(([entry]) => {
          if (!entry.isIntersecting || this.counted) return;
          this.counted = true;
          statsIo?.disconnect();
          this.runCountUp();
        }, { threshold: 0.4 });
        statsIo.observe(el);
      });
    }

    destroyRef.onDestroy(() => {
      this.clearTimer();
      io?.disconnect();
      statsIo?.disconnect();
      document.removeEventListener('visibilitychange', onVisibility);
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected slideLabel(i: number): string {
    return this.t('slideNumber').replace('{n}', String(i + 1));
  }

  protected categoryName(c: { name: string; nameAr: string }): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  protected goTo(i: number): void {
    this.active.set(i);
  }

  private step(delta: number): void {
    const n = this.slides().length;
    if (n < 2) return;
    this.active.update((i) => (i + delta + n) % n);
  }

  protected onPointerDown(event: PointerEvent): void {
    if (event.pointerType === 'mouse') return;
    this.pointerStartX = event.clientX;
  }

  /** Swipe between slides on touch; "next" follows reading direction. */
  protected onPointerUp(event: PointerEvent): void {
    if (this.pointerStartX === null) return;
    const dx = event.clientX - this.pointerStartX;
    this.pointerStartX = null;
    if (Math.abs(dx) < 50) return;
    const rtl = this.host.nativeElement.closest('[dir="rtl"]') !== null;
    const forward = rtl ? dx > 0 : dx < 0;
    this.step(forward ? 1 : -1);
  }

  protected formatStat(s: HomeHeroStat): string {
    const decimals = s.decimals ?? 0;
    const value = s.value * this.countProgress();
    const text = value.toLocaleString('en-US', { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
    return text + (s.suffix ?? '');
  }

  protected togglePlayback(): void {
    this.userPaused.update((paused) => !paused);
    this.applyPlayback();
  }

  /** Plays only while visible and not paused by the user. */
  protected applyPlayback(): void {
    const video = this.host.nativeElement.querySelector('video') as HTMLVideoElement | null;
    if (!video) return;
    if (this.userPaused() || !this.inView()) video.pause();
    else void video.play().catch(() => undefined);
  }

  private runCountUp(): void {
    const duration = 1400;
    const start = performance.now();
    this.countProgress.set(0);
    const tick = (now: number) => {
      const t = Math.min(1, (now - start) / duration);
      this.countProgress.set(1 - Math.pow(1 - t, 3));
      if (t < 1) requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  }

  private clearTimer(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}
