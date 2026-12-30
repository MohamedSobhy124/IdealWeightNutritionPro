import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { CustomerChatService } from '../../core/services/customer-chat.service';
import { LocaleService } from '../../core/services/locale.service';
import { WhatsAppService } from '../../core/services/whatsapp.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { newClientId } from '../../core/utils/chat-messages';
import { ChatComposerComponent } from './chat-composer.component';
import { ChatLogComponent } from './chat-log.component';

/** The customer's chat: a card in the corner, the whole screen on phones. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-chat-window',
  standalone: true,
  imports: [A11yModule, FormsModule, ChatLogComponent, ChatComposerComponent],
  templateUrl: './chat-window.component.html',
  styleUrl: './chat-window.component.css',
  host: { '(document:keydown.escape)': 'close()' },
})
export class ChatWindowComponent {
  readonly chat = inject(CustomerChatService);
  private readonly locale = inject(LocaleService);
  private readonly whatsapp = inject(WhatsAppService);

  /** Then the page behind is covered, and the keyboard must not reach it. */
  readonly fullScreen = signal(matchMedia('(max-width: 639px)').matches);

  readonly name = signal('');
  readonly contact = signal('');
  readonly question = signal('');
  readonly error = signal<string | null>(null);
  readonly starting = signal(false);
  readonly loadingOlder = signal(false);
  /** One number for the first message, so that pressing the button again does not send it twice. */
  private startId = { text: '', id: '' };

  private readonly settings = toSignal(this.whatsapp.getSettings());
  readonly whatsappUrl = computed(() => {
    const settings = this.settings();
    return settings?.enabled && settings.phoneNumber
      ? this.whatsapp.buildChatUrl(settings.phoneNumber, this.locale.pick(settings.defaultMessage, settings.defaultMessageAr))
      : null;
  });

  readonly title = computed(() => {
    if (this.chat.started() || !this.chat.loaded()) return this.t('chatTitle');
    return this.t(this.chat.staffOnline() ? 'chatHello' : 'chatLeaveMessage');
  });
  readonly status = computed(() => {
    if (this.chat.staffOnline()) return this.t('chatOnline');
    return this.t(this.chat.started() ? 'chatOffline' : 'chatNobodyOnline');
  });
  readonly intro = computed(() => {
    if (this.chat.staffOnline()) return this.t('chatOnlineIntro');
    return this.t(this.chat.signedIn() ? 'chatOfflineIntroAccount' : 'chatOfflineIntro');
  });

  constructor() {
    const phone = matchMedia('(max-width: 639px)');
    const root = document.documentElement;
    const fit = () => {
      this.fullScreen.set(phone.matches);
      root.style.overflow = phone.matches ? 'hidden' : '';
    };
    fit();
    phone.addEventListener('change', fit);
    inject(DestroyRef).onDestroy(() => {
      phone.removeEventListener('change', fit);
      root.style.overflow = '';
    });
    afterNextRender(() => document.getElementById('chat-close')?.focus({ preventScroll: true }));
  }

  close(): void {
    this.chat.open.set(false);
    document.getElementById('chat-button')?.focus({ preventScroll: true });
  }

  async start(): Promise<void> {
    if (this.starting()) return;
    const guest = !this.chat.signedIn();
    const name = this.name().trim();
    const contact = this.contact().trim();
    const text = this.question().trim();
    const isEmail = contact.includes('@');
    if (guest && !name) return this.error.set(this.t('chatNameNeeded'));
    if (guest && contact && !(isEmail ? /^\S+@\S+\.\S+$/ : /^[+\d][\d\s()-]{6,28}$/).test(contact)) {
      return this.error.set(this.t('chatContactWrong'));
    }
    if (!text) return this.error.set(this.t('chatQuestionNeeded'));

    if (this.startId.text !== text) this.startId = { text, id: newClientId() };
    this.error.set(null);
    this.starting.set(true);
    try {
      await this.chat.start(
        guest ? { name, text, ...(contact ? (isEmail ? { email: contact } : { phone: contact }) : {}) } : { text },
        this.startId.id,
      );
    } catch (error) {
      this.error.set(apiErrorMessage(error, this.t('chatFailed')));
    } finally {
      this.starting.set(false);
    }
  }

  older(): void {
    this.loadingOlder.set(true);
    this.chat.loadOlder().subscribe({
      next: () => this.loadingOlder.set(false),
      error: () => this.loadingOlder.set(false),
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
