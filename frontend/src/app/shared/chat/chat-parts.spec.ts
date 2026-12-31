import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CustomerChatService } from '../../core/services/customer-chat.service';
import { LocaleService } from '../../core/services/locale.service';
import { ChatComposerComponent } from './chat-composer.component';
import { ChatLogComponent } from './chat-log.component';
import { ChatWindowComponent } from './chat-window.component';

describe('ChatLogComponent', () => {
  it('shows markup as text, and Seen only under the newest message of the reader', () => {
    TestBed.inject(LocaleService).setLocale('en');
    const fixture = TestBed.createComponent(ChatLogComponent);
    const at = new Date().toISOString();
    fixture.componentRef.setInput('messages', [
      { id: 1, fromStaff: false, text: '<b>Hi</b>', clientId: 'a', sentAt: at },
      { id: 2, fromStaff: true, staffName: 'Sara', text: 'Hello', clientId: 'b', sentAt: at },
      { id: 3, fromStaff: false, text: 'Thanks', clientId: 'c', sentAt: at },
    ]);
    fixture.componentRef.setInput('readId', 3);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.bubble b')).toBeNull();
    expect(root.querySelector('.bubble')!.textContent).toBe('<b>Hi</b>');
    const meta = [...root.querySelectorAll('.meta')].map((m) => m.textContent!);
    expect(meta[1]).toContain('Sara');
    expect(meta.filter((m) => m.includes('Seen')).length).toBe(1);
    expect(meta.at(-1)).toContain('Seen');
  });
});

describe('ChatComposerComponent', () => {
  it('sends with Enter, starts a new line with Shift and Enter, and never sends nothing', () => {
    const fixture = TestBed.createComponent(ChatComposerComponent);
    fixture.componentRef.setInput('label', 'Write');
    const sent: string[] = [];
    fixture.componentInstance.send.subscribe((text) => sent.push(text));
    fixture.detectChanges();
    const field = fixture.nativeElement.querySelector('textarea') as HTMLTextAreaElement;
    const press = (shiftKey = false) => field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', shiftKey }));
    press();
    field.value = ' Hello ';
    field.dispatchEvent(new Event('input'));
    press(true);
    expect(sent).toEqual([]);
    press();
    expect(sent).toEqual(['Hello']);
    expect(fixture.componentInstance.text()).toBe('');
  });
});

describe('ChatWindowComponent', () => {
  it('asks guests for a name, and sends the contact as email or phone', async () => {
    const start = jasmine.createSpy('start').and.resolveTo();
    const open = signal(true);
    const no = signal(false);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: CustomerChatService,
          useValue: { start, open, loaded: signal(true), loadFailed: no, started: no, signedIn: no, staffOnline: no, closed: no, unread: computed(() => 0) },
        },
      ],
    });
    const window = TestBed.createComponent(ChatWindowComponent).componentInstance;
    await window.start();
    expect(window.error()).toBeTruthy();
    window.name.set('Sam');
    window.question.set('Hello');
    window.contact.set('nonsense');
    await window.start();
    expect(start).not.toHaveBeenCalled();
    window.contact.set('sam@example.test');
    await window.start();
    window.contact.set('+971 50 000 0000');
    await window.start();
    expect(start.calls.allArgs().map((a) => a[0])).toEqual([
      { name: 'Sam', text: 'Hello', email: 'sam@example.test' },
      { name: 'Sam', text: 'Hello', phone: '+971 50 000 0000' },
    ]);
    expect(start.calls.argsFor(0)[1]).toBe(start.calls.argsFor(1)[1]);
    window.close();
    expect(open()).toBeFalse();
  });

  it('says when staff are online, but not when nobody is', () => {
    const [no, staffOnline] = [signal(false), signal(false)];
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: CustomerChatService,
          useValue: { open: signal(true), loaded: signal(true), loadFailed: no, started: no, signedIn: no, staffOnline, closed: no, unread: computed(() => 0) },
        },
      ],
    });
    TestBed.inject(LocaleService).setLocale('en');
    const fixture = TestBed.createComponent(ChatWindowComponent);
    const top = () => {
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).querySelector('.top')!;
    };
    expect(top().textContent).toContain('Hi, how can we help?');
    expect(top().textContent).toContain('reply here');
    expect(top().querySelector('.dot')).toBeNull();
    staffOnline.set(true);
    expect(top().textContent).toContain('Online now');
    expect(top().querySelector('.dot')).not.toBeNull();
    fixture.destroy();
  });
});
