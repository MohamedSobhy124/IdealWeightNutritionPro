import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Location } from '@angular/common';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Observable, of, throwError } from 'rxjs';
import { AdminUnavailableComponent } from '../../features/admin/admin-unavailable.component';
import { UserProfile } from '../models/auth.models';
import { AuthService } from '../services/auth.service';
import { adminOnlyGuard, staffGuard } from './auth.guards';

@Component({ standalone: true, template: 'page' })
class PageComponent {}

/** ADM-37. A server that did not answer sent staff to the customer account page. */
describe('Admin pages while the account cannot be loaded', () => {
  let signedIn: boolean;
  let answer: () => Observable<UserProfile>;
  const as = (role: string) => () => of({ roles: [role] } as UserProfile);
  const busy = () => throwError(() => new Error('503'));

  async function open(url: string) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'admin/unavailable', component: AdminUnavailableComponent },
          { path: 'admin/orders', component: PageComponent, canActivate: [staffGuard] },
          { path: 'admin/brands', component: PageComponent, canActivate: [adminOnlyGuard] },
          { path: '**', component: PageComponent },
        ]),
        {
          provide: AuthService,
          useValue: { isAuthenticated: () => signedIn, profile: () => null, loadProfile: () => answer() },
        },
      ],
    });
    const harness = await RouterTestingHarness.create(url);
    return { harness, at: () => TestBed.inject(Router).url, bar: () => TestBed.inject(Location).path() };
  }

  beforeEach(() => (signedIn = true));

  for (const url of ['/admin/orders', '/admin/brands?page=2']) {
    it(`offers another try at ${url} and then opens it`, async () => {
      answer = busy;
      const { harness, at, bar } = await open(url);
      expect(at()).toContain('/admin/unavailable');
      expect(bar()).toBe(url);

      answer = as('Admin');
      (harness.routeNativeElement!.querySelector('button') as HTMLButtonElement).click();
      await harness.fixture.whenStable();
      expect(at()).toBe(url);
      expect(bar()).toBe(url);
    });
  }

  it('still sends customers to their account and employees to the orders', async () => {
    answer = as('Customer');
    const { harness, at } = await open('/admin/orders');
    expect(at()).toBe('/account');
    answer = as('Employee');
    await harness.navigateByUrl('/admin/brands');
    expect(at()).toBe('/admin/orders');
  });

  it('asks to sign in when the session has ended', async () => {
    answer = () => {
      signedIn = false;
      return throwError(() => new Error('401'));
    };
    const { at } = await open('/admin/orders');
    expect(at()).toBe('/auth/login?returnUrl=%2Fadmin%2Forders');
  });
});
