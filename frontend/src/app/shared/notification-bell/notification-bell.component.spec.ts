import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { NotificationHubService } from '../../core/services/notification-hub.service';
import { NotificationBellComponent } from './notification-bell.component';

describe('Notification bell', () => {
  afterEach(() => TestBed.inject(LocaleService).setLocale('ar'));

  /** Opens the list and answers with one notification. */
  async function open(locale: 'ar' | 'en'): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { isAuthenticated: () => true, accessToken: () => 'x', profile: () => null } },
        { provide: NotificationHubService, useValue: { connect: () => undefined, disconnect: () => undefined, received$: NEVER } },
      ],
    });
    TestBed.inject(LocaleService).setLocale(locale);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(NotificationBellComponent);
    fixture.detectChanges();
    fixture.componentInstance.toggle();
    http.match((r) => r.url.endsWith('/count')).forEach((r) => r.flush({ count: 1 }));
    http.expectOne((r) => r.url.endsWith('/unread')).flush([
      { id: 1, title: 'Order Delivered', message: 'Your order #12 has been delivered.', type: 'Order', createdAt: '2026-01-01T10:00:00' },
    ]);
    fixture.detectChanges();
    const list: HTMLElement = fixture.nativeElement;
    if (locale === 'ar') expect(list.textContent).withContext('while the Arabic is on its way').not.toContain('Order Delivered');
    for (let i = 0; i < 100 && fixture.componentInstance.waitsForArabic(); i++) await new Promise((resolve) => setTimeout(resolve, 10));
    fixture.detectChanges();
    return list;
  }

  it('shows notifications in Arabic', async () => {
    const list = await open('ar');
    expect(list.textContent).toContain('تم توصيل طلبك رقم 12.');
    expect(list.textContent).not.toContain('Order Delivered');
  });

  it('shows them as they were sent in English', async () => {
    expect((await open('en')).textContent).toContain('Your order #12 has been delivered.');
  });
});
