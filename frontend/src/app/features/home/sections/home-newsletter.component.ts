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
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';
import { UiToastService } from '../../../shared/ui/ui-toast.service';

/**
 * Newsletter band on the home page. Same API and guest-email storage as the
 * footer form; signed-in shoppers subscribe with their account email.
 * Promises news and offers only — there is no real sign-up discount code.
 */
@Component({
  selector: 'app-home-newsletter',
  standalone: true,
  imports: [FormsModule, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="nl" [attr.aria-label]="t('newsletterTitle')" appReveal>
      <span class="nl__glow nl__glow--a" aria-hidden="true"></span>
      <span class="nl__glow nl__glow--b" aria-hidden="true"></span>

      <div class="nl__copy">
        <span class="nl__icon" aria-hidden="true"><span class="material-icons">mark_email_unread</span></span>
        <div>
          <h2 class="nl__title display-title">{{ t('homeNewsletterTitle') }}</h2>
          <p class="nl__lead">{{ t('homeNewsletterLead') }}</p>
          <ul class="nl__perks">
            <li><span class="material-icons" aria-hidden="true">bolt</span>{{ t('homeNewsletterPerkDeals') }}</li>
            <li><span class="material-icons" aria-hidden="true">new_releases</span>{{ t('homeNewsletterPerkNew') }}</li>
            <li><span class="material-icons" aria-hidden="true">tips_and_updates</span>{{ t('homeNewsletterPerkTips') }}</li>
          </ul>
        </div>
      </div>

      <div class="nl__form-wrap">
        @if (subscribed()) {
          <p class="nl__done" role="status">
            <span class="material-icons" aria-hidden="true">check_circle</span>
            {{ message() || t('newsletterSubscribed') }}
          </p>
        } @else if (auth.isAuthenticated()) {
          <button type="button" class="ui-btn-lime ui-btn-lg nl__btn" (click)="subscribeAccount()" [disabled]="busy()" [attr.aria-busy]="busy()">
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
              [attr.aria-describedby]="message() ? 'home-nl-msg' : null"
            />
            <button type="submit" class="ui-btn-lime nl__btn" [disabled]="busy()" [attr.aria-busy]="busy()">
              {{ t('homeNewsletterJoin') }}
            </button>
          </form>
        }
        @if (message() && !subscribed()) {
          <p id="home-nl-msg" class="nl__msg" [class.nl__msg--error]="error()" role="status">{{ message() }}</p>
        }
        <p class="nl__privacy">
          <span class="material-icons" aria-hidden="true">lock</span>{{ t('homeNewsletterPrivacy') }}
        </p>
      </div>
    </section>
  `,
  styles: `
    :host { display: block; }
    .nl {
      position: relative;
      isolation: isolate;
      overflow: hidden;
      display: grid;
      gap: 1.5rem;
      border-radius: 1.75rem;
      padding: 1.75rem 1.25rem;
      color: #fff;
      background: var(--grad-brand);
    }
    @media (min-width: 640px) { .nl { padding: 2.5rem 2rem; } }
    @media (min-width: 1024px) {
      .nl { grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr); align-items: center; gap: 3rem; padding: 3rem; }
    }
    .nl__glow { position: absolute; z-index: -1; border-radius: 999px; filter: blur(50px); pointer-events: none; }
    .nl__glow--a { width: 18rem; height: 18rem; inset-block-start: -8rem; inset-inline-end: -4rem; background: rgb(200 240 78 / 0.45); }
    .nl__glow--b { width: 16rem; height: 16rem; inset-block-end: -9rem; inset-inline-start: 20%; background: rgb(219 68 110 / 0.35); }
    .nl__copy { display: flex; align-items: flex-start; gap: 1rem; }
    .nl__icon {
      display: grid; place-items: center; flex-shrink: 0;
      width: 3.25rem; height: 3.25rem; border-radius: 1.1rem;
      background: rgb(255 255 255 / 0.16); border: 1px solid rgb(255 255 255 / 0.3);
      color: rgb(var(--rgb-lime));
    }
    .nl__icon .material-icons { font-size: 1.6rem; }
    .nl__title { margin: 0; font-size: var(--font-display-sm); color: #fff; }
    .nl__lead { margin: 0.5rem 0 0; color: rgb(255 255 255 / 0.85); line-height: 1.6; }
    .nl__perks { display: flex; flex-wrap: wrap; gap: 0.4rem 1rem; margin: 0.9rem 0 0; padding: 0; list-style: none; font-size: 0.82rem; font-weight: 700; }
    .nl__perks li { display: inline-flex; align-items: center; gap: 0.3rem; }
    .nl__perks .material-icons { font-size: 1rem; color: rgb(var(--rgb-lime)); }
    .nl__form {
      display: flex; gap: 0.4rem; padding: 0.35rem;
      border-radius: 999px; background: rgb(255 255 255 / 0.95);
      box-shadow: 0 18px 40px -20px rgb(0 0 0 / 0.55);
    }
    .nl__form input {
      flex: 1; min-width: 0; border: 0; background: transparent; outline: none;
      padding-inline: 1rem; font: inherit; color: rgb(20 28 24);
    }
    .nl__form input::placeholder { color: rgb(94 105 98); }
    .nl__btn { border-radius: 999px; }
    .nl__form .nl__btn { min-height: 2.9rem; padding-inline: 1.25rem; }
    .nl__note, .nl__privacy { margin: 0.6rem 0 0; font-size: 0.78rem; color: rgb(255 255 255 / 0.8); }
    .nl__privacy { display: flex; align-items: center; gap: 0.3rem; }
    .nl__privacy .material-icons { font-size: 0.95rem; }
    .nl__msg { margin: 0.6rem 0 0; font-size: 0.85rem; font-weight: 700; }
    .nl__msg--error { color: rgb(255 214 214); }
    .nl__done {
      display: flex; align-items: center; gap: 0.5rem; margin: 0;
      border-radius: 1rem; background: rgb(255 255 255 / 0.16); border: 1px solid rgb(255 255 255 / 0.3);
      padding: 1rem 1.1rem; font-weight: 700;
    }
    .nl__done .material-icons { color: rgb(var(--rgb-lime)); }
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
