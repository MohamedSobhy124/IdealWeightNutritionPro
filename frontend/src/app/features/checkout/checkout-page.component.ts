import { Location, NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { CheckoutDraftService, cartContents } from '../../core/services/checkout-draft.service';
import { CheckoutService } from '../../core/services/checkout.service';
import { LocaleService } from '../../core/services/locale.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { cartPriceChange } from '../../core/utils/cart-price-change';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { paymentMethodLabelKey, paymentUnavailableReasonKey } from '../../core/i18n/payment-labels';
import {
  City,
  RemoteArea,
  ShippingQuoteResponse,
  PaymentMethodOption,
  CreateOrderResponse,
} from '../../core/models/checkout.models';
import { GeideaCancelledError, GeideaUnavailableError, startGeideaPayment } from '../../core/utils/geidea-checkout';
import { apiErrorMessage } from '../../core/utils/api-error';
import { OTP_RESEND_SECONDS, apiRetryAfterSeconds, createResendCooldown } from '../../core/utils/resend-cooldown';

import { CartItem, CartResponse } from '../../core/models/cart.models';
import { UiEmptyStateComponent, UiFormFieldComponent, UiOtpInputComponent, UiPageHeaderComponent, UiSheetSelectComponent, UiSkeletonComponent } from '../../shared/ui';

const EMAIL_PATTERN = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;

/** The step in the address, so the browser's Back button goes to the step before. */
const STEP_NAMES = ['contact', 'delivery', 'payment', 'review'];
const REVIEW_STEP = STEP_NAMES.length - 1;

/** A confirmed email stays confirmed for 30 minutes on the server. */
const VERIFIED_FOR_MS = 25 * 60_000;

/** The second click of a double click on "Continue" must not land on "Place order". */
const DOUBLE_CLICK_MS = 600;

/** Checkout-only copy that has no shared key in ui-text.ts. */
const COPY = {
  secureCheckout: { en: 'Secure checkout', ar: 'دفع آمن ومشفّر' },
  stepOf: { en: 'Step {n} of {total}', ar: 'الخطوة {n} من {total}' },
  edit: { en: 'Edit', ar: 'تعديل' },
  showSummary: { en: 'Show order summary', ar: 'عرض ملخص الطلب' },
  hideSummary: { en: 'Hide order summary', ar: 'إخفاء ملخص الطلب' },
  weAccept: { en: 'We accept', ar: 'طرق الدفع المتاحة' },
  payDescCard: { en: 'Visa or Mastercard, processed securely', ar: 'فيزا أو ماستركارد بمعالجة آمنة' },
  payDescLater: { en: 'Split your total into interest-free payments', ar: 'قسّم المبلغ على دفعات بدون فوائد' },
  payDescOther: { en: 'Secure online payment', ar: 'دفع إلكتروني آمن' },
} as const;
type CopyKey = keyof typeof COPY;

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, FormsModule, NgTemplateOutlet, IwnCurrencyPipe, UiPageHeaderComponent, UiSkeletonComponent, UiEmptyStateComponent, UiFormFieldComponent, UiOtpInputComponent, UiSheetSelectComponent],
  templateUrl: './checkout-page.component.html',
  styleUrl: './checkout-page.component.css',
})
export class CheckoutPageComponent implements OnInit {
  private readonly checkout = inject(CheckoutService);
  private readonly cartService = inject(CartService);
  readonly catalogue = inject(CatalogueService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);
  private readonly draft = inject(CheckoutDraftService);
  readonly locale = inject(LocaleService);
  private readonly platformId = inject(PLATFORM_ID);

  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly otpBusy = signal(false);
  readonly resendCooldown = createResendCooldown();
  readonly error = signal<string | null>(null);
  readonly otpMessage = signal<string | null>(null);
  /** Email confirmed with a code (or the signed-in profile email). */
  private readonly codeVerifiedFor = signal<string | null>(null);
  /** Email with an earlier order: a plain guest order needs no code. */
  private readonly knownFor = signal<string | null>(null);
  /** Email that belongs to a registered account: offer sign-in or linking instead of a new account. */
  private readonly accountFor = signal<string | null>(null);
  readonly emailChecking = signal(false);
  private emailCheckTimer: ReturnType<typeof setTimeout> | null = null;
  private verifiedAt = 0;
  readonly cities = signal<City[]>([]);
  readonly remoteAreas = signal<RemoteArea[]>([]);
  readonly quote = signal<ShippingQuoteResponse | null>(null);
  readonly quoteLoading = signal(false);
  /** Why there is no delivery charge. The order cannot be placed without one. */
  readonly quoteError = signal<string | null>(null);
  /** Continue was pressed while the delivery charge was still being calculated. */
  readonly continueWhenQuoted = signal(false);
  private areasLoaded = false;
  /** Only the answer for the city and area chosen last counts. */
  private deliveryCall: Subscription | null = null;
  private paymentCall: Subscription | null = null;

