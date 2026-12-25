import { ChangeDetectionStrategy, Component, inject, OnInit, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { LocaleService } from '../../core/services/locale.service';
import { UI, UiKey } from '../../core/i18n/ui-text';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  template: `
    <section class="auth-card">
      <p>{{ t('loading') }}</p>
    </section>
  `,
  styles: [
    `
      .auth-card {
        max-width: 28rem;
        margin: 2rem auto;
        text-align: center;
      }
    `,
  ],
})
export class OauthCallbackComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly cart = inject(CartService);
  private readonly locale = inject(LocaleService);
  private readonly platformId = inject(PLATFORM_ID);

  ngOnInit(): void {
    // The code is single-use: only the browser may redeem it (never an SSR render of this route).
    if (!isPlatformBrowser(this.platformId)) return;

    const code = this.route.snapshot.queryParamMap.get('code');
    if (!code) {
      this.router.navigate(['/auth/login'], { queryParams: { error: 'google' } });
      return;
    }

    this.auth.exchangeExternalCode(code).subscribe({
      next: () => {
        this.cart.load().subscribe();
        const target = this.auth.takeGoogleReturnUrl() ?? '/account';
        this.auth.loadProfile().subscribe({
          next: () => this.router.navigateByUrl(target),
          error: () => this.router.navigateByUrl(target),
        });
      },
      error: () => this.router.navigate(['/auth/login'], { queryParams: { error: 'google' } }),
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
