import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { LocaleService } from '../../core/services/locale.service';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { UiFormFieldComponent, UiOtpInputComponent, UiPasswordFieldComponent } from '../../shared/ui';
import { AUTH_COPY, AuthCopyKey, authBenefits } from './login.component';
import { OTP_RESEND_SECONDS, apiRetryAfterSeconds, createResendCooldown } from '../../core/utils/resend-cooldown';
import { apiErrorMessage } from '../../core/utils/api-error';
import { safeReturnUrl } from '../../core/utils/return-url';

/** The same rules as the API, so the form never sends a password that will be refused. */
const PASSWORD_RULES = /^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9]).{8,}$/;

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [ReactiveFormsModule, FormsModule, RouterLink, UiFormFieldComponent, UiPasswordFieldComponent, UiOtpInputComponent],
  templateUrl: './register.component.html',
  styleUrls: ['./login.component.css', './register.component.css'],
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  readonly auth = inject(AuthService);
  private readonly cart = inject(CartService);
  private readonly router = inject(Router);
  readonly locale = inject(LocaleService);

  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly otpBusy = signal(false);
  readonly resendCooldown = createResendCooldown();
  readonly otpMessage = signal<string | null>(null);
  readonly emailVerified = signal(false);
  readonly attempted = signal(false);
  /** The address the last code was sent to. */
  private codeFor: string | null = null;

  otp = '';

  readonly form = this.fb.nonNullable.group({
    fullName: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    phone: [''],
    password: ['', [Validators.required, Validators.pattern(PASSWORD_RULES)]],
  });

  /** Where to land afterwards, when not on the account page. */
  readonly returnUrl = safeReturnUrl(inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl'));

  constructor() {
    // A code proves one address only.
    this.form.controls.email.valueChanges.pipe(takeUntilDestroyed()).subscribe((email) => {
      if (email.trim() === this.codeFor) return;
      this.codeFor = null;
      this.emailVerified.set(false);
      this.otpMessage.set(null);
      this.otp = '';
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  /* View-only helpers for the redesigned layout. */
  readonly stars = [1, 2, 3, 4, 5];
  readonly benefits = authBenefits(
    (k) => this.t(k),
    (k) => this.c(k),
  );

  c(key: AuthCopyKey): string {
    return this.locale.pick(AUTH_COPY[key].en, AUTH_COPY[key].ar);
  }

  sendOtp(): void {
    const email = this.form.controls.email.value.trim();
    if (!email) return;

    this.otpBusy.set(true);
    this.otpMessage.set(null);
    this.emailVerified.set(false);

    this.auth.sendRegistrationOtp(email).subscribe({
      next: () => {
        this.codeFor = email;
        this.resendCooldown.start(OTP_RESEND_SECONDS);
        this.otpMessage.set(this.t('otpCodeSent'));
        this.otpBusy.set(false);
      },
      error: (err) => {
        const wait = apiRetryAfterSeconds(err);
        if (wait) this.resendCooldown.start(wait);
        this.otpMessage.set(apiErrorMessage(err, this.t('registrationFailed')));
        this.otpBusy.set(false);
      },
    });
  }

  verifyOtpCode(): void {
    const email = this.form.controls.email.value.trim();
    if (!email || !this.otp.trim()) return;

    this.otpBusy.set(true);
    this.otpMessage.set(null);

    this.auth.verifyRegistrationOtp(email, this.otp.trim()).subscribe({
      next: () => {
        if (this.codeFor !== email) {
          this.otpBusy.set(false);
          return;
        }
        this.emailVerified.set(true);
        this.otpMessage.set(this.t('emailVerifiedSuccess'));
        this.otpBusy.set(false);
      },
      error: (err) => {
        this.emailVerified.set(false);
        this.otpMessage.set(apiErrorMessage(err, this.t('registrationFailed')));
        this.otpBusy.set(false);
      },
    });
  }

  nameError(): string | null {
    return this.attempted() && this.form.controls.fullName.invalid ? this.t('fieldRequired') : null;
  }

  emailError(): string | null {
    const control = this.form.controls.email;
    if (!this.attempted() || control.valid) return null;
    return this.t(control.hasError('required') ? 'fieldRequired' : 'invalidEmail');
  }

  passwordError(): string | null {
    const control = this.form.controls.password;
    if (!this.attempted() || control.valid) return null;
    return this.t(control.hasError('required') ? 'fieldRequired' : 'passwordTooWeak');
  }

  submit(): void {
    this.attempted.set(true);
    this.error.set(null);
    if (this.form.invalid) return;
    if (!this.emailVerified()) {
      this.error.set(this.t('verifyEmailFirst'));
      return;
    }

    this.loading.set(true);
    this.error.set(null);

    const { fullName, email, phone, password } = this.form.getRawValue();
    this.auth
      .register({ fullName, email, password, phone: phone || undefined })
      .subscribe({
        next: () => {
          this.cart.load().subscribe();
          this.router.navigateByUrl(this.returnUrl ?? '/account');
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err, this.t('registrationFailed')));
          this.loading.set(false);
        },
        complete: () => this.loading.set(false),
      });
  }
}
