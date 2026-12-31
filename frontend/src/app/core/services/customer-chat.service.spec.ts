import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { errorInterceptor } from '../interceptors/error.interceptor';
import { ChatMessage, CustomerChat } from '../models/chat.models';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { AuthService } from './auth.service';
import { ChatConnection, chatHubUrl, hubUrl } from './chat-connection';
import { CustomerChatService } from './customer-chat.service';

const url = `${environment.apiBaseUrl}/chat`;
const tick = () => new Promise((done) => setTimeout(done));

describe('CustomerChatService', () => {
  const signedIn = signal(false);
  let http: HttpTestingController;

  const message = (id: number, fromStaff = false, clientId = `c${id}`): ChatMessage => ({
    id, fromStaff, text: `${id}`, clientId, sentAt: '2026-12-30T10:00:00Z',
  });
  const chat = (more: Partial<CustomerChat> = {}): CustomerChat => ({
    staffOnline: true, signedIn: false, started: true, isClosed: false, staffReadId: 0, customerReadId: 0,
    messages: [message(1)], hasOlder: false, ...more,
  });
  const create = () => {
    const service = TestBed.inject(CustomerChatService);
    TestBed.flushEffects();
    return service;
  };

  beforeEach(() => {
    localStorage.clear();
    signedIn.set(false);
    spyOn(ChatConnection.prototype, 'start');
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { isAuthenticated: signedIn, accessToken: () => null, needsRenewal: () => false } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => localStorage.clear());

  it('asks nothing of the API for visitors who never wrote', () => {
    create();
    http.expectNone(url);
    expect(ChatConnection.prototype.start).not.toHaveBeenCalled();
  });

  it('gives a guest a key with the first message and sends it as a header', async () => {
    const service = create();
    const started = service.start({ name: 'Sam', text: '1' }, 'c1');
    const request = http.expectOne(`${url}/start`);
    const key = localStorage.getItem('iwn-chat-key');
    expect(key).toMatch(/^[\w-]{43}$/);
    expect(request.request.headers.get('X-Chat-Key')).toBe(key);
    expect(request.request.urlWithParams).not.toContain(key!);
    request.flush(message(1));
    await started;
    expect(service.started()).toBeTrue();
    expect(service.messages().length).toBe(1);
  });

  it('counts replies until the window is open', () => {
    localStorage.setItem('iwn-chat-key', 'k');
    const service = create();
    http.expectOne(url).flush(chat({ messages: [message(1), message(2, true)], customerReadId: 1 }));
    TestBed.flushEffects();
    expect(service.unread()).toBe(1);
    http.expectNone(`${url}/read`);

    spyOnProperty(document, 'hidden').and.returnValue(false);
    service.open.set(true);
    TestBed.flushEffects();
    expect(http.expectOne(`${url}/read`).request.body).toEqual({ upToId: 2 });
    expect(service.unread()).toBe(0);
  });

  it('keeps a failed message and sends it again under the same number', async () => {
    localStorage.setItem('iwn-chat-key', 'k');
    const service = create();
    const toast = spyOn(TestBed.inject(UiToastService), 'error');
    http.expectOne(url).flush(chat());
    service.send('Hello');
    await tick();
    const first = http.expectOne(`${url}/messages`);
    first.flush(null, { status: 503, statusText: 'Unavailable' });
    await tick();
    expect(service.pending()[0].failed).toBeTrue();
    expect(toast).not.toHaveBeenCalled();

    service.retry(service.pending()[0]);
    await tick();
    const second = http.expectOne(`${url}/messages`);
    expect(second.request.body.clientId).toBe(first.request.body.clientId);
    second.flush(message(2, false, second.request.body.clientId));
    await tick();
    expect(service.pending()).toEqual([]);
    expect(service.messages().map((m) => m.id)).toEqual([1, 2]);
  });

  it('forgets the chat on sign-out, and the guest key once the account has the chat', () => {
    localStorage.setItem('iwn-chat-key', 'k');
    signedIn.set(true);
    const service = create();
    http.expectOne(url).flush(chat({ signedIn: true }));
    expect(localStorage.getItem('iwn-chat-key')).toBeNull();
    expect(service.messages().length).toBe(1);

    signedIn.set(false);
    TestBed.flushEffects();
    expect(service.messages()).toEqual([]);
    expect(service.started()).toBeFalse();
    expect(localStorage.getItem('iwn-chat-started')).toBeNull();
  });

  it('finds the hub next to the API', () => {
    expect(chatHubUrl('/api')).toBe('/hubs/chat');
    expect(chatHubUrl('https://api.example.test/api')).toBe('https://api.example.test/hubs/chat');
    expect(hubUrl('https://api.example.test/api', 'notifications')).toBe('https://api.example.test/hubs/notifications');
  });
});
