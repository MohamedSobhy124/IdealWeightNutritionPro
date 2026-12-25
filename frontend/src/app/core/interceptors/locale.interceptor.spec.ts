import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { LocaleService } from '../services/locale.service';
import { localeInterceptor } from './locale.interceptor';

describe('localeInterceptor', () => {
  let http: HttpClient;
  let server: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([localeInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    server = TestBed.inject(HttpTestingController);
    TestBed.inject(LocaleService).setLocale('ar');
  });

  afterEach(() => TestBed.inject(LocaleService).setLocale('ar'));

  function get(body: object, status = 200) {
    const reply = firstValueFrom(http.get<Record<string, unknown>>('/x')).catch((error: HttpErrorResponse) => error);
    server.expectOne('/x').flush(body, { status, statusText: 'x' });
    return reply;
  }

  const limit = 'These options make 240 variants. The limit is 200. Remove some values first.';

  it('shows a known message in Arabic', async () => {
    const reply = (await get({ message: limit, id: 7 })) as Record<string, unknown>;
    expect(reply['message']).toContain('240');
    expect(reply['message']).toMatch(/[\u0600-\u06ff]/);
    expect(reply['id']).toBe(7);
  });

  it('shows known errors in Arabic, in both shapes, and keeps the status', async () => {
    const list = (await get({ errors: [limit, 'Something new.'] }, 400)) as HttpErrorResponse;
    expect(list.status).toBe(400);
    expect(list.error.errors[0]).toMatch(/[\u0600-\u06ff]/);
    expect(list.error.errors[1]).toBe('Something new.');
    const fields = (await get({ errors: { generalErrors: [limit] } }, 400)) as HttpErrorResponse;
    expect(fields.error.errors.generalErrors[0]).toMatch(/[\u0600-\u06ff]/);
  });

  it('answers at once when there is nothing to translate', () => {
    let reply: unknown;
    http.get('/x').subscribe((body) => (reply = body));
    server.expectOne('/x').flush({ items: [], message: null });
    expect(reply).toEqual({ items: [], message: null });
  });

  it('leaves messages alone in English', async () => {
    TestBed.inject(LocaleService).setLocale('en');
    expect(((await get({ message: limit })) as Record<string, unknown>)['message']).toBe(limit);
  });
});
