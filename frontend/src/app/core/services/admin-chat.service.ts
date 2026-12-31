import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { Observable, Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { quietly } from '../interceptors/error.interceptor';
import { ChatConversation, ChatFilter, ChatMessage, StaffChat } from '../models/chat.models';
import { PagedResult } from '../models/catalogue.models';
import { AuthService } from './auth.service';
import { ChatConnection } from './chat-connection';

const SOUND = 'iwn-admin-chat-sound';
const POLL_MS = 10_000;

export type StaffChatEvent =
  | { type: 'message'; conversation: ChatConversation; message: ChatMessage }
  | { type: 'changed'; conversation: ChatConversation }
  | { type: 'removed'; id: number }
  | { type: 'read'; id: number; byStaff: boolean; upToId: number }
  | { type: 'typing'; id: number; byStaff: boolean; name: string | null }
  | { type: 'presence'; id: number; online: boolean; page: string | null }
  /** Connected (again), or time to look because there is no live connection: load what is on screen. */
  | { type: 'refresh' };

/** The staff side of the live chat. It runs while the admin area is open, on whatever page. */
@Injectable({ providedIn: 'root' })
export class AdminChatService {
  private readonly http = inject(HttpClient);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly url = `${environment.apiBaseUrl}/admin/chats`;

  /** Chats with something nobody has read. */
  readonly unread = signal(0);
  readonly sound = signal(this.browser && storedSound());
  /** The chat on screen: its messages make no sound while somebody looks at it. */
  readonly watching = signal<number | null>(null);

  private readonly eventsSubject = new Subject<StaffChatEvent>();
  readonly events$ = this.eventsSubject.asObservable();

  private readonly connection = new ChatConnection(
    inject(AuthService),
    (hub) => hub.invoke<boolean>('JoinAsStaff'),
    {
      staffMessage: (conversation: ChatConversation, message: ChatMessage) => {
        this.eventsSubject.next({ type: 'message', conversation, message });
        this.countSoon();
        if (!message.fromStaff && (document.hidden || this.watching() !== conversation.id)) this.ring();
      },
      changed: (conversation: ChatConversation) => {
        this.eventsSubject.next({ type: 'changed', conversation });
        this.countSoon();
      },
      removed: (id: number) => {
        this.eventsSubject.next({ type: 'removed', id });
        this.countSoon();
      },
      read: (id: number, byStaff: boolean, upToId: number) => this.eventsSubject.next({ type: 'read', id, byStaff, upToId }),
      typing: (id: number, byStaff: boolean, name: string | null) => this.eventsSubject.next({ type: 'typing', id, byStaff, name }),
      presence: (id: number, online: boolean, page: string | null) =>
        this.eventsSubject.next({ type: 'presence', id, online, page }),
    },
    () => this.refresh(),
  );
  readonly live = this.connection.live;

  private poll: ReturnType<typeof setInterval> | undefined;
  private shopPoll: ReturnType<typeof setInterval> | undefined;
  private counting: ReturnType<typeof setTimeout> | undefined;
  private audio: AudioContext | undefined;

  start(): void {
    if (!this.browser || this.poll) return;
    this.connection.start();
    this.count();
    this.poll = setInterval(() => {
      if (!this.live() && !document.hidden) this.refresh();
    }, POLL_MS);
  }

  stop(): void {
    this.connection.stop();
    clearInterval(this.poll);
    clearTimeout(this.counting);
    this.poll = undefined;
    this.unread.set(0);
  }

  /**
   * For staff looking at the shop: the count, and the sound for a new message. Without the live
   * connection, so customers do not see them online there. Returns how to stop.
   */
  watchFromShop(): () => void {
    if (!this.browser) return () => undefined;
    let heard: number | null = null;
    const look = () =>
      this.list('unread', '', 1).subscribe({
        next: ({ items: [newest], totalCount }) => {
          if (this.shopPoll !== poll) return;
          this.unread.set(totalCount);
          const at = newest ? Date.parse(newest.lastMessageAt) : 0;
          // Messages that were already waiting when the page opened make no sound.
          if (heard !== null && at > heard && !newest.lastFromStaff) {
            this.sound.set(storedSound());
            this.ring();
          }
          heard = Math.max(heard ?? 0, at);
        },
        error: () => undefined,
      });
    clearInterval(this.shopPoll);
    const poll = setInterval(() => {
      if (!document.hidden) look();
    }, POLL_MS);
    this.shopPoll = poll;
    look();
    return () => {
      clearInterval(poll);
      if (this.shopPoll === poll) this.shopPoll = undefined;
    };
  }

  list(filter: ChatFilter, search: string, page: number): Observable<PagedResult<ChatConversation>> {
    let params = new HttpParams().set('filter', filter).set('page', page);
    if (search) params = params.set('search', search);
    return this.http.get<PagedResult<ChatConversation>>(this.url, { params, context: quietly() });
  }

  get(id: number, beforeId?: number): Observable<StaffChat> {
    return this.http.get<StaffChat>(`${this.url}/${id}`, {
      params: beforeId ? { beforeId } : {},
      context: quietly(),
    });
  }

  reply(id: number, text: string, clientId: string): Observable<ChatMessage> {
    return this.http.post<ChatMessage>(`${this.url}/${id}/messages`, { text, clientId }, { context: quietly() });
  }

  markRead(id: number, upToId: number): Observable<unknown> {
    return this.http.post(`${this.url}/${id}/read`, { upToId }, { context: quietly() });
  }

  setClosed(id: number, closed: boolean): Observable<unknown> {
    return this.http.post(`${this.url}/${id}/${closed ? 'close' : 'reopen'}`, {}, { context: quietly() });
  }

  tellTyping(id: number): void {
    this.connection.tell('Typing', id);
  }

  toggleSound(): void {
    this.sound.update((on) => !on);
    try {
      localStorage.setItem(SOUND, this.sound() ? '1' : '0');
    } catch {
      /* storage unavailable */
    }
    this.ring();
  }

  private refresh(): void {
    this.eventsSubject.next({ type: 'refresh' });
    this.count();
  }

  /** Several signals often come together; one look is enough. */
  private countSoon(): void {
    clearTimeout(this.counting);
    this.counting = setTimeout(() => this.count(), 300);
  }

  private count(): void {
    this.http.get<{ count: number }>(`${this.url}/unread`, { context: quietly() }).subscribe({
      next: (result) => this.poll && this.unread.set(result.count),
      error: () => undefined,
    });
  }

  /** Two short tones. Browsers allow them only after the first click on the page. */
  private ring(): void {
    if (!this.sound()) return;
    try {
      const audio = (this.audio ??= new AudioContext());
      void audio.resume();
      [660, 880].forEach((pitch, i) => {
        const at = audio.currentTime + i * 0.13;
        const tone = audio.createOscillator();
        const volume = audio.createGain();
        tone.frequency.value = pitch;
        volume.gain.setValueAtTime(0.0001, at);
        volume.gain.exponentialRampToValueAtTime(0.12, at + 0.02);
        volume.gain.exponentialRampToValueAtTime(0.0001, at + 0.22);
        tone.connect(volume).connect(audio.destination);
        tone.start(at);
        tone.stop(at + 0.25);
      });
    } catch {
      /* no sound on this device */
    }
  }
}

function storedSound(): boolean {
  try {
    return localStorage.getItem(SOUND) !== '0';
  } catch {
    return true;
  }
}
