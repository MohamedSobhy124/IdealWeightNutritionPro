import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Subject, of, throwError } from 'rxjs';
import { ChatConversation, ChatMessage } from '../../../core/models/chat.models';
import { AdminChatService, StaffChatEvent } from '../../../core/services/admin-chat.service';
import { AdminLiveChatComponent } from './admin-live-chat.component';

describe('AdminLiveChatComponent', () => {
  const events$ = new Subject<StaffChatEvent>();
  const chat = (id: number, more: Partial<ChatConversation> = {}): ChatConversation => ({
    id, customerName: `Customer ${id}`, hasAccount: false, isClosed: false, language: 'ar', online: true,
    lastMessageAt: `2026-12-30T10:0${id}:00Z`, lastText: 'Hi', lastFromStaff: false, unread: 0, customerReadId: 0, ...more,
  });
  const message = (id: number, fromStaff = false): ChatMessage => ({
    id, fromStaff, text: `m${id}`, clientId: `c${id}`, sentAt: '2026-12-30T10:00:00Z',
  });
  let api: jasmine.SpyObj<AdminChatService>;
  let page: AdminLiveChatComponent;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    api = jasmine.createSpyObj('AdminChatService', ['list', 'get', 'reply', 'markRead', 'setClosed', 'tellTyping', 'toggleSound'], {
      events$, unread: signal(0), sound: signal(true), watching: signal(null), live: signal(true),
    });
    api.list.and.returnValue(of({ items: [chat(2), chat(1)], page: 1, pageSize: 30, totalCount: 2, totalPages: 1 }));
    api.get.and.callFake((id) => of({ conversation: chat(id), messages: [message(id * 10)], hasOlder: false }));
    api.markRead.and.returnValue(of(null));
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: '', component: AdminLiveChatComponent }]), { provide: AdminChatService, useValue: api }],
    });
    harness = await RouterTestingHarness.create();
    page = await harness.navigateByUrl('/?chat=1', AdminLiveChatComponent);
    harness.detectChanges();
  });

  const ids = () => page.list().map((c) => c.id);

  it('moves a chat with a new message to the top, and adds new chats', () => {
    events$.next({ type: 'message', conversation: chat(1, { lastMessageAt: '2026-12-30T11:00:00Z' }), message: message(11) });
    expect(ids()).toEqual([1, 2]);
    expect(page.messages().map((m) => m.id)).toEqual([10, 11]);
    events$.next({ type: 'message', conversation: chat(5, { lastMessageAt: '2026-12-30T12:00:00Z', unread: 1 }), message: message(51) });
    expect(ids()).toEqual([5, 1, 2]);
    expect(page.messages().length).toBe(2);
  });

  it('takes closed chats out of the open list, but not the one being read', () => {
    events$.next({ type: 'changed', conversation: chat(2, { isClosed: true }) });
    events$.next({ type: 'changed', conversation: chat(1, { isClosed: true }) });
    expect(ids()).toEqual([1]);
    expect(page.selected()?.isClosed).toBeTrue();
  });

  it('keeps an unsent draft and a failed reply with their chat', async () => {
    api.reply.and.returnValue(throwError(() => new Error()));
    page.send('Lost');
    await new Promise((done) => setTimeout(done));
    page.draft.set('Half a sentence');
    await harness.navigateByUrl('/?chat=2');
    harness.detectChanges();
    expect(page.draft()).toBe('');
    expect(page.pending()).toEqual([]);
    await harness.navigateByUrl('/?chat=1');
    harness.detectChanges();
    expect(page.draft()).toBe('Half a sentence');
    expect(page.pending()[0]).toEqual(jasmine.objectContaining({ text: 'Lost', failed: true }));
  });

  it("offers quick replies in the customer's language", () => {
    expect(page.quick()[0]).toMatch(/[\u0600-\u06ff]/);
  });
});
