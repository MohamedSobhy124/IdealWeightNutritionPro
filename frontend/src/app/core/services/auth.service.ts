import { isPlatformBrowser } from '@angular/common';
import { DestroyRef, Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, defer, firstValueFrom, from, of, throwError } from 'rxjs';
import { catchError, finalize, map, shareReplay, tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { UI } from '../i18n/ui-text';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { safeReturnUrl } from '../utils/return-url';
import { CheckoutDraftService } from './checkout-draft.service';
import { LocaleService } from './locale.service';
import {
  AuthTokenResponse,
  ForgotPasswordRequest,
  LoginRequest,
  MessageResponse,
  PersonalDataExportResponse,
  RegisterRequest,
  ResetPasswordRequest,
  ChangePasswordRequest,
  UserProfile,
} from '../models/auth.models';

const ACCESS_TOKEN_KEY = 'iwn_access_token';
const REFRESH_TOKEN_KEY = 'iwn_refresh_token';
const EXPIRES_AT_KEY = 'iwn_expires_at';
/** Kept while the customer is at Google. */
const GOOGLE_VERIFIER_KEY = 'iwn.google.verifier';
const GOOGLE_RETURN_KEY = 'iwn.google.return';

/** Refresh this long before the access token expires so requests never race the deadline. */
const REFRESH_LEAD_MS = 60_000;
/** Wait before trying again after a renewal the server never answered (offline, restarting, busy). */
const REFRESH_RETRY_MS = 30_000;
/** One tab renews at a time: they share the refresh token, and the server accepts each one once. */
export const REFRESH_LOCK = 'iwn-refresh';
/** setTimeout overflows past ~24.8 days; re-check at least this often. */
const MAX_TIMER_MS = 2_147_000_000;
/** Routes that cannot be shown signed out; an expired session on them goes back to login. */
const PROTECTED_PREFIXES = ['/account', '/admin', '/wishlist'];

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly toast = inject(UiToastService);
  private readonly locale = inject(LocaleService);
  private readonly checkoutDraft = inject(CheckoutDraftService);
  private readonly baseUrl = environment.apiBaseUrl;
  private readonly authHttpOptions = { withCredentials: true };

  private readonly accessTokenSignal = signal<string | null>(this.read(ACCESS_TOKEN_KEY));
  private readonly refreshTokenSignal = signal<string | null>(this.read(REFRESH_TOKEN_KEY));
  private readonly expiresAtSignal = signal<number | null>(this.readExpiry());
  private readonly profileSignal = signal<UserProfile | null>(null);

  private refreshInFlight$: Observable<void> | null = null;
  private expiryTimer: ReturnType<typeof setTimeout> | null = null;

  readonly accessToken = computed(() => this.accessTokenSignal());
  readonly refreshToken = computed(() => this.refreshTokenSignal());
  readonly profile = computed(() => this.profileSignal());
  /** Signed in = an access token still in date, or a refresh token that can mint a new one. */
  readonly isAuthenticated = computed(() => {
    if (!this.accessTokenSignal()) return false;
    if (this.refreshTokenSignal()) return true;
    const expiresAt = this.expiresAtSignal();
    return expiresAt === null || expiresAt > Date.now();
  });

  constructor() {
    if (!isPlatformBrowser(this.platformId)) return;

    this.restoreSession();

    const onStorage = (event: StorageEvent) => this.onStorage(event);
    const onVisible = () => {
      if (document.visibilityState === 'visible') this.checkExpiry();
    };
    window.addEventListener('storage', onStorage);
    document.addEventListener('visibilitychange', onVisible);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('storage', onStorage);
      document.removeEventListener('visibilitychange', onVisible);
      this.clearTimer();
    });
  }

  login(request: LoginRequest) {
    return this.http
      .post<AuthTokenResponse>(`${this.baseUrl}/auth/login`, request, this.authHttpOptions)
      .pipe(
        tap((tokens) => {
          this.persistTokens(tokens);
          this.toast.success(this.locale.pick(UI.welcomeBackToast.en, UI.welcomeBackToast.ar));
        }),
      );
  }

  register(request: RegisterRequest) {
    return this.http
      .post<AuthTokenResponse>(`${this.baseUrl}/auth/register`, request, this.authHttpOptions)
      .pipe(
        tap((tokens) => {
          this.persistTokens(tokens);
          this.toast.success(this.locale.pick(UI.accountCreatedToast.en, UI.accountCreatedToast.ar));
        }),
      );
  }

  sendRegistrationOtp(email: string) {
    return this.http.post<MessageResponse>(`${this.baseUrl}/auth/register/send-otp`, { email });
  }

  verifyRegistrationOtp(email: string, otp: string) {
    return this.http.post<MessageResponse>(`${this.baseUrl}/auth/register/verify-otp`, { email, otp });
  }

  /** Trade the one-time code from the Google callback redirect for tokens (tokens never travel in the URL). */
  /** Only the browser that started the sign-in holds the verifier, so a code from elsewhere is useless here. */
  exchangeExternalCode(code: string) {
    const verifier = sessionStorage.getItem(GOOGLE_VERIFIER_KEY) ?? undefined;
    sessionStorage.removeItem(GOOGLE_VERIFIER_KEY);
    return this.http
      .post<AuthTokenResponse>(`${this.baseUrl}/auth/external/exchange`, { code, verifier }, this.authHttpOptions)
      .pipe(tap((tokens) => this.persistTokens(tokens)));
  }

  /** The access token is out of date but can be renewed: requests should wait for the new one. */
  needsRenewal(): boolean {
    const expiresAt = this.expiresAtSignal();
    return !!this.refreshTokenSignal() && expiresAt !== null && expiresAt <= Date.now();
  }

  /**
   * Rotate the refresh token. Concurrent callers share one request: the server revokes the old
   * refresh token on use, so a second parallel refresh would fail and sign the user out.
   */
  refresh(): Observable<void> {
    const refreshToken = this.refreshTokenSignal();
    if (!refreshToken) {
      return throwError(() => new Error('No refresh token'));
    }
    if (!this.refreshInFlight$) {
      this.refreshInFlight$ = this.oneTabAtATime(() => this.rotate(refreshToken)).pipe(
        finalize(() => (this.refreshInFlight$ = null)),
        shareReplay({ bufferSize: 1, refCount: false }),
      );
    }
    return this.refreshInFlight$;
  }

  private rotate(refreshToken: string): Observable<void> {
    if (this.adoptOtherTabsTokens(refreshToken)) return of(undefined);
    return this.http.post<AuthTokenResponse>(`${this.baseUrl}/auth/refresh`, { refreshToken }).pipe(
      map((tokens) => {
        // Signed out while the request was on its way: don't bring the session back.
        if (this.refreshTokenSignal() === refreshToken) this.persistTokens(tokens, false);
      }),
      catchError((error) =>
        this.adoptOtherTabsTokens(refreshToken) ? of(undefined) : throwError(() => error),
      ),
    );
  }

  /** Another tab may have renewed first: use its tokens instead of asking again or signing out. */
  private adoptOtherTabsTokens(refreshToken: string): boolean {
    const stored = this.read(REFRESH_TOKEN_KEY);
    if (!stored || stored === refreshToken) return false;
    this.syncFromStorage();
    return true;
  }

  private oneTabAtATime(work: () => Observable<void>): Observable<void> {
    const locks = isPlatformBrowser(this.platformId) ? navigator.locks : undefined;
    return defer(() =>
      locks ? from(locks.request(REFRESH_LOCK, () => firstValueFrom(work())) as Promise<void>) : work(),
    );
  }

  /** Only the server's own "no" ends the session. Anything else is a connection problem: try again soon. */
  handleRefreshError(error: unknown): void {
    const status = error instanceof HttpErrorResponse ? error.status : null;
    if (status === null || status === 400 || status === 401) {
      this.expireSession();
      return;
    }
    this.scheduleCheckIn(REFRESH_RETRY_MS);
  }

  loadProfile() {
    return this.http.get<UserProfile>(`${this.baseUrl}/auth/me`).pipe(
      tap((profile) => this.profileSignal.set(profile))
    );
  }

  forgotPassword(request: ForgotPasswordRequest) {
    return this.http.post<MessageResponse>(`${this.baseUrl}/auth/forgot-password`, request);
  }

  resetPassword(request: ResetPasswordRequest) {
    return this.http.post<MessageResponse>(`${this.baseUrl}/auth/reset-password`, request);
  }

  changePassword(request: ChangePasswordRequest) {
    // The refresh token tells the server which session is this one; it ends all the others.
    const body = { ...request, refreshToken: this.refreshTokenSignal() };
    return this.http.post<MessageResponse>(`${this.baseUrl}/auth/change-password`, body, this.authHttpOptions);
  }

  exportPersonalData() {
    return this.http.get<PersonalDataExportResponse>(`${this.baseUrl}/auth/personal-data`, this.authHttpOptions);
  }

  deletePersonalData() {
    return this.http.delete<MessageResponse>(`${this.baseUrl}/auth/personal-data`, this.authHttpOptions);
  }

  logout() {
    const refreshToken = this.refreshTokenSignal();
    if (refreshToken) {
      this.http.post(`${this.baseUrl}/auth/logout`, { refreshToken }).subscribe({ error: () => undefined });
    }
    this.clear();
    this.checkoutDraft.clear();
    this.toast.info(this.locale.pick(UI.signedOutToast.en, UI.signedOutToast.ar), { duration: 3000 });
    this.router.navigate(['/auth/login']);
  }

  /** The session can no longer be renewed: drop it, tell the user, and leave pages that need sign-in. */
  expireSession(): void {
    if (!this.accessTokenSignal() && !this.refreshTokenSignal()) return;
    this.clear();
    this.toast.warning(this.locale.pick(UI.sessionExpired.en, UI.sessionExpired.ar));
    this.leaveProtectedRoute();
  }

  persistTokens(tokens: AuthTokenResponse, loadProfile = true): void {
    this.accessTokenSignal.set(tokens.accessToken);
    this.refreshTokenSignal.set(tokens.refreshToken);
    this.expiresAtSignal.set(this.parseExpiry(tokens.expiresAt, tokens.accessToken));
    if (isPlatformBrowser(this.platformId)) {
      localStorage.setItem(ACCESS_TOKEN_KEY, tokens.accessToken);
      localStorage.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken);
      localStorage.setItem(EXPIRES_AT_KEY, tokens.expiresAt);
    }
    this.scheduleExpiryCheck();
    if (loadProfile || !this.profileSignal()) {
      this.loadProfile().subscribe({ error: () => undefined });
    }
  }

  /** @param returnUrl the page to open after signing in; Google only knows our callback page. */
  async loginWithGoogle(returnUrl: string | null = null): Promise<void> {
    if (!isPlatformBrowser(this.platformId)) return;
    if (returnUrl) sessionStorage.setItem(GOOGLE_RETURN_KEY, returnUrl);
    else sessionStorage.removeItem(GOOGLE_RETURN_KEY);
    const verifier = base64Url(crypto.getRandomValues(new Uint8Array(32)));
    sessionStorage.setItem(GOOGLE_VERIFIER_KEY, verifier);
    const challenge = base64Url(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier)));
    const query = new URLSearchParams({ returnUrl: `${window.location.origin}/auth/oauth-callback`, challenge });
    this.openPage(`${environment.apiBaseUrl}/auth/external/google?${query}`);
  }

  /** The page the customer was on before going to Google, once. */
  takeGoogleReturnUrl(): string | null {
    if (!isPlatformBrowser(this.platformId)) return null;
    const target = sessionStorage.getItem(GOOGLE_RETURN_KEY);
    sessionStorage.removeItem(GOOGLE_RETURN_KEY);
    return safeReturnUrl(target);
  }

  /** Leaves the shop. Separate so a test can watch it. */
  protected openPage(url: string): void {
    window.location.href = url;
  }

  clear(): void {
    this.clearTimer();
    this.accessTokenSignal.set(null);
    this.refreshTokenSignal.set(null);
    this.expiresAtSignal.set(null);
    this.profileSignal.set(null);
    if (isPlatformBrowser(this.platformId)) {
      localStorage.removeItem(ACCESS_TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      localStorage.removeItem(EXPIRES_AT_KEY);
    }
  }

  /** On page load: drop a dead session at once so the header never shows a stale signed-in state. */
  private restoreSession(): void {
    if (!this.accessTokenSignal()) {
      if (this.refreshTokenSignal()) this.clear();
      return;
    }
    // After the constructor: the HTTP interceptor needs this service, which does not exist until then.
    queueMicrotask(() => this.checkExpiry());
  }

  /** Refresh if the access token is (nearly) expired; otherwise wait until it will be. */
  private checkExpiry(): void {
    if (!this.accessTokenSignal()) return;
    const expiresAt = this.expiresAtSignal();
    if (expiresAt === null) return;

    const remaining = expiresAt - Date.now();
    if (!this.refreshTokenSignal()) {
      if (remaining <= 0) {
        this.expireSession();
      } else {
        this.scheduleExpiryCheck();
      }
      return;
    }
    if (remaining > REFRESH_LEAD_MS) {
      this.scheduleExpiryCheck();
      return;
    }
    this.refresh().subscribe({ error: (error) => this.handleRefreshError(error) });
  }

  private scheduleExpiryCheck(): void {
    this.clearTimer();
    const expiresAt = this.expiresAtSignal();
    if (expiresAt === null) return;
    const lead = this.refreshTokenSignal() ? REFRESH_LEAD_MS : 0;
    this.scheduleCheckIn(Math.min(Math.max(expiresAt - lead - Date.now(), 0), MAX_TIMER_MS));
  }

  private scheduleCheckIn(delay: number): void {
    this.clearTimer();
    if (!isPlatformBrowser(this.platformId)) return;
    this.expiryTimer = setTimeout(() => {
      this.expiryTimer = null;
      this.checkExpiry();
    }, delay);
  }

  private clearTimer(): void {
    if (this.expiryTimer !== null) {
      clearTimeout(this.expiryTimer);
      this.expiryTimer = null;
    }
  }

  /** Keep tabs in step: a login, refresh or logout in one tab applies to all of them. */
  private onStorage(event: StorageEvent): void {
    if (event.key !== null && event.key !== ACCESS_TOKEN_KEY && event.key !== REFRESH_TOKEN_KEY) return;
    const wasSignedIn = !!this.accessTokenSignal();
    this.syncFromStorage();
    if (wasSignedIn && !this.accessTokenSignal()) {
      this.leaveProtectedRoute();
    }
  }

  private syncFromStorage(): void {
    const access = this.read(ACCESS_TOKEN_KEY);
    if (!access) {
      this.clearTimer();
      this.accessTokenSignal.set(null);
      this.refreshTokenSignal.set(null);
      this.expiresAtSignal.set(null);
      this.profileSignal.set(null);
      return;
    }
    const wasSignedOut = !this.accessTokenSignal();
    this.accessTokenSignal.set(access);
    this.refreshTokenSignal.set(this.read(REFRESH_TOKEN_KEY));
    this.expiresAtSignal.set(this.readExpiry());
    this.scheduleExpiryCheck();
    if (wasSignedOut || !this.profileSignal()) {
      this.loadProfile().subscribe({ error: () => undefined });
    }
  }

  private leaveProtectedRoute(): void {
    const url = this.router.url;
    const path = url.split(/[?#]/)[0];
    if (PROTECTED_PREFIXES.some((prefix) => path === prefix || path.startsWith(`${prefix}/`))) {
      this.router.navigate(['/auth/login'], { queryParams: { returnUrl: url } });
    }
  }

  private readExpiry(): number | null {
    return this.parseExpiry(this.read(EXPIRES_AT_KEY), this.read(ACCESS_TOKEN_KEY));
  }

  /** Prefer the JWT exp claim (timezone-proof); fall back to the server's expiresAt. */
  private parseExpiry(expiresAt: string | null, accessToken: string | null): number | null {
    if (accessToken) {
      try {
        const payload = accessToken.split('.')[1];
        const json = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/')));
        if (typeof json.exp === 'number') return json.exp * 1000;
      } catch {
        // Not a readable JWT; use expiresAt below.
      }
    }
    if (expiresAt) {
      const parsed = Date.parse(expiresAt);
      if (!Number.isNaN(parsed)) return parsed;
    }
    return null;
  }

  private read(key: string): string | null {
    if (!isPlatformBrowser(this.platformId)) {
      return null;
    }
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }
}

function base64Url(bytes: ArrayBuffer | Uint8Array): string {
  return btoa(String.fromCharCode(...new Uint8Array(bytes))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}
