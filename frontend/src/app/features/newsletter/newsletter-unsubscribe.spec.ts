import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';
import { NewsletterUnsubscribeComponent } from './newsletter-unsubscribe.component';

/** SEC-16. */
describe('Newsletter unsubscribe page', () => {
  let http: HttpTestingController;

  function open(query: Record<string, string>) {
    TestBed.configureTestingModule({
      imports: [NewsletterUnsubscribeComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } },
      ],
    });
    TestBed.inject(LocaleService).setLocale('en');
    spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(true);
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(NewsletterUnsubscribeComponent);
    fixture.detectChanges();
    const page = fixture.nativeElement as HTMLElement;
    const reply = (body: object, status = 200) => {
      const call = http.expectOne((r) => r.url.endsWith('/newsletter/unsubscribe'));
      call.flush(body, { status, statusText: 'x' });
      fixture.detectChanges();
      return call.request.body;
    };
    return { component: fixture.componentInstance, page, reply };
  }

  it('unsubscribes with the link from the email, without typing the address', async () => {
    const { component, page, reply } = open({ token: 'from-email' });
    expect(page.querySelector('input')).toBeNull();
    http.expectNone((r) => r.url.endsWith('/newsletter/unsubscribe'));

    await component.unsubscribe();
    expect(reply({ message: 'Done', confirmationSent: false })).toEqual({ token: 'from-email' });
    expect(page.textContent).toContain('Done');
  });

  it('asks for the address when the link is too old', async () => {
    const { component, page, reply } = open({ token: 'old' });
    await component.unsubscribe();
    reply({ message: 'This link is no longer valid.' }, 400);
    expect(page.textContent).toContain('This link is no longer valid.');
    expect(page.querySelector('input')).not.toBeNull();
  });

  it('passes on what the API says about the email it sent', async () => {
    const { component, page, reply } = open({});
    component.email.set('a@example.test');
    await component.unsubscribe();
    expect(reply({ message: 'We sent a link', confirmationSent: true })).toEqual({ email: 'a@example.test' });
    expect(page.textContent).toContain('We sent a link');
  });
});
