import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { OrderService } from '../../core/services/order.service';
import { LocaleService } from '../../core/services/locale.service';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { UiCardComponent, UiFormFieldComponent, UiPageHeaderComponent } from '../../shared/ui';

/**
 * Guest "track order": never shows order details. If the order id + email match, the API
 * re-sends the confirmation email with the secure order link; the page always shows the
 * same message so it can't be used to find out which orders exist.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [ReactiveFormsModule, UiPageHeaderComponent, UiCardComponent, UiFormFieldComponent],
  templateUrl: './order-tracking.component.html',
  styleUrl: './order-tracking.component.css',
})
export class OrderTrackingComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly orders = inject(OrderService);
  private readonly route = inject(ActivatedRoute);
  readonly locale = inject(LocaleService);

  readonly loading = signal(false);
  readonly attempted = signal(false);
  readonly error = signal<string | null>(null);
  readonly sent = signal(false);

  readonly form = this.fb.nonNullable.group({
    orderId: this.fb.control<number | null>(null, [Validators.required, Validators.min(1), Validators.pattern(/^\d+$/)]),
    email: ['', [Validators.required, Validators.email]],
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  ngOnInit(): void {
    // Legacy /Customer/Home/TrackOrder links forward orderId/email: prefill only.
    const query = this.route.snapshot.queryParamMap;
    const orderId = Number(query.get('orderId'));
    if (Number.isInteger(orderId) && orderId > 0) {
      this.form.controls.orderId.setValue(orderId);
    }
    const email = query.get('email')?.trim();
    if (email) {
      this.form.controls.email.setValue(email);
    }
  }

  orderIdError(): string | null {
    if (!this.attempted()) return null;
    const control = this.form.controls.orderId;
    if (control.hasError('required')) return this.t('fieldRequired');
    return control.invalid ? this.t('invalidOrder') : null;
  }

  emailError(): string | null {
    if (!this.attempted()) return null;
    const control = this.form.controls.email;
    if (control.hasError('required')) return this.t('fieldRequired');
    return control.hasError('email') ? this.t('invalidEmail') : null;
  }

  submit(): void {
    if (this.form.invalid) {
      this.attempted.set(true);
      return;
    }
    const { orderId, email } = this.form.getRawValue();
    if (orderId === null) return;
    this.attempted.set(false);
    this.loading.set(true);
    this.error.set(null);
    this.sent.set(false);

    this.orders.resendOrderLink({ orderId, email: email.trim() }).subscribe({
      next: () => {
        this.sent.set(true);
        this.loading.set(false);
      },
      error: (err: { status?: number }) => {
        if (err?.status === 429) {
          this.error.set(this.t('tooManyRequests'));
        } else if (err?.status === 400) {
          this.error.set(this.t('trackOrderCheck'));
        } else if (!err?.status || err.status >= 500) {
          // Nothing was sent, whichever order it was.
          this.error.set(this.t('orderLinkNotSent'));
        } else {
          // Same answer as success: never reveal whether the order exists.
          this.sent.set(true);
        }
        this.loading.set(false);
      },
    });
  }
}
