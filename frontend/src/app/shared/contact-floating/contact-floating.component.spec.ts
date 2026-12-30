import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { ContactFloatingComponent } from './contact-floating.component';

describe('ContactFloatingComponent', () => {
  it('opens the phone app with the store number', () => {
    TestBed.configureTestingModule({
      imports: [ContactFloatingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ContactFloatingComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne(`${environment.apiBaseUrl}/content/call`)
      .flush({ enabled: true, phoneNumber: '+971 50 000 0000' });
    fixture.detectChanges();

    const link = fixture.nativeElement.querySelector('.floating-call-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('tel:+971500000000');
  });

  it('puts the chat button across from the call button, at the same height', () => {
    TestBed.configureTestingModule({
      imports: [ContactFloatingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const host = TestBed.createComponent(ContactFloatingComponent).nativeElement as HTMLElement;
    document.body.append(host);
    const [stack, chat] = [getComputedStyle(host), getComputedStyle(host.querySelector('app-chat-button')!)];
    expect(chat.position).toBe('fixed');
    expect(chat.insetInlineStart).toBe(stack.insetInlineEnd);
    expect(chat.bottom).toBe(stack.bottom);
    expect(chat.marginBottom).toBe('0px');

    // The supplement finder stands in that corner on some pages: the chat button goes above it.
    const finder = document.createElement('app-finder-launcher');
    finder.innerHTML = '<div class="fl"></div>';
    document.body.append(finder);
    (host.querySelector('app-chat-button') as HTMLElement).style.transition = 'none';
    expect(chat.marginBottom).toBe('64px');
    finder.remove();
    host.remove();
  });
});
