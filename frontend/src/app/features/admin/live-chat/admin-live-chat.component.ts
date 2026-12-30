import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription, map } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { ChatConversation, ChatFilter, ChatMessage, PendingChatMessage } from '../../../core/models/chat.models';
import { AdminChatService, StaffChatEvent } from '../../../core/services/admin-chat.service';
import { LocaleService } from '../../../core/services/locale.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { mergeMessages, mergeNewest, newClientId } from '../../../core/utils/chat-messages';
import { ChatComposerComponent } from '../../../shared/chat/chat-composer.component';
import { ChatLogComponent } from '../../../shared/chat/chat-log.component';
import { UiEmptyStateComponent } from '../../../shared/ui/ui-empty-state.component';
import { UiLoadErrorComponent } from '../../../shared/ui/ui-load-error.component';
import { UiPageHeaderComponent } from '../../../shared/ui/ui-page-header.component';
import { UiToastService } from '../../../shared/ui/ui-toast.service';

const QUICK: AdminUiKey[] = [
  'liveChatQuickHello',
  'liveChatQuickOrder',
  'liveChatQuickWait',
  'liveChatQuickStock',
  'liveChatQuickMore',
];

/** The shared inbox: all chats on one side, the chosen one on the other (one at a time on phones). */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    ChatLogComponent,
    ChatComposerComponent,
    UiPageHeaderComponent,
    UiEmptyStateComponent,
    UiLoadErrorComponent,
  ],
  templateUrl: './admin-live-chat.component.html',
  styleUrl: './admin-live-chat.component.css',
  host: { '(document:visibilitychange)': 'markRead()' },
})
export class AdminLiveChatComponent {
  readonly chats = inject(AdminChatService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(UiToastService);
  private readonly composer = viewChild(ChatComposerComponent);

  readonly filters: { key: ChatFilter; label: AdminUiKey }[] = [
    { key: 'open', label: 'liveChatOpen' },
    { key: 'unread', label: 'liveChatUnread' },
    { key: 'closed', label: 'liveChatClosed' },
  ];
  readonly filter = signal<ChatFilter>('open');
  readonly search = signal('');

  readonly list = signal<ChatConversation[]>([]);
  readonly listLoading = signal(true);
  readonly listFailed = signal(false);
  readonly total = signal(0);
  private page = 1;

  readonly selectedId = toSignal(this.route.queryParamMap.pipe(map((params) => Number(params.get('chat')) || null)), {
    initialValue: null,
  });
  readonly selected = signal<ChatConversation | null>(null);
  readonly messages = signal<ChatMessage[]>([]);
  readonly hasOlder = signal(false);
  readonly loadingOlder = signal(false);
  readonly threadFailed = signal(false);
  readonly draft = signal('');
  /** Unsent replies by chat, so that going to another chat loses nothing. */
  private readonly drafts = new Map<number, string>();
  private readonly pendingByChat = signal<Record<number, PendingChatMessage[]>>({});
  readonly pending = computed(() => this.pendingByChat()[this.selectedId() ?? 0] ?? []);

  readonly customerTyping = signal(false);
  readonly colleagueTyping = signal<string | null>(null);
  private readonly timers: Record<string, ReturnType<typeof setTimeout>> = {};
  private typingSentAt = 0;
  private listRequest?: Subscription;
  private threadRequest?: Subscription;
  /** Replies of one chat go one after the other, so that they keep their order. */
  private queue: Promise<void> = Promise.resolve();

  readonly quick = computed(() => {
    const language = this.selected()?.language ?? 'en';
    return QUICK.map((key) => ADMIN_UI[key][language]);
  });

  constructor() {
    this.chats.events$.pipe(takeUntilDestroyed()).subscribe((event) => this.on(event));
    this.loadList();

    let shown: number | null = null;
    effect(() => {
      const id = this.selectedId();
      untracked(() => {
        if (shown) this.drafts.set(shown, this.draft());
        shown = id;
        this.chats.watching.set(id);
        this.selected.set(this.list().find((c) => c.id === id) ?? null);
        this.messages.set([]);
        this.hasOlder.set(false);
        this.threadFailed.set(false);
        this.draft.set((id && this.drafts.get(id)) || '');
        this.customerTyping.set(false);
        this.colleagueTyping.set(null);
        if (id) this.loadThread();
      });
    });
    inject(DestroyRef).onDestroy(() => {
      this.chats.watching.set(null);
      this.listRequest?.unsubscribe();
      this.threadRequest?.unsubscribe();
      Object.values(this.timers).forEach(clearTimeout);
    });
  }

  setFilter(filter: ChatFilter): void {
    this.filter.set(filter);
    this.list.set([]);
    this.loadList();
  }

  onSearch(value: string): void {
    this.search.set(value);
    this.later('search', 300, () => this.loadList());
  }

  loadList(more = false): void {
    const page = more ? this.page + 1 : 1;
    this.listRequest?.unsubscribe();
    this.listLoading.set(!this.list().length);
    this.listFailed.set(false);
    this.listRequest = this.chats.list(this.filter(), this.search().trim(), page).subscribe({
      next: (result) => {
        const known = new Set(result.items.map((c) => c.id));
        this.list.update((shown) => (more ? [...shown.filter((c) => !known.has(c.id)), ...result.items] : result.items));
        this.page = page;
        this.total.set(result.totalCount);
        this.listLoading.set(false);
      },
      error: () => {
        this.listLoading.set(false);
        this.listFailed.set(!this.list().length);
      },
    });
  }

  loadThread(): void {
    const id = this.selectedId();
    if (!id) return;
    this.threadRequest?.unsubscribe();
    this.threadRequest = this.chats.get(id).subscribe({
      next: (chat) => {
        const merged = mergeNewest(this.messages(), this.hasOlder(), chat.messages, chat.hasOlder);
        this.messages.set(merged.messages);
        this.hasOlder.set(merged.hasOlder);
        this.dropPending(id, new Set(chat.messages.map((m) => m.clientId)));
        this.update(chat.conversation);
        this.threadFailed.set(false);
        this.markRead();
      },
      error: () => this.threadFailed.set(!this.messages().length),
    });
  }

  older(): void {
    const id = this.selectedId();
    if (!id) return;
    this.loadingOlder.set(true);
    this.chats.get(id, this.messages()[0].id).subscribe({
      next: (chat) => {
        this.loadingOlder.set(false);
        if (id !== this.selectedId()) return;
        this.messages.update((shown) => mergeMessages(shown, chat.messages));
        this.hasOlder.set(chat.hasOlder);
      },
      error: () => this.loadingOlder.set(false),
    });
  }

  choose(id: number | null): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { chat: id } });
  }

  send(text: string): void {
    const id = this.selectedId();
    if (!id) return;
    const message: PendingChatMessage = { clientId: newClientId(), text, failed: false };
    this.pendingByChat.update((all) => ({ ...all, [id]: [...(all[id] ?? []), message] }));
    this.deliver(id, message);
  }

  retry(message: PendingChatMessage): void {
    const id = this.selectedId();
    if (!id) return;
    this.setFailed(id, message.clientId, false);
    this.deliver(id, message);
  }

  useQuick(text: string): void {
    this.draft.update((draft) => (draft.trim() ? `${draft.trimEnd()} ${text}` : text));
    this.composer()?.focus();
  }

  typing(): void {
    const id = this.selectedId();
    if (!id || Date.now() - this.typingSentAt < 2000) return;
    this.typingSentAt = Date.now();
    this.chats.tellTyping(id);
  }

  toggleClosed(): void {
    const chat = this.selected();
    if (!chat) return;
    this.chats.setClosed(chat.id, !chat.isClosed).subscribe({
      next: () => this.update({ ...(this.known(chat.id) ?? chat), isClosed: !chat.isClosed }),
      error: (error) => this.toast.error(apiErrorMessage(error, this.t('liveChatActionFailed'))),
    });
  }

  markRead(): void {
    const chat = this.selected();
    const newest = this.messages().at(-1);
    if (!chat || !newest || !chat.unread || document.hidden) return;
    this.update({ ...chat, unread: 0 });
    this.chats.markRead(chat.id, newest.id).subscribe({ error: () => undefined });
  }

  initials(name: string): string {
    return name.split(/\s+/).map((word) => [...word][0]).join('').slice(0, 2).toUpperCase();
  }

  time(at: string): string {
    const date = new Date(at);
    const today = date.toDateString() === new Date().toDateString();
    return new Intl.DateTimeFormat(
      this.locale.isArabic() ? 'ar-AE-u-nu-latn' : 'en-GB',
      today ? { hour: 'numeric', minute: '2-digit' } : { day: 'numeric', month: 'short' },
    ).format(date);
  }

  /** "/product/%D9%88" is no help to anybody. */
  pageName(page: string): string {
    if (page === '/') return this.t('liveChatHomePage');
    try {
      return decodeURIComponent(page);
    } catch {
      return page;
    }
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  private on(event: StaffChatEvent): void {
    const selected = this.selectedId();
    switch (event.type) {
      case 'refresh':
        this.loadList();
        this.loadThread();
        break;
      case 'message':
        this.dropPending(event.conversation.id, new Set([event.message.clientId]));
        if (event.conversation.id === selected) {
          this.messages.update((shown) => mergeMessages(shown, [event.message]));
          if (event.message.fromStaff) this.colleagueTyping.set(null);
          else this.customerTyping.set(false);
        }
        this.update(event.conversation);
        this.markRead();
        break;
      case 'changed':
        this.update(event.conversation);
        break;
      case 'removed':
        this.list.update((shown) => shown.filter((c) => c.id !== event.id));
        if (event.id === selected) this.choose(null);
        break;
      case 'read': {
        const chat = this.known(event.id);
        if (chat && !event.byStaff) this.update({ ...chat, customerReadId: Math.max(chat.customerReadId, event.upToId) });
        break;
      }
      case 'typing':
        if (event.id !== selected) break;
        if (event.byStaff) {
          this.colleagueTyping.set(event.name ?? '');
          this.later('colleague', 4000, () => this.colleagueTyping.set(null));
        } else {
          this.customerTyping.set(true);
          this.later('customer', 4000, () => this.customerTyping.set(false));
        }
        break;
      case 'presence': {
        const chat = this.known(event.id);
        if (chat) this.update({ ...chat, online: event.online, page: event.page ?? chat.page });
        break;
      }
    }
  }

  private known(id: number): ChatConversation | undefined {
    const selected = this.selected();
    return selected?.id === id ? selected : this.list().find((c) => c.id === id);
  }

  /** Puts the newest state of a chat on screen, in the list only where it belongs. */
  private update(chat: ChatConversation): void {
    if (chat.id === this.selectedId()) this.selected.set(chat);
    const filter = this.filter();
    const inList = this.list().some((c) => c.id === chat.id);
    const fits =
      // The chat being read does not vanish from under the reader.
      (inList && chat.id === this.selectedId())
      || (filter === 'closed' ? chat.isClosed : filter === 'open' ? !chat.isClosed : chat.unread > 0);
    // Only the server knows whether a new chat matches the search.
    if (!fits && !inList) return;
    if (!inList && this.search().trim()) return;
    this.list.update((shown) => {
      const others = shown.filter((c) => c.id !== chat.id);
      return fits ? [...others, chat].sort((a, b) => Date.parse(b.lastMessageAt) - Date.parse(a.lastMessageAt)) : others;
    });
  }

  private deliver(id: number, message: PendingChatMessage): void {
    this.queue = this.queue.then(
      () =>
        new Promise<void>((done) => {
          this.chats.reply(id, message.text, message.clientId).subscribe({
            next: (stored) => {
              this.dropPending(id, new Set([message.clientId]));
              if (id === this.selectedId()) this.messages.update((shown) => mergeMessages(shown, [stored]));
              done();
            },
            error: () => {
              this.setFailed(id, message.clientId, true);
              done();
            },
          });
        }),
    );
  }

  private dropPending(id: number, clientIds: Set<string>): void {
    if (!this.pendingByChat()[id]?.length) return;
    this.pendingByChat.update((all) => ({ ...all, [id]: all[id].filter((m) => !clientIds.has(m.clientId)) }));
  }

  private setFailed(id: number, clientId: string, failed: boolean): void {
    this.pendingByChat.update((all) => ({
      ...all,
      [id]: (all[id] ?? []).map((m) => (m.clientId === clientId ? { ...m, failed } : m)),
    }));
  }

  private later(name: string, ms: number, run: () => void): void {
    clearTimeout(this.timers[name]);
    this.timers[name] = setTimeout(run, ms);
  }
}
