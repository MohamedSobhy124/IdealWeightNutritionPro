import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { isPlatformBrowser } from '@angular/common';
import { PLATFORM_ID } from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { NewsletterService } from '../../core/services/newsletter.service';
import {
  clearGuestNewsletterEmail,
  readGuestNewsletterEmail,
} from '../../core/services/newsletter-storage';
import { apiErrorMessage } from '../../core/utils/api-error';
import { UiConfirmService, UiFormFieldComponent, UiPageHeaderComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [FormsModule, RouterLink, UiPageHeaderComponent, UiFormFieldComponent],
  templateUrl: './newsletter-unsubscribe.component.html',
  styleUrl: './newsletter-unsubscribe.component.css',
})
export class NewsletterUnsubscribeComponent implements OnInit {
  private readonly newsletterApi = inject(NewsletterService);
  private readonly route = inject(ActivatedRoute);
  private readonly platformId = inject(PLATFORM_ID);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);

  readonly email = signal('');
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal(false);
  readonly done = signal(false);

  /** From the link in the email. It names the address, so nothing has to be typed. */
  readonly token = signal<string | null>(null);

  ngOnInit(): void {
    this.token.set(this.route.snapshot.queryParamMap.get('token'));
    const fromQuery = this.route.snapshot.queryParamMap.get('email')?.trim();
    if (fromQuery) {
      this.email.set(fromQuery);
      return;
    }

    if (isPlatformBrowser(this.platformId)) {
      const stored = readGuestNewsletterEmail();
      if (stored) {
        this.email.set(stored);
      }
    }
  }


  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  async unsubscribe(): Promise<void> {
    const token = this.token();
    const value = this.email().trim();
    if (!token && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(value)) {
      this.message.set(this.t('newsletterInvalidEmail'));
      this.error.set(true);
      return;
    }

    const confirmed = await this.confirmDialog.ask({
      title: this.t('newsletterConfirmUnsubscribe'),
      confirmLabel: this.t('newsletterUnsubscribe'),
      icon: 'unsubscribe',
    });
    if (!confirmed) return;

    this.busy.set(true);
    this.message.set(null);
    this.error.set(false);
    this.newsletterApi.unsubscribe(token ? { token } : { email: value }).subscribe({
      next: (res) => {
        if (!res.confirmationSent) clearGuestNewsletterEmail();
        this.done.set(true);
        this.message.set(res.message || this.t('newsletterUnsubscribed'));
        this.busy.set(false);
      },
      error: (err) => {
        this.message.set(apiErrorMessage(err, this.t('newsletterUnsubscribeFailed')));
        // An old link: the customer can ask for a new one.
        if ((err as { status?: number }).status === 400) this.token.set(null);
        this.error.set(true);
        this.busy.set(false);
      },
    });
  }
}
