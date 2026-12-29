import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../services/auth.service';
import { signedInView } from './signed-in-view';

@Component({
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `@if (signedIn()) {<b>account</b>{{ note('account') }}} @else {<a>login</a>{{ note('login') }}}`,
})
class HostComponent {
  readonly signedIn = signedInView();
  readonly drawn: string[] = [];

  note(block: string): string {
    if (this.drawn.at(-1) !== block) this.drawn.push(block);
    return '';
  }
}

describe('signedInView', () => {
  const isAuthenticated = signal(false);

  async function draw(signedIn: boolean) {
    isAuthenticated.set(signedIn);
    TestBed.configureTestingModule({ providers: [{ provide: AuthService, useValue: { isAuthenticated } }] });
    const fixture = TestBed.createComponent(HostComponent);
    fixture.autoDetectChanges();
    await fixture.whenStable();
    return fixture;
  }

  const text = (element: HTMLElement) => element.textContent!.trim();

  it('first draws what the server sent, then only the signed-in block', async () => {
    const fixture = await draw(true);
    expect(fixture.componentInstance.drawn).toEqual(['login', 'account']);
    expect(text(fixture.nativeElement)).toBe('account');
  });

  it('keeps the guest block for guests, and follows signing in and out', async () => {
    const fixture = await draw(false);
    expect(fixture.componentInstance.drawn).toEqual(['login']);

    isAuthenticated.set(true);
    await fixture.whenStable();
    expect(text(fixture.nativeElement)).toBe('account');

    isAuthenticated.set(false);
    await fixture.whenStable();
    expect(text(fixture.nativeElement)).toBe('login');
  });
});
