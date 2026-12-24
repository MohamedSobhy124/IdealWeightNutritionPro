import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../environments/environment';
import { AppComponent } from './app.component';
import { AuthService } from './core/services/auth.service';
import { CartService } from './core/services/cart.service';

describe('AppComponent', () => {
  beforeEach(async () => {
    // Idle-time loading would otherwise run after the test has been torn down.
    spyOn(window, 'requestIdleCallback');
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(AppComponent);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('emits site-wide Organization and WebSite structured data', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.componentInstance.ngOnInit();
    const types = Array.from(document.head.querySelectorAll('script[type="application/ld+json"]')).map(
      (node) => JSON.parse(node.textContent ?? '{}')['@type']
    );
    expect(types).toContain('Organization');
    expect(types).toContain('WebSite');
  });

  it('replaces the cart on screen when the shopper signs out', () => {
    const cartUrl = `${environment.apiBaseUrl}/cart`;
    const auth = TestBed.inject(AuthService);
    const cart = TestBed.inject(CartService);
    const http = TestBed.inject(HttpTestingController);
    auth.persistTokens({ userId: 'u1', accessToken: 'a', refreshToken: 'r', expiresAt: '2099-01-01T00:00:00Z' });
    cart.load().subscribe();
    http.expectOne(cartUrl).flush({ itemCount: 3, items: [] });
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    expect(cart.itemCount()).toBe(3);

    auth.clear();
    fixture.detectChanges();

    expect(cart.itemCount()).toBe(0);
    expect(http.match(cartUrl).length).toBeGreaterThan(0);
  });
});
