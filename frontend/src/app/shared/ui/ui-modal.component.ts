import { A11yModule } from '@angular/cdk/a11y';
import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  afterNextRender,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  HostListener,
  inject,
  input,
  output,
  PLATFORM_ID,
} from '@angular/core';

/**
 * Lightweight overlay.
 * - `variant="dialog"`: centered dialog on desktop, bottom sheet on mobile.
 * - `variant="drawer"`: full-height side panel anchored to the inline end (RTL aware).
 *
 * Focus is trapped while open and restored to the trigger on close; page scroll is locked.
 */
@Component({
  selector: 'ui-modal',
  standalone: true,
  imports: [A11yModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    ngSkipHydration: 'true',
  },
  styles: `
    .clear-bottom-nav {
      padding-bottom: calc(3.5rem + 1px);
    }

    @media (min-width: 1024px) {
      .clear-bottom-nav {
        padding-bottom: 0;
      }
    }

    .ui-modal__float-close {
      position: absolute;
      top: 0.75rem;
      inset-inline-end: 0.75rem;
      z-index: 5;
      display: grid;
      place-items: center;
      width: 2.75rem;
      height: 2.75rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.8);
      border-radius: 999px;
      background: rgb(var(--rgb-surface-raised) / 0.92);
      color: rgb(var(--rgb-ink-700));
      box-shadow: 0 8px 18px -12px rgb(0 0 0 / 0.5);
      backdrop-filter: blur(6px);
      cursor: pointer;
      transition: transform 0.15s ease, color 0.15s ease;
    }
    .ui-modal__float-close:hover {
      color: rgb(var(--rgb-ink-900));
      transform: rotate(90deg);
    }
    @media (prefers-reduced-motion: reduce) {
      .ui-modal__float-close:hover {
        transform: none;
      }
    }
  `,
  template: `
    @if (open()) {
      <div
        class="fixed inset-0 z-modal flex"
        [class.clear-bottom-nav]="clearBottomNav()"
        [class.items-end]="variant() === 'dialog'"
        [class.justify-center]="variant() === 'dialog'"
        [class.sm:items-center]="variant() === 'dialog'"
        [class.justify-end]="variant() === 'drawer'"
      >
        <div
          class="absolute inset-0 bg-scrim/50 backdrop-blur-[2px] animate-fade-in"
          (click)="dismissOnBackdrop() && closed.emit()"
          aria-hidden="true"
        ></div>
        <div
          role="dialog"
          aria-modal="true"
          [attr.aria-labelledby]="headingId"
          [attr.id]="panelId() || null"
          cdkTrapFocus
          [cdkTrapFocusAutoCapture]="true"
          class="relative z-10 flex w-full flex-col overflow-hidden bg-surface text-ink-900 shadow-overlay overscroll-contain"
          [class]="panelClass()"
        >
          @if (bare()) {
            <h2 [id]="headingId" class="sr-only">{{ heading() }}</h2>
            <button
              type="button"
              class="ui-modal__float-close"
              (click)="closed.emit()"
              [attr.aria-label]="closeLabel()"
            >
              <span class="material-icons !text-[20px]" aria-hidden="true">close</span>
            </button>
            <div class="min-h-0 flex-1 overflow-y-auto" style="overscroll-behavior: contain">
              <ng-content select="[modal-bare]"></ng-content>
            </div>
          } @else {
          <header class="flex shrink-0 items-start justify-between gap-3 border-b border-ink-200 px-5 py-4">
            <div class="min-w-0">
              <h2 [id]="headingId" class="text-balance text-base font-semibold text-ink-900">{{ heading() }}</h2>
              @if (description()) {
                <p class="mt-0.5 text-sm text-ink-500">{{ description() }}</p>
              }
            </div>
            <button
              type="button"
              class="ui-btn-icon -me-2 -mt-1 shrink-0"
              (click)="closed.emit()"
              [attr.aria-label]="closeLabel()"
            >
              <span class="material-icons !text-[20px]" aria-hidden="true">close</span>
            </button>
          </header>
          <div class="min-h-0 flex-1 overflow-y-auto px-5 py-4" style="overscroll-behavior: contain">
            <ng-content></ng-content>
          </div>
          <ng-content select="[modal-footer]"></ng-content>
          }
        </div>
      </div>
    }
  `,
})
export class UiModalComponent {
  private static seq = 0;
  /** Open panels, the front one last. */
  private static readonly stack: UiModalComponent[] = [];

