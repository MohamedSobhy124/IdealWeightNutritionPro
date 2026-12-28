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
import { pictureSet } from '../../core/utils/picture-size';
import { FlashSaleCountdownComponent } from '../promotions/flash-sale-countdown.component';

/** Data saver is on, or the connection is too slow for a video. The photo stays. */
function savesData(): boolean {
  if (typeof navigator === 'undefined') return false;
  const connection = (navigator as { connection?: { saveData?: boolean; effectiveType?: string } }).connection;
  return !!connection && (!!connection.saveData || /^(slow-2g|2g|3g)$/.test(connection.effectiveType ?? ''));
}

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

/** A shop photo with its own headline and link. */
export interface HomeHeroPhoto {
  kind: 'photo';
  title: string;
  lead: string;
  cta: string;
  link: unknown[];
  params?: Record<string, string>;
  image: string;
  /** Colour of the panel with the words; green without one. */
  tone?: 'yellow' | 'mint';
  /** Part of the photo to keep in view (CSS object-position). */
  position?: string;
}

type BannerSlide =
  | { id: string; kind: 'brand' }
  | ({ id: string } & HomeHeroPromo)
  | ({ id: string } & HomeHeroPhoto);

/**
 * Photo banner at the top of the home page: one per live promotion (real flash
 * sales / combos only), then the store banner (admin video or photo) and the
 * shop photos. The words stand on a coloured panel, never on the photo itself.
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
  /** More photo banners after the store banner. */
  readonly photos = input<HomeHeroPhoto[]>([]);
  /** Best real discount on sale right now (whole %); from 5 it is the store banner's headline. */
  readonly maxDiscount = input(0);

  protected readonly intervalMs = 6000;

  protected toneOf(slide: BannerSlide | undefined): string {
    return (slide?.kind === 'photo' && slide.tone) || 'green';
  }

  /** Reduced-motion users get the still photo and no autoplay; everyone can pause (WCAG 2.2.2). */
  protected readonly reducedMotion =
    this.isBrowser && !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  protected readonly userPaused = signal(false);
  protected readonly hovering = signal(false);
  protected readonly showVideo = computed(() => !!this.media().video && !this.reducedMotion && !savesData());
  protected readonly mediaSizes = computed(() => pictureSet(this.media().image));
  /** The video is megabytes, so it waits until the page itself is there and its banner is showing. */
  protected readonly videoTime = computed(() => this.pageLoaded() && this.slides()[this.active()]?.kind === 'brand');
  private readonly pageLoaded = signal(false);

  protected readonly slides = computed<BannerSlide[]>(() => [
    ...this.promos().map((p, i) => ({ ...p, id: `${p.kind}-${i}` })),
    { id: 'brand', kind: 'brand' },
    ...this.photos().map((p, i) => ({ ...p, id: `photo-${i}` })),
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

    const onLoad = () => this.pageLoaded.set(true);
    if (document.readyState === 'complete') onLoad();
    else window.addEventListener('load', onLoad, { once: true });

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
      window.removeEventListener('load', onLoad);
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
