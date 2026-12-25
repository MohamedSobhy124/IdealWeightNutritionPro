import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { NewsletterService } from '../../../core/services/newsletter.service';
import { readGuestNewsletterEmail, writeGuestNewsletterEmail } from '../../../core/services/newsletter-storage';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { UiToastService } from '../../../shared/ui/ui-toast.service';

/**
 * Newsletter band on the home page. Same API and guest-email storage as the
 * footer form; signed-in shoppers subscribe with their account email.
 * Promises news and offers only — there is no real sign-up discount code.
 */
@Component({
  selector: 'app-home-newsletter',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="nl" [attr.aria-label]="t('newsletterTitle')">
      <div class="nl__copy">
        <span class="nl__icon" aria-hidden="true"><span class="material-icons">mark_email_unread</span></span>
        <div class="min-w-0">
          <h2 class="nl__title display-title">{{ t('homeNewsletterTitle') }}</h2>
          <p class="nl__lead">{{ t('homeNewsletterLead') }}</p>
        </div>
      </div>

      <div class="nl__form-wrap">
        @if (subscribed()) {
          <p class="nl__done" role="status">
            <span class="material-icons" aria-hidden="true">check_circle</span>
            {{ message() || t('newsletterSubscribed') }}
          </p>
        } @else if (auth.isAuthenticated()) {
          <button type="button" class="nl__btn nl__btn--wide" (click)="subscribeAccount()" [disabled]="busy()" [attr.aria-busy]="busy()">
            <span class="material-icons" aria-hidden="true">notifications_active</span>
            {{ t('homeNewsletterJoin') }}
          </button>
          @if (auth.profile()?.email; as email) {
            <p class="nl__note">{{ t('homeNewsletterAs').replace('{email}', email) }}</p>
          }
        } @else {
          <form class="nl__form" (ngSubmit)="subscribeGuest()" novalidate>
            <label class="sr-only" for="home-nl-email">{{ t('email') }}</label>
            <input
              id="home-nl-email"
              type="email"
              name="email"
              autocomplete="email"
              inputmode="email"
              [placeholder]="t('newsletterEmailPlaceholder')"
              [ngModel]="email()"
              (ngModelChange)="email.set($event)"
              [attr.aria-invalid]="error() ? 'true' : null"
              [attr.aria-describedby]="message() ? 'home-nl-msg' : 'home-nl-privacy'"
            />
            <button type="submit" class="nl__btn" [disabled]="busy()" [attr.aria-busy]="busy()">
              {{ t('homeNewsletterJoin') }}
            </button>
          </form>
        }
        @if (message() && !subscribed()) {
          <p id="home-nl-msg" class="nl__msg" [class.nl__msg--error]="error()" role="status">{{ message() }}</p>
        }
        <p id="home-nl-privacy" class="nl__privacy">
          <span class="material-icons" aria-hidden="true">lock</span>{{ t('homeNewsletterPrivacy') }}
        </p>
      </div>
    </section>
  `,
  styles: `
    :host { display: block; }
    /* Slim bar: icon + one line of copy, then an inline email field. */
    .nl {
      position: relative;
      isolation: isolate;
      overflow: hidden;
      display: grid;
      gap: 0.85rem;
      border-radius: 1.25rem;
      padding: 1rem;
      color: #fff;
      background: var(--grad-brand);
    }
    .nl::after {
      content: '';
      position: absolute;
      z-index: -1;
      inset-inline-end: -4rem;
      top: -5rem;
      width: 13rem;
      height: 13rem;
      border-radius: 999px;
      background: rgb(var(--rgb-lime) / 0.22);
      filter: blur(10px);
    }
    .nl__copy { display: flex; align-items: center; gap: 0.75rem; min-width: 0; }
    .nl__icon {
      display: grid; place-items: center; flex: none; width: 2.5rem; height: 2.5rem; border-radius: 0.85rem;
      background: rgb(0 0 0 / 0.18);
    }
    .nl__icon .material-icons { font-size: 1.35rem; color: rgb(var(--rgb-lime)); }
    .nl__title { margin: 0; color: inherit; font-size: 1rem; font-weight: 800; line-height: 1.25; }
    .nl__lead { margin: 0.15rem 0 0; font-size: 0.75rem; line-height: 1.45; }
    .nl__form { display: flex; gap: 0.4rem; padding: 0.3rem; border-radius: 999px; background: rgb(255 255 255 / 0.96); }
    .nl__form input {
      flex: 1; min-width: 0; min-height: 2.5rem; padding-inline: 0.85rem; border: 0; outline: none;
      background: transparent; color: rgb(17 24 39); font: inherit; font-size: 0.875rem;
    }
    .nl__form input::placeholder { color: rgb(75 85 99); opacity: 1; }
    .nl__form:focus-within { box-shadow: 0 0 0 3px rgb(var(--rgb-lime) / 0.6); }
    .nl__btn {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.35rem; flex: none;
      min-height: 2.5rem; padding: 0.35rem 1.1rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-lime)); color: rgb(var(--rgb-forest-deep));
      font: inherit; font-size: 0.85rem; font-weight: 800; cursor: pointer;
      transition: transform 0.15s ease, filter 0.2s ease;
    }
    .nl__btn:hover { filter: brightness(1.05); }
    .nl__btn:active { transform: scale(0.97); }
    .nl__btn:disabled { opacity: 0.7; cursor: progress; }
    .nl__btn--wide { width: 100%; }
    .nl__btn .material-icons { font-size: 18px; }
    .nl__note, .nl__privacy, .nl__msg { margin: 0.45rem 0 0; font-size: 0.7rem; }
    .nl__privacy { display: flex; align-items: center; gap: 0.25rem; }
    .nl__privacy .material-icons { font-size: 13px; }
    .nl__msg { font-weight: 700; }
    .nl__msg--error { color: rgb(255 228 230); }
    .nl__done { display: flex; align-items: center; gap: 0.4rem; margin: 0; font-weight: 700; font-size: 0.875rem; }
    .nl__done .material-icons { color: rgb(var(--rgb-lime)); }

    @media (min-width: 768px) {
      .nl { grid-template-columns: minmax(0, 1fr) minmax(0, 26rem); align-items: center; gap: 2rem; padding: 1.25rem 1.75rem; }
      .nl__title { font-size: 1.2rem; }
      .nl__lead { font-size: 0.82rem; }
    }
    @media (prefers-reduced-motion: reduce) { .nl__btn { transition: none; } .nl__btn:active { transform: none; } }
  `,
})
export class HomeNewsletterComponent {
  protected readonly auth = inject(AuthService);
  private readonly locale = inject(LocaleService);
  private readonly api = inject(NewsletterService);
  private readonly toast = inject(UiToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  protected readonly email = signal('');
  protected readonly busy = signal(false);
  protected readonly subscribed = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly error = signal(false);

  constructor() {
    effect(() => {
      const signedIn = this.auth.isAuthenticated();
      if (!this.isBrowser) return;
      untracked(() => {
        this.message.set(null);
        if (signedIn) {
          this.api.getStatus().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
            next: (status) => this.subscribed.set(status.isSubscribed),
            error: () => this.subscribed.set(false),
          });
        } else {
          this.subscribed.set(!!readGuestNewsletterEmail());
        }
      });
    });
  }

  protected subscribeAccount(): void {
    this.send(this.auth.profile()?.email ?? undefined, false);
  }

  protected subscribeGuest(): void {
    const email = this.email().trim();
    if (!email || !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email)) {
      this.message.set(this.t('newsletterInvalidEmail'));
      this.error.set(true);
      return;
    }
    this.send(email, true);
  }

  private send(email: string | undefined, guest: boolean): void {
    this.busy.set(true);
    this.message.set(null);
    this.error.set(false);
    this.api.subscribe(email, 'Home').pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (res) => {
        if (guest && email) writeGuestNewsletterEmail(email);
        const text = res.message || this.t('newsletterSubscribed');
        this.message.set(text);
        this.subscribed.set(true);
        this.busy.set(false);
        this.toast.success(text);
      },
      error: (err) => {
        this.message.set(apiErrorMessage(err, this.t('newsletterSubscribeFailed')));
        this.error.set(true);
        this.busy.set(false);
      },
    });
  }

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
