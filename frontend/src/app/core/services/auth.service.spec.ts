import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { authInterceptor } from '../interceptors/auth.interceptor';
import { AuthService, REFRESH_LOCK } from './auth.service';

const API = environment.apiBaseUrl;
const HOUR = 3_600_000;

function store(refreshToken: string, expiresInMs: number): void {
  localStorage.setItem('iwn_access_token', `access-${refreshToken}`);
  localStorage.setItem('iwn_refresh_token', refreshToken);
  localStorage.setItem('iwn_expires_at', new Date(Date.now() + expiresInMs).toISOString());
}

const tokens = (refreshToken: string) => ({
  userId: 'u1',
  accessToken: `access-${refreshToken}`,
  refreshToken,
  expiresAt: new Date(Date.now() + HOUR).toISOString(),
});

describe('AuthService sessions', () => {
  let http: HttpTestingController;

  function start(): AuthService {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', children: [] }]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    const auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
    return auth;
  }

  /** Renewals go through a browser lock, so requests appear a moment later. */
  async function next(path: string): Promise<TestRequest> {
    for (let i = 0; i < 50; i++) {
      const found = http.match(`${API}${path}`);
      if (found.length) {
        expect(found.length).withContext(`requests to ${path}`).toBe(1);
        return found[0];
      }
      await moment();
    }
    throw new Error(`No request to ${path}`);
  }

  const moment = () => new Promise((resolve) => setTimeout(resolve, 10));

  /** Waits for the renewal's turn at the lock to be over, however busy the computer is. */
  const settle = async () => {
    await moment();
    await navigator.locks.request(REFRESH_LOCK, () => undefined);
    await moment();
  };

  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('renews an expired session on page load instead of signing out', async () => {
    store('r1', -HOUR);
    const auth = start();

    const renewal = await next('/auth/refresh');
    expect(renewal.request.body).toEqual({ refreshToken: 'r1' });
    renewal.flush(tokens('r2'));
    await settle();

    expect(auth.isAuthenticated()).toBeTrue();
    expect(localStorage.getItem('iwn_refresh_token')).toBe('r2');
  });

  it('holds other requests until the session is renewed', async () => {
    store('r1', -HOUR);
    start();
    TestBed.inject(HttpClient).get(`${API}/cart`).subscribe();

    const renewal = await next('/auth/refresh');
    http.expectNone(`${API}/cart`);
    renewal.flush(tokens('r2'));

    const cart = await next('/cart');
    expect(cart.request.headers.get('Authorization')).toBe('Bearer access-r2');
  });

  [0, 429, 500, 503].forEach((status) =>
    it(`stays signed in when renewal fails with ${status || 'no connection'}`, async () => {
      store('r1', -HOUR);
      const auth = start();
      const renewal = await next('/auth/refresh');
      if (status) renewal.flush(null, { status, statusText: 'x' });
      else renewal.error(new ProgressEvent('error'));
      await settle();

      expect(auth.isAuthenticated()).toBeTrue();
      expect(localStorage.getItem('iwn_refresh_token')).toBe('r1');
    }),
  );

  it('signs out when the server refuses the session', async () => {
    store('r1', -HOUR);
    const auth = start();
    (await next('/auth/refresh')).flush(null, { status: 401, statusText: 'x' });
    await settle();

    expect(auth.isAuthenticated()).toBeFalse();
    expect(localStorage.getItem('iwn_refresh_token')).toBeNull();
  });

  it('uses the tokens another tab already renewed', async () => {
    store('r1', -HOUR);
    const auth = start();
    store('r2', HOUR); // Written by the other tab before this one gets its turn.
    await settle();

    http.expectNone(`${API}/auth/refresh`);
    expect(auth.refreshToken()).toBe('r2');
  });

  it('does not come back to life when logout overtakes a renewal', async () => {
    store('r1', -HOUR);
    const auth = start();
    const renewal = await next('/auth/refresh');
    auth.logout();
    expect((await next('/auth/logout')).request.body).toEqual({ refreshToken: 'r1' });
    renewal.flush(tokens('r2'));
    await settle();

    expect(auth.isAuthenticated()).toBeFalse();
    expect(localStorage.getItem('iwn_refresh_token')).toBeNull();
  });

  it('tells the server which session to keep on a password change', async () => {
    store('r1', HOUR);
    start().changePassword({ currentPassword: 'a', newPassword: 'b' }).subscribe();

    const request = await next('/auth/change-password');
    expect(request.request.body).toEqual({ currentPassword: 'a', newPassword: 'b', refreshToken: 'r1' });
  });

  it('keeps the secret of a Google sign-in in this browser and sends it once', async () => {
    sessionStorage.clear();
    const auth = start();
    const opened = spyOn(auth as unknown as { openPage(url: string): void }, 'openPage');
    await auth.loginWithGoogle();
    const verifier = sessionStorage.getItem('iwn.google.verifier')!;
    const url = new URL(opened.calls.mostRecent().args[0], location.origin);
    expect(url.pathname).toContain('/auth/external/google');
    const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier));
    const expected = btoa(String.fromCharCode(...new Uint8Array(digest))).replace(/\+/g, '-').replace(/\//g, '_').replace('=', '');
    expect(url.searchParams.get('challenge')).toBe(expected);
    expect(url.href).not.toContain(verifier);

    auth.exchangeExternalCode('c').subscribe();
    expect((await next('/auth/external/exchange')).request.body).toEqual({ code: 'c', verifier });
    expect(sessionStorage.getItem('iwn.google.verifier')).toBeNull();
  });
});