  readonly paymentMethods = signal<PaymentMethodOption[]>([]);
  readonly paymentMethodsError = signal(false);
  readonly cartSubtotal = signal(0);
  readonly cartDiscount = signal(0);
  readonly cartTotal = signal(0);
  readonly cartEmpty = signal(false);

  name = '';
  email = '';
  phone = '';
  street = '';
  cityId: number | null = null;
  remoteAreaId: number | null = null;
  otp = '';
  paymentMethod = 'Geidea';
  /** The guest wants this order in their account: it is linked to the account they have, or one is created. */
  saveToAccount = false;
  readonly checkoutStep = signal(0);
  private stepOpenedAt = 0;
  /** Set when Continue is pressed on a step that is still incomplete. */
  private readonly attemptedStep = signal<number | null>(null);

  readonly checkoutSteps: { icon: string; labelKey: UiKey }[] = [
    { icon: 'person', labelKey: 'checkoutStepContact' },
    { icon: 'local_shipping', labelKey: 'checkoutStepDelivery' },
    { icon: 'credit_card', labelKey: 'checkoutStepPayment' },
    { icon: 'fact_check', labelKey: 'checkoutStepReview' },
  ];

  /* ---- View-only helpers (no checkout logic) ---------------------------- */
  /** Mobile order-summary disclosure. */
  readonly summaryOpen = signal(false);
  readonly cartItems = computed<CartItem[]>(() => this.cartService.cart()?.items ?? []);
  readonly appliedPromoCode = computed(() => this.cartService.cart()?.appliedPromo?.code ?? null);
  /** Fill of the stepper line, 0-100. */
  readonly stepProgress = computed(() => (this.checkoutStep() / (this.checkoutSteps.length - 1)) * 100);
  readonly stepCounter = computed(() =>
    this.c('stepOf')
      .replace('{n}', String(this.checkoutStep() + 1))
      .replace('{total}', String(this.checkoutSteps.length)),
  );
  /** Payment names shown as pills in the summary. */
  readonly paymentPills = computed(() => {
    this.locale.locale();
    const available = this.paymentMethods().filter((m) => m.available);
    if (available.length) return available.map((m) => this.paymentLabel(m));
    // Before methods load (no city yet), show the default card option.
    return [this.t('payCardGeidea')];
  });

  c(key: CopyKey): string {
    return this.locale.pick(COPY[key].en, COPY[key].ar);
  }

  itemTitle(item: CartItem): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  paymentDescription(methodId: string): string {
    switch (methodId) {
      case 'COD':
        return this.t('payOnInvoiceHint');
      case 'Geidea':
        return this.c('payDescCard');
      case 'Tamara':
      case 'Tabby':
        return this.c('payDescLater');
      default:
        return this.c('payDescOther');
    }
  }

  /** Jump back to an earlier step (stepper dots / review "Edit" links). Same effect as repeated Back. */
  goToStep(step: number): void {
    if (step >= this.checkoutStep() || step < 0) return;
    this.openStep(step);
  }

