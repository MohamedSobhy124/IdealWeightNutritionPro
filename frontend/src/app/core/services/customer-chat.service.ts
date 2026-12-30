import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { Observable, filter, firstValueFrom, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { quietly } from '../interceptors/error.interceptor';
import { ChatMessage, CustomerChat, PendingChatMessage, StartChatRequest } from '../models/chat.models';
import { mergeMessages, mergeNewest, newChatKey, newClientId } from '../utils/chat-messages';
import { AuthService } from './auth.service';
import { ChatConnection } from './chat-connection';
import { LocaleService } from './locale.service';

const KEY = 'iwn-chat-key';
const STARTED = 'iwn-chat-started';
const TYPING_SHOWN_MS = 4000;
const TYPING_SENT_MS = 2000;
const POLL_OPEN_MS = 5000;
const POLL_HIDDEN_MS = 30_000;

/** The customer's own chat. Used in the browser only: the button and the window load after the page. */
@Injectable({ providedIn: 'root' })
export class CustomerChatService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);
  private readonly url = `${environment.apiBaseUrl}/chat`;

  readonly open = signal(false);
  readonly loaded = signal(false);
  readonly loadFailed = signal(false);
  readonly started = signal(false);
  readonly signedIn = signal(false);
  readonly staffOnline = signal(false);
  readonly closed = signal(false);
  readonly messages = signal<ChatMessage[]>([]);
  readonly pending = signal<PendingChatMessage[]>([]);
  readonly hasOlder = signal(false);
  readonly staffReadId = signal(0);
  /** Who is typing; an empty text when the name is not known. */
  readonly typing = signal<string | null>(null);
  private readonly readId = signal(0);
  readonly unread = computed(() => this.messages().filter((m) => m.fromStaff && m.id > this.readId()).length);

  private readonly connection = new ChatConnection(
    this.auth,
    (hub) => hub.invoke<boolean>('JoinAsCustomer', this.key(), this.page()),
    {
      message: (message: ChatMessage) => this.arrived(message),
      read: (_id: number, byStaff: boolean, upToId: number) =>
        (byStaff ? this.staffReadId : this.readId).update((id) => Math.max(id, upToId)),
      typing: (_id: number, _staff: boolean, name: string | null) => this.showTyping(name ?? ''),
      closed: (closed: boolean) => this.closed.set(closed),
      staffOnline: (online: boolean) => this.staffOnline.set(online),
    },
    () => this.load(),
  );

  private typingTimer: ReturnType<typeof setTimeout> | undefined;
  private typingSentAt = 0;
  private pollTimer: ReturnType<typeof setTimeout> | undefined;
  private queue: Promise<void> = Promise.resolve();
  /** Changes with the person: answers that belong to somebody else are dropped. */
  private person = 0;

  constructor() {
    let before: boolean | undefined;
    effect(() => {
      const signedIn = this.auth.isAuthenticated();
      untracked(() => {
        if (before !== undefined && before !== signedIn) this.changePerson(signedIn);
        before = signedIn;
      });
    });
    effect(() => {
      if (this.open()) untracked(() => this.load());
    });
    effect(() => {
      const newest = this.messages().at(-1)?.id ?? 0;
      if (this.open() && this.unread() > 0) untracked(() => this.markRead(newest));
    });
    this.router.events
      .pipe(filter((event) => event instanceof NavigationEnd))
      .subscribe(() => this.connection.tell('Viewing', this.page()));
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) return;
      if (this.started() && !this.connection.live()) this.load();
      if (this.open() && this.unread() > 0) this.markRead(this.messages().at(-1)!.id);
    });

    // Someone who wrote before gets the answer on any page.
    if (this.key() || read(STARTED)) this.load();
  }

  load(): void {
    const person = this.person;
    this.http.get<CustomerChat>(this.url, { headers: this.headers(), context: quietly() }).subscribe({
      next: (chat) => person === this.person && this.show(chat),
      error: () => {
        if (person !== this.person) return;
        this.loadFailed.set(!this.loaded());
        this.poll();
      },
    });
  }

  loadOlder(): Observable<CustomerChat> {
    const person = this.person;
    return this.http
      .get<CustomerChat>(this.url, { headers: this.headers(), context: quietly(), params: { beforeId: this.messages()[0].id } })
      .pipe(
        tap((chat) => {
          if (person !== this.person) return;
          this.messages.update((shown) => mergeMessages(shown, chat.messages));
          this.hasOlder.set(chat.hasOlder);
        }),
      );
  }

  /** The first message. It fails when the API refuses it, and the form then says why. */
  async start(request: StartChatRequest, clientId: string): Promise<void> {
    if (!this.key() && !this.auth.isAuthenticated()) write(KEY, newChatKey());
    const message = await firstValueFrom(
      this.http.post<ChatMessage>(
        `${this.url}/start`,
        { ...request, clientId, language: this.locale.locale(), page: this.page() },
        { headers: this.headers(), context: quietly() },
      ),
    );
    this.messages.update((shown) => mergeMessages(shown, [message]));
    this.started.set(true);
    write(STARTED, '1');
    this.connection.start();
    this.poll();
  }

  send(text: string): void {
    const message: PendingChatMessage = { clientId: newClientId(), text, failed: false };
    this.pending.update((all) => [...all, message]);
    this.deliver(message);
  }

  retry(message: PendingChatMessage): void {
    this.pending.update((all) => all.map((m) => (m.clientId === message.clientId ? { ...m, failed: false } : m)));
    this.deliver(message);
  }

  tellTyping(): void {
    if (Date.now() - this.typingSentAt < TYPING_SENT_MS) return;
    this.typingSentAt = Date.now();
    this.connection.tell('Typing', 0);
  }

  /** One after the other, so that quick messages keep their order. */
  private deliver(message: PendingChatMessage): void {
    const person = this.person;
    this.queue = this.queue.then(async () => {
      if (person !== this.person) return;
      try {
        const stored = await firstValueFrom(
          this.http.post<ChatMessage>(
            `${this.url}/messages`,
            { text: message.text, clientId: message.clientId, language: this.locale.locale(), page: this.page() },
            { headers: this.headers(), context: quietly() },
          ),
        );
        if (person !== this.person) return;
        this.arrived(stored);
        this.closed.set(false);
      } catch {
        this.pending.update((all) => all.map((m) => (m.clientId === message.clientId ? { ...m, failed: true } : m)));
      }
    });
  }

  private arrived(message: ChatMessage): void {
    this.pending.update((all) => all.filter((m) => m.clientId !== message.clientId));
    this.messages.update((shown) => mergeMessages(shown, [message]));
    if (message.fromStaff) this.showTyping(null);
  }

  private show(chat: CustomerChat): void {
    const merged = mergeNewest(this.messages(), this.hasOlder(), chat.messages, chat.hasOlder);
    const ids = new Set(chat.messages.map((m) => m.clientId));
    this.pending.update((all) => all.filter((m) => !ids.has(m.clientId)));
    this.messages.set(merged.messages);
    this.hasOlder.set(merged.hasOlder);
    this.staffReadId.set(chat.staffReadId);
    this.readId.update((id) => Math.max(id, chat.customerReadId));
    this.staffOnline.set(chat.staffOnline);
    this.closed.set(chat.isClosed);
    this.signedIn.set(chat.signedIn);
    this.started.set(chat.started);
    this.loaded.set(true);
    this.loadFailed.set(false);
    // The chat now belongs to the account; on a shared computer the key must not outlive the sign-in.
    if (chat.signedIn) remove(KEY);
    if (chat.started) {
      write(STARTED, '1');
      this.connection.start();
    } else {
      remove(STARTED);
    }
    this.poll();
  }

  /** Without a live connection the chat looks for news itself. */
  private poll(): void {
    clearTimeout(this.pollTimer);
    if (!this.started() && !this.open()) return;
    this.pollTimer = setTimeout(
      () => {
        if (this.started() && this.connection.live()) this.poll();
        else if (document.hidden) this.poll();
        else this.load();
      },
      this.open() && this.started() ? POLL_OPEN_MS : POLL_HIDDEN_MS,
    );
  }

  private markRead(upToId: number): void {
    if (document.hidden) return;
    this.readId.set(upToId);
    this.http.post(`${this.url}/read`, { upToId }, { headers: this.headers(), context: quietly() }).subscribe({ error: () => undefined });
  }

  private showTyping(name: string | null): void {
    clearTimeout(this.typingTimer);
    this.typing.set(name);
    if (name !== null) this.typingTimer = setTimeout(() => this.typing.set(null), TYPING_SHOWN_MS);
  }

  private changePerson(signedIn: boolean): void {
    this.person++;
    this.connection.stop();
    clearTimeout(this.pollTimer);
    this.showTyping(null);
    this.loaded.set(false);
    this.loadFailed.set(false);
    this.started.set(false);
    this.signedIn.set(false);
    this.closed.set(false);
    this.messages.set([]);
    this.pending.set([]);
    this.hasOlder.set(false);
    this.staffReadId.set(0);
    this.readId.set(0);
    if (!signedIn) remove(STARTED);
    if (signedIn || this.open()) this.load();
  }

  private page(): string {
    return this.router.url;
  }

  private key(): string | null {
    return read(KEY);
  }

  private headers(): HttpHeaders {
    const key = this.key();
    return key ? new HttpHeaders({ 'X-Chat-Key': key }) : new HttpHeaders();
  }
}

/** Without storage (private windows of some browsers) the chat works until the page is closed. */
const memory = new Map<string, string>();

function read(name: string): string | null {
  try {
    return localStorage.getItem(name) ?? memory.get(name) ?? null;
  } catch {
    return memory.get(name) ?? null;
  }
}

function write(name: string, value: string): void {
  try {
    localStorage.setItem(name, value);
  } catch {
    memory.set(name, value);
  }
}

function remove(name: string): void {
  memory.delete(name);
  try {
    localStorage.removeItem(name);
  } catch {
    /* storage unavailable */
  }
}
