import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  input,
  output,
  viewChild,
} from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ChatMessage, PendingChatMessage } from '../../core/models/chat.models';
import { LocaleService } from '../../core/services/locale.service';

interface Row {
  key: string;
  text: string;
  mine: boolean;
  /** First message of a day. */
  day: string | null;
  /** Below the last message of a group: who, when, and whether it was seen. */
  meta: string | null;
  failed: PendingChatMessage | null;
}

/** The messages of one chat, for the customer's window and the staff inbox alike. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-chat-log',
  standalone: true,
  templateUrl: './chat-log.component.html',
  styleUrl: './chat-log.component.css',
})
export class ChatLogComponent {
  private readonly locale = inject(LocaleService);

  readonly messages = input.required<ChatMessage[]>();
  readonly pending = input<PendingChatMessage[]>([]);
  /** Staff look at their own side on the right, customers at theirs. */
  readonly staffView = input(false);
  /** The newest message the other side has seen. */
  readonly readId = input(0);
  readonly typing = input<string | null>(null);
  readonly customerName = input('');
  readonly hasOlder = input(false);
  readonly loadingOlder = input(false);
  readonly older = output<void>();
  readonly retry = output<PendingChatMessage>();

  private readonly log = viewChild.required<ElementRef<HTMLElement>>('log');
  private atEnd = true;
  private firstKey: string | undefined;
  private lastKey: string | undefined;
  private height = 0;

  readonly rows = computed<Row[]>(() => {
    const messages = this.messages();
    const pending = this.pending();
    const staffView = this.staffView();
    const lastMine = messages.filter((m) => m.fromStaff === staffView).at(-1)?.id;
    const rows = messages.map((message, i): Row => {
      const before = messages[i - 1];
      const after = messages[i + 1];
      const mine = message.fromStaff === staffView;
      const groupEnds =
        !after
        || after.fromStaff !== message.fromStaff
        || after.staffName !== message.staffName
        || dayOf(after) !== dayOf(message)
        || Date.parse(after.sentAt) - Date.parse(message.sentAt) > 5 * 60_000;
      return {
        key: message.clientId + message.id,
        text: message.text,
        mine,
        day: !before || dayOf(before) !== dayOf(message) ? this.dayLabel(message.sentAt) : null,
        meta: groupEnds || message.id === lastMine ? this.meta(message, mine, message.id === lastMine) : null,
        failed: null,
      };
    });
    return [
      ...rows,
      ...pending.map((message) => ({
        key: message.clientId,
        text: message.text,
        mine: true,
        day: null,
        meta: message.failed ? null : this.t('chatSending'),
        failed: message.failed ? message : null,
      })),
    ];
  });

  constructor() {
    afterRenderEffect(() => {
      const rows = this.rows();
      this.typing();
      const log = this.log().nativeElement;
      const first = rows[0]?.key;
      const last = rows.at(-1);
      if (this.atEnd || (last?.mine && last.key !== this.lastKey)) {
        log.scrollTop = log.scrollHeight;
        this.atEnd = true;
      } else if (first !== this.firstKey) {
        // Older messages came in above: what was being read stays where it is.
        log.scrollTop += log.scrollHeight - this.height;
      }
      this.firstKey = first;
      this.lastKey = last?.key;
      this.height = log.scrollHeight;
    });
  }

  scrolled(): void {
    const log = this.log().nativeElement;
    this.atEnd = log.scrollHeight - log.scrollTop - log.clientHeight < 60;
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  private meta(message: ChatMessage, mine: boolean, lastMine: boolean): string {
    const time = this.format(message.sentAt, { hour: 'numeric', minute: '2-digit' });
    const who = message.fromStaff ? message.staffName || this.t('chatTeam') : this.staffView() ? this.customerName() : null;
    const state = mine && lastMine ? this.t(message.id <= this.readId() ? 'chatSeen' : 'chatSent') : null;
    // Each part keeps its own direction, so an English name does not pull an Arabic time apart.
    return [who, time, state].filter(Boolean).map((part) => `\u2068${part}\u2069`).join(' · ');
  }

  private dayLabel(sentAt: string): string {
    const day = new Date(sentAt).toDateString();
    const today = new Date();
    if (day === today.toDateString()) return this.t('chatToday');
    today.setDate(today.getDate() - 1);
    if (day === today.toDateString()) return this.t('chatYesterday');
    return this.format(sentAt, { weekday: 'short', day: 'numeric', month: 'short' });
  }

  private format(sentAt: string, options: Intl.DateTimeFormatOptions): string {
    return new Intl.DateTimeFormat(this.locale.isArabic() ? 'ar-AE-u-nu-latn' : 'en-GB', options).format(new Date(sentAt));
  }
}

function dayOf(message: ChatMessage): string {
  return new Date(message.sentAt).toDateString();
}