  readonly isAuthenticated = computed(() => this.auth.isAuthenticated());


  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  /** 0–100: how close the subtotal is to the free-delivery threshold. */
  readonly freeDeliveryProgress = computed(() => {
    const q = this.quote();
    const threshold = q?.freeDeliveryThreshold ?? 0;
    if (!q?.freeDeliveryAvailable || threshold <= 0) return 100;
    return Math.min(100, Math.max(0, Math.round((q.subtotal / threshold) * 100)));
  });

  readonly freeDeliveryRemainingText = computed(() =>
    this.t('freeDeliveryRemaining').replace(
      '{amount}',
      formatIwnCurrency(this.quote()?.amountRemainingForFreeDelivery ?? 0, this.locale),
    ),
  );

  readonly cityOptions = computed(() => {
    this.locale.locale();
    return [
      { value: null, label: this.t('selectCity') },
      ...this.cities().map((city) => ({ value: city.id, label: this.cityLabel(city) })),
    ];
  });

  readonly areaOptions = computed(() => {
    this.locale.locale();
    return [
      { value: null, label: this.t('selectArea') },
      ...this.remoteAreas().map((area) => ({ value: area.id, label: this.areaLabel(area) })),
    ];
  });

  cityLabel(city: City): string {
    const name = this.locale.pick(city.name, city.nameAr);
    return `${name} (${city.emirate})`;
  }

  areaLabel(area: RemoteArea): string {
    return this.locale.pick(area.name, area.nameAr);
  }

  paymentLabel(method: PaymentMethodOption): string {
    // The API offers COD to company accounts only, and they are invoiced.
    if (method.id === 'COD') return this.t('payOnInvoice');
    const key = paymentMethodLabelKey(method.id);
    return key ? this.t(key) : method.label;
  }

  paymentUnavailableReason(method: PaymentMethodOption): string {
    const code = method.unavailableReasonCode;
    if (code) {
      const key = paymentUnavailableReasonKey(code);
      if (key) {
        let text = this.t(key);
        if (code === 'min_amount' && method.minimumAmount != null) {
          text = text.replace('{amount}', String(Math.round(method.minimumAmount)));
        }
        return text;
      }
    }
    return method.unavailableReason ?? '';
  }

  orderTotal(): number {
    return this.quote()?.total ?? this.cartTotal();
  }

  totalLabel(): string {
    return this.t(this.quote() ? 'total' : 'totalBeforeDelivery');
  }

  /** In place of the delivery charge while there is none. */
  shippingPending(): string {
    if (this.quoteLoading()) return this.t('shippingCalculating');
    return this.t(this.quoteError() ? 'shippingNotCalculated' : 'shippingChooseCity');
  }

  paymentMethodIcon(methodId: string): string {
    switch (methodId) {
      case 'COD':
        return 'payments';
      case 'Geidea':
        return 'credit_card';
      case 'Tamara':
        return 'account_balance_wallet';
      case 'Tabby':
        return 'calendar_view_week';
      default:
        return 'payment';
    }
  }

  selectedPaymentLabel(): string {
    const method = this.paymentMethods().find((m) => m.id === this.paymentMethod);
    if (method) return this.paymentLabel(method);
    if (this.paymentMethod === 'Geidea') return this.t('payCardGeidea');
    return this.paymentMethod;
  }

  reviewCityName(): string {
    if (!this.cityId) return '';
    const city = this.cities().find((c) => c.id === this.cityId);
    return city ? this.cityLabel(city) : '';
  }

  reviewAreaName(): string {
    if (!this.remoteAreaId) return '';
    const area = this.remoteAreas().find((a) => a.id === this.remoteAreaId);
    return area ? this.areaLabel(area) : '';
  }