  private readonly document = inject(DOCUMENT);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly open = input(false);
  readonly heading = input('');
  readonly description = input<string | null>(null);
  readonly size = input<'sm' | 'md' | 'lg' | 'xl'>('md');
  readonly variant = input<'dialog' | 'drawer'>('dialog');
  readonly dismissOnBackdrop = input(true);
  readonly closeLabel = input('Close');
  readonly panelId = input<string | null>(null);
  readonly clearBottomNav = input(false);
  /** No header bar: the content fills the panel and a round close button floats on top. */
  readonly bare = input(false);
  readonly closed = output<void>();

  protected readonly headingId = `ui-modal-heading-${++UiModalComponent.seq}`;
  private locked = false;
  private inBody = false;
  private opener: HTMLElement | null = null;

  constructor() {
    afterNextRender(() => {
      // Moving a focused element makes the browser drop its focus, so a panel that is already open gets it back.
      const active = this.document.activeElement as HTMLElement | null;
      this.document.body.appendChild(this.host.nativeElement);
      this.inBody = true;
      if (active && this.host.nativeElement.contains(active)) active.focus();
      else if (this.open()) this.focusPanel();
    });
    effect(() => this.open() && this.bringToFront());
    effect(() => this.setScrollLock(this.open()));
    effect(() => (this.open() ? this.rememberOpener() : this.returnFocus()));
    inject(DestroyRef).onDestroy(() => {
      this.setScrollLock(false);
      this.returnFocus();
      // The host was moved to <body>, so Angular no longer removes it with its parent
      // (e.g. a quick view inside an @if): remove it ourselves or an empty panel stays on screen.
      if (this.isBrowser) this.host.nativeElement.remove();
    });
  }

  /** Panels share one layer, so the last one in <body> is in front: a list opened from a side panel must cover it. */
  private bringToFront(): void {
    const host = this.host.nativeElement as HTMLElement;
    // Before the first render there is nothing to do: it moves the panel to the end itself.
    if (this.inBody && this.document.body.lastElementChild !== host) this.document.body.appendChild(host);
  }

  private focusPanel(): void {
    const panel = (this.host.nativeElement as HTMLElement).querySelector<HTMLElement>('[role="dialog"]');
    const first = panel?.querySelector<HTMLElement>('[cdkFocusInitial], button:not([disabled]), a[href], input:not([disabled]), select, textarea');
    first?.focus();
  }

  private rememberOpener(): void {
    if (!this.isBrowser) return;
    const active = this.document.activeElement as HTMLElement | null;
    if (active && active !== this.document.body && !this.host.nativeElement.contains(active)) this.opener = active;
  }

  /** Only when the closing left focus nowhere: the page may have moved it on purpose. */
  private returnFocus(): void {
    const opener = this.opener;
    this.opener = null;
    if (!this.isBrowser || !opener) return;
    setTimeout(() => {
      const active = this.document.activeElement;
      if (opener.isConnected && (!active || active === this.document.body)) opener.focus();
    });
  }

  protected panelClass(): string {
    if (this.variant() === 'drawer') {
      const width = { sm: 'sm:max-w-sm', md: 'sm:max-w-md', lg: 'sm:max-w-xl', xl: 'sm:max-w-3xl' }[this.size()];
      return `ui-drawer-panel h-full ${width}`;
    }
    const width = { sm: 'sm:max-w-md', md: 'sm:max-w-lg', lg: 'sm:max-w-2xl', xl: 'sm:max-w-4xl' }[this.size()];
    return `max-h-[92dvh] rounded-t-3xl animate-sheet-up sm:rounded-2xl sm:animate-slide-up ${width}`;
  }

  private setScrollLock(lock: boolean): void {
    if (!this.isBrowser || lock === this.locked) return;
    this.locked = lock;
    const stack = UiModalComponent.stack;
    if (lock) stack.push(this);
    else stack.splice(stack.indexOf(this), 1);
    this.document.body.style.overflow = stack.length > 0 ? 'hidden' : '';
  }

  @HostListener('document:keydown.escape', ['$event'])
  onEscape(event: Event): void {
    // A question on top of a side panel closes alone.
    if (event.defaultPrevented || !this.open() || UiModalComponent.stack.at(-1) !== this) return;
    event.preventDefault();
    this.closed.emit();
  }
}