  ngOnInit(): void {
    if (!isPlatformBrowser(this.platformId)) return;

    const restored = this.restoreDraft();
    this.route.queryParamMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((params) => this.followAddress(params.get('step')));

    if (this.auth.isAuthenticated()) {
      this.auth.loadProfile().subscribe({
        next: (profile) => {
          if (restored?.account !== profile.email) {
            // Typed by a guest, or by someone else who used this tab.
            if (restored?.account) Object.assign(this, { phone: '', street: '' });
            this.name = profile.fullName ?? '';
            this.email = profile.email ?? '';
          }
          this.codeVerifiedFor.set(this.normalizedEmail());
        },
      });
    }

    this.cartService.load().subscribe({
      next: (cart) => {
        this.showCartTotals(cart);
        this.cartEmpty.set(cart.items.length === 0);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('cartLoadError'));
        this.loading.set(false);
      },
    });

    this.loadCities();
  }

  private loadCities(): void {
    this.quoteError.set(null);
    this.checkout.listCities().subscribe({
      next: (cities) => {
        this.cities.set(cities);
        if (this.cityId && !cities.some((city) => city.id === this.cityId)) this.cityId = null;
        this.loadAreas();
      },
      error: () => this.quoteError.set(this.t('couldNotLoadCities')),
    });
  }

  /** Remembers what was typed. Returns what this tab knew before. */
  private restoreDraft() {
    const draft = this.draft.load();
    // Typed while signed in, and nobody is signed in now.
    if (!draft || (draft.account && !this.auth.isAuthenticated())) return null;

    this.name = draft.name;
    this.email = draft.email;
    this.phone = draft.phone;
    this.street = draft.street;
    this.cityId = draft.cityId;
    this.remoteAreaId = draft.remoteAreaId;
    this.paymentMethod = draft.paymentMethod;
    this.saveToAccount = !!draft.saveToAccount;
    this.knownFor.set(draft.knownEmail);
    this.accountFor.set(draft.accountEmail);
    if (this.auth.isAuthenticated() || Date.now() - draft.verifiedAt < VERIFIED_FOR_MS) {
      this.codeVerifiedFor.set(draft.verifiedEmail);
      this.verifiedAt = draft.verifiedAt;
    }
    return draft;
  }

  saveDraft(): void {
    this.draft.save({
      account: this.auth.isAuthenticated() ? (this.auth.profile()?.email ?? null) : null,
      name: this.name,
      email: this.email,
      phone: this.phone,
      street: this.street,
      cityId: this.cityId,
      remoteAreaId: this.remoteAreaId,
      paymentMethod: this.paymentMethod,
      saveToAccount: this.saveToAccount,
      verifiedEmail: this.codeVerifiedFor(),
      verifiedAt: this.verifiedAt,
      knownEmail: this.knownFor(),
      accountEmail: this.accountFor(),
    });
  }

  /** Shows the step in the address, or the first one that still needs something. */
  private followAddress(name: string | null): void {
    const wanted = Math.max(0, STEP_NAMES.indexOf(name ?? ''));
    if (wanted === this.checkoutStep()) return;
    const firstOpen = STEP_NAMES.findIndex((_, step) => step < REVIEW_STEP && !this.stepFilled(step));
    const step = firstOpen < 0 ? wanted : Math.min(wanted, firstOpen);
    this.attemptedStep.set(null);
    this.stepOpenedAt = Date.now();
    this.checkoutStep.set(step);
    if (step !== wanted) this.writeStep(step, { replaceUrl: true });
  }

  private openStep(step: number): void {
    const from = this.checkoutStep();
    this.attemptedStep.set(null);
    this.continueWhenQuoted.set(false);
    if (step === from) return;
    this.stepOpenedAt = Date.now();
    this.checkoutStep.set(step);
    this.saveDraft();

    // Steps opened with "Continue" are in the browser history: go back to the one that is there.
    const behind = Number((this.location.getState() as { checkoutSteps?: number } | null)?.checkoutSteps ?? 0);
    if (step < from && behind >= from - step) {
      this.location.historyGo(step - from);
      return;
    }
    this.writeStep(step, { state: { checkoutSteps: step > from ? behind + step - from : 0 } });
  }

  private writeStep(step: number, extras: { replaceUrl?: boolean; state?: object }): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { step: step ? STEP_NAMES[step] : null },
      queryParamsHandling: 'merge',
      ...extras,
    });
  }

  priceChange(item: CartItem): string {
    return cartPriceChange(item, this.locale);
  }

  private showCartTotals(cart: CartResponse): void {
    this.cartSubtotal.set(cart.subtotal);
    this.cartDiscount.set(cart.discount ?? 0);
    this.cartTotal.set(cart.total ?? cart.subtotal);
  }

  /** After a refused order: show the prices, discount and total that count now. */
  private reloadTotals(): void {
    this.cartService.load().subscribe({ next: (cart) => this.showCartTotals(cart), error: () => undefined });
    this.refreshQuote();
  }

  onCityChange(cityId: number | null): void {
    this.cityId = cityId;
    this.remoteAreaId = null;
    this.remoteAreas.set([]);
    this.loadAreas();
    this.saveDraft();
  }

  onAreaChange(areaId: number | null): void {
    this.remoteAreaId = areaId;
    this.quote.set(null);
    this.refreshQuote();
    this.saveDraft();
  }

  private loadAreas(): void {
    this.deliveryCall?.unsubscribe();
    this.areasLoaded = false;
    this.quote.set(null);
    this.quoteError.set(null);
    this.quoteLoading.set(!!this.cityId);
    if (!this.cityId) return;

    this.deliveryCall = this.checkout.listRemoteAreas(this.cityId).subscribe({
      next: (areas) => {
        this.areasLoaded = true;
        this.quoteLoading.set(false);
        this.remoteAreas.set(areas);
        if (!areas.some((area) => area.id === this.remoteAreaId)) this.remoteAreaId = null;
        this.refreshQuote();
      },
      error: () => this.deliveryFailed(this.t('shippingFailed')),
    });
  }

  refreshQuote(): void {
    this.deliveryCall?.unsubscribe();
    this.quoteError.set(null);
    this.quoteLoading.set(false);
    if (!this.cityId) return;
    if (this.remoteAreas().length > 0 && !this.remoteAreaId) {
      this.continueWhenQuoted.set(false);
      return;
    }

    this.quoteLoading.set(true);
    this.deliveryCall = this.checkout
      .getShippingQuote({
        cityId: this.cityId,
        remoteAreaId: this.remoteAreaId ?? undefined,
      })
      .subscribe({
        next: (quote) => {
          this.quoteLoading.set(false);
          this.quote.set(quote);
          this.loadPaymentMethods(quote.total);
          if (this.continueWhenQuoted()) this.nextStep();
        },
        error: (err) =>
            this.deliveryFailed(err?.status === 400 ? apiErrorMessage(err, this.t('shippingFailed')) : this.t('shippingFailed')),
      });
  }

  private deliveryFailed(message: string): void {
    this.quoteLoading.set(false);
    this.continueWhenQuoted.set(false);
    this.quote.set(null);
    this.quoteError.set(message);
  }

  retryDelivery(): void {
    if (!this.cities().length) this.loadCities();
    else if (!this.areasLoaded) this.loadAreas();
    else this.refreshQuote();
  }

  retryPaymentMethods(): void {
    const quote = this.quote();
    if (quote) this.loadPaymentMethods(quote.total);
  }

  /** The method is one the API offered and is available for the current total. */
  isPaymentMethodSelectable(methodId: string): boolean {
    return this.paymentMethods().some((m) => m.id === methodId && m.available);
  }

  private loadPaymentMethods(total: number): void {
    this.paymentCall?.unsubscribe();
    this.paymentMethodsError.set(false);
    this.paymentCall = this.checkout.getPaymentMethods(total).subscribe({
      next: ({ methods }) => {
        this.paymentMethods.set(methods);
        if (!this.isPaymentMethodSelectable(this.paymentMethod)) {
          // Prefer card; otherwise the first usable method, or nothing if none is usable.
          const next = methods.find((m) => m.id === 'Geidea' && m.available) ?? methods.find((m) => m.available);
          this.paymentMethod = next?.id ?? '';
        }
      },
      error: () => {
        this.paymentMethods.set([]);
        this.paymentMethodsError.set(true);
      },
    });
  }

  /** Email edited: any earlier verification no longer applies; re-check for previous orders. */
  onEmailChange(value: string): void {
    this.email = value;
    if (this.isAuthenticated()) return;
    const normalized = this.normalizedEmail();
    if (normalized !== this.codeVerifiedFor() && normalized !== this.knownFor() && normalized !== this.accountFor()) {
      this.codeVerifiedFor.set(null);
      this.knownFor.set(null);
      this.accountFor.set(null);
      this.saveToAccount = false;
      this.otp = '';
      this.otpMessage.set(null);
    }
    if (this.emailCheckTimer) clearTimeout(this.emailCheckTimer);
    this.emailChecking.set(false);
    if (!this.emailValid() || normalized === this.codeVerifiedFor()) return;
    this.emailCheckTimer = setTimeout(() => this.checkEmailStatus(normalized), 500);
  }

  /** Whether the email needs a code, and (only once it was confirmed with one) whether it has an account. */
  private checkEmailStatus(normalized: string): void {
    this.emailChecking.set(true);
    this.checkout.emailStatus(normalized).subscribe({
      next: (res) => {
        if (normalized !== this.normalizedEmail()) return;
        this.emailChecking.set(false);
        this.knownFor.set(res.verificationRequired ? null : normalized);
        this.accountFor.set(res.accountExists ? normalized : null);
        this.saveDraft();
      },
      error: () => {
        if (normalized === this.normalizedEmail()) this.emailChecking.set(false);
      },
    });
  }

  private normalizedEmail(): string {
    return this.email.trim().toLowerCase();
  }

  sendOtp(): void {
    this.otpBusy.set(true);
    this.otpMessage.set(null);
    this.checkout.sendOtp(this.email).subscribe({
      next: (res) => {
        this.resendCooldown.start(OTP_RESEND_SECONDS);
        this.otpMessage.set(this.t('otpCodeSent'));
        this.otpBusy.set(false);
      },
      error: (err) => {
        const wait = apiRetryAfterSeconds(err);
        if (wait) this.resendCooldown.start(wait);
        this.otpMessage.set(apiErrorMessage(err, this.t('couldNotSendCode')));
        this.otpBusy.set(false);
      },
    });
  }

  verifyOtpCode(): void {
    this.otpBusy.set(true);
    const normalized = this.normalizedEmail();
    this.checkout.verifyOtp(this.email, this.otp).subscribe({
      next: (res) => {
        this.codeVerifiedFor.set(normalized);
        this.verifiedAt = Date.now();
        this.saveDraft();
        this.otpMessage.set(this.t('emailVerifiedSuccess'));
        this.otpBusy.set(false);
        this.checkEmailStatus(normalized);
      },
      error: (err) => {
        this.otpMessage.set(apiErrorMessage(err, this.t('invalidCode')));
        this.otpBusy.set(false);
      },
    });
  }

  canPlaceOrder(): boolean {
    return this.canProceedFromStep(0) && this.canProceedFromStep(1) && this.canProceedFromStep(2);
  }

  canProceedFromStep(step: number): boolean {
    if (!this.stepFilled(step)) return false;
    if (step === 1) return !!this.quote();
    return step !== 2 || this.isPaymentMethodSelectable(this.paymentMethod);
  }

  /** Everything on the step is filled in; the delivery charge and payment methods may still be loading. */
  private stepFilled(step: number): boolean {
    switch (step) {
      case 0:
        if (!this.name.trim() || !this.emailValid() || !this.phone.trim()) return false;
        return this.isAuthenticated() || this.emailCleared();
      case 1:
        if (!this.street.trim() || !this.cityId) return false;
        return this.remoteAreas().length === 0 || !!this.remoteAreaId;
      case 2:
        return !!this.paymentMethod;
      default:
        return true;
    }
  }

  nameError(): string | null {
    return this.attemptedStep() === 0 && !this.name.trim() ? this.t('fieldRequired') : null;
  }

  emailError(): string | null {
    if (this.attemptedStep() !== 0) return null;
    if (!this.email.trim()) return this.t('fieldRequired');
    return this.emailValid() ? null : this.t('invalidEmail');
  }

  phoneError(): string | null {
    return this.attemptedStep() === 0 && !this.phone.trim() ? this.t('fieldRequired') : null;
  }

  otpError(): string | null {
    if (this.attemptedStep() !== 0 || this.isAuthenticated() || this.emailCleared() || !this.emailValid()) return null;
    if (this.otp.trim()) return this.t('verifyCodeToContinue');
    return this.saveToAccount && this.emailKnown() ? this.t('verifyEmailToLink') : this.t('verifyEmailToContinue');
  }

  /** The current email was confirmed with a code (or is the signed-in user's). */
  emailVerified(): boolean {
    return this.codeVerifiedFor() === this.normalizedEmail();
  }

  /** The current email has ordered before. */
  emailKnown(): boolean {
    return this.knownFor() === this.normalizedEmail();
  }

  /** A registered account already uses the current email. Known only after a code confirmed the email. */
  accountExists(): boolean {
    return this.accountFor() === this.normalizedEmail();
  }

  /** Sign-in link for a registered email; login sends the user back to checkout. */
  readonly signInLink = ['/auth/login'];
  readonly signInQuery = { returnUrl: '/checkout' };

  /**
   * Guest email is usable: confirmed with a code, or it ordered before. Saving the order in an
   * account always needs the code, since that account may be someone else's.
   */
  emailCleared(): boolean {
    if (this.emailVerified()) return true;
    return this.emailKnown() && !this.saveToAccount;
  }

  streetError(): string | null {
    return this.attemptedStep() === 1 && !this.street.trim() ? this.t('fieldRequired') : null;
  }

  cityError(): string | null {
    return this.attemptedStep() === 1 && !this.cityId ? this.t('fieldRequired') : null;
  }

  areaError(): string | null {
    if (this.attemptedStep() !== 1 || this.remoteAreas().length === 0 || this.remoteAreaId) return null;
    return this.t('fieldRequired');
  }

  paymentError(): string | null {
    if (this.attemptedStep() !== 2 || this.canProceedFromStep(2)) return null;
    return this.t(this.paymentMethodsError() ? 'couldNotLoadPayments' : 'selectPayment');
  }

  nextStep(): void {
    const step = this.checkoutStep();
    if (!this.canProceedFromStep(step)) {
      this.attemptedStep.set(step);
      if (step === 1 && this.stepFilled(1)) {
        if (this.quoteError()) this.retryDelivery();
        this.continueWhenQuoted.set(this.quoteLoading());
      }
      return;
    }
    this.openStep(Math.min(step + 1, REVIEW_STEP));
  }

  prevStep(): void {
    this.openStep(Math.max(this.checkoutStep() - 1, 0));
  }

  /** "Continue", "Place order", or Enter in a field: Enter never skips a step. */
  onSubmit(): void {
    if (this.checkoutStep() < REVIEW_STEP) {
      const codeTyped = this.otp.trim().length === 6 && !this.isAuthenticated() && !this.emailCleared();
      if (this.checkoutStep() === 0 && codeTyped) {
        if (!this.otpBusy()) this.verifyOtpCode();
        return;
      }
      this.nextStep();
      return;
    }
    if (Date.now() - this.stepOpenedAt >= DOUBLE_CLICK_MS) this.submit();
  }

  private emailValid(): boolean {
    return EMAIL_PATTERN.test(this.email.trim());
  }

  submit(): void {
    if (this.submitting()) return;
    if (!this.canPlaceOrder() || !this.cityId) {
      const step = !this.canProceedFromStep(0) ? 0 : !this.canProceedFromStep(1) ? 1 : 2;
      this.openStep(step);
      this.attemptedStep.set(step);
      return;
    }

    const order = {
      name: this.name.trim(),
      email: this.email.trim(),
      phoneNumber: this.phone.trim(),
      streetAddress: this.street.trim(),
      cityId: this.cityId,
      remoteAreaId: this.remoteAreaId ?? undefined,
      paymentMethod: this.paymentMethod,
      otp: this.isAuthenticated() ? undefined : this.otp.trim() || undefined,
      // The server links the order when the email has an account, and creates one otherwise.
      createAccountForGuest: !this.isAuthenticated() && this.saveToAccount,
      linkToExistingAccount: !this.isAuthenticated() && this.saveToAccount,
      // The total the customer is agreeing to, before the cart is read again.
      expectedTotal: this.orderTotal(),
    };
    const lines = cartContents(this.cartItems());
    const { key, retry } = this.draft.attempt([order, lines]);

    this.submitting.set(true);
    this.error.set(null);
    this.cartService.load().subscribe({
      next: (cart) => {
        // An empty cart after a lost answer means the order was placed: ask the server for it.
        if (cart.items.length === 0 && !retry) {
          this.draft.endAttempt();
          this.error.set(this.t('cartEmpty'));
          this.submitting.set(false);
          return;
        }

        this.checkout.placeOrder({ ...order, checkoutKey: key }).subscribe({
          next: (placed) => this.handleOrderPlaced(placed, lines),
          error: (err) => {
            this.submitting.set(false);
            if (err instanceof HttpErrorResponse && err.status >= 400 && err.status < 500) {
              this.error.set(apiErrorMessage(err, this.t('couldNotPlaceOrder')));
              this.reloadTotals();
              return;
            }
            // No answer: the order may exist. Everything stays as it is, so the same order is sent again.
            this.error.set(this.t('orderAnswerLost'));
          },
        });
      },
      error: () => {
        this.error.set(this.t('cartLoadError'));
        this.submitting.set(false);
      },
    });
  }

  private handleOrderPlaced(order: CreateOrderResponse, cart: string): void {
    this.draft.endAttempt();
    this.draft.rememberPlaced({
      orderId: order.orderId,
      accountCreated: !!order.accountCreated,
      accountLinked: !!order.accountLinked,
      paymentKey: order.paymentKey,
      cart,
    });

    if (order.requiresPaymentAction && order.paymentMethod === 'Geidea' && order.paymentSessionId) {
      startGeideaPayment(order.paymentSessionId)
        .then(() => this.finalizeOnlineOrder(order))
        .catch((err: Error) => {
          // Popup could not open: use Geidea's hosted payment page instead.
          if (err instanceof GeideaUnavailableError && order.paymentRedirectUrl) {
            window.location.href = order.paymentRedirectUrl;
            return;
          }
          this.error.set(
            err instanceof GeideaCancelledError ? this.t('paymentNotCompleted') : err.message || this.t('paymentNotCompleted'),
          );
          this.submitting.set(false);
        });
      return;
    }

    if (order.requiresPaymentAction && order.paymentRedirectUrl) {
      window.location.href = order.paymentRedirectUrl;
      return;
    }

    this.openConfirmation(order);
  }

  private finalizeOnlineOrder(order: CreateOrderResponse): void {
    // The confirmation page says whether the payment arrived, and can check again.
    this.checkout.completePayment(order.orderId, order).subscribe({
      next: () => this.openConfirmation(order),
      error: () => this.openConfirmation(order),
    });
  }

  private openConfirmation(order: CreateOrderResponse): void {
    this.cartService.load().subscribe({ error: () => undefined });
    this.router.navigate(['/order/confirmation', order.orderId], {
      queryParams: order.accessToken ? { token: order.accessToken } : undefined,
    });
  }
}
