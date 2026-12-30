import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { CustomerChatService } from '../../core/services/customer-chat.service';
import { LocaleService } from '../../core/services/locale.service';

/** Opens the live chat. It stands across from the WhatsApp and call buttons, at the same height. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-chat-button',
  standalone: true,
  template: `
    <button
      type="button"
      id="chat-button"
      class="chat-button"
      (click)="chat.open.set(!chat.open())"
      [attr.aria-expanded]="chat.open()"
      [attr.aria-label]="chat.unread() ? t('chatOpen') + '. ' + t('chatUnread') + ' ' + chat.unread() : t('chatOpen')"
    >
      <span class="material-icons" aria-hidden="true">forum</span>
      @if (chat.unread(); as count) {
        <span class="chat-button__count" aria-hidden="true">{{ count > 9 ? '9+' : count }}</span>
      }
      <span class="chat-button__tip" aria-hidden="true">{{ t('chatOpen') }}</span>
    </button>
  `,
  styles: `
    :host {
      position: fixed; bottom: inherit;
      inset-inline-start: max(1rem, env(safe-area-inset-inline-start, env(safe-area-inset-left)));
      transition: margin-bottom 0.25s ease;
    }
    /* Above the supplement finder, which stands in the same corner on the home and shop pages. */
    :host-context(body:has(app-finder-launcher .fl)) { margin-bottom: 4rem; }
    @media (prefers-reduced-motion: reduce) { :host { transition: none; } }
    .chat-button {
      position: relative; display: flex; align-items: center; justify-content: center;
      width: 2.75rem; height: 2.75rem; padding: 0; border: 0; border-radius: 50%; cursor: pointer;
      background: var(--grad-brand); color: #fff; box-shadow: 0 4px 14px rgb(var(--rgb-brand-solid) / 0.45);
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    .chat-button:hover { transform: scale(1.06); box-shadow: 0 6px 18px rgb(var(--rgb-brand-solid) / 0.55); }
    .chat-button:focus-visible { outline: 3px solid rgb(var(--rgb-brand-300)); outline-offset: 2px; }
    .material-icons { font-size: 1.4rem; }
    .chat-button__count {
      position: absolute; top: -0.3rem; inset-inline-end: -0.3rem; min-width: 1.35rem; height: 1.35rem; padding: 0 0.3rem;
      display: grid; place-items: center; border-radius: 999px; border: 2px solid var(--surface);
      background: rgb(var(--rgb-danger-solid)); color: #fff; font-size: 0.72rem; font-weight: 700; line-height: 1;
    }
    .chat-button__tip {
      position: absolute; inset-inline-start: calc(100% + 0.75rem); padding: 0.4rem 0.65rem; border-radius: var(--radius-sm);
      background: var(--contact-panel); color: #fff; font-size: 0.85rem; white-space: nowrap;
      opacity: 0; pointer-events: none; transition: opacity 0.2s ease;
    }
    .chat-button:hover .chat-button__tip { opacity: 1; }
    @media (min-width: 1024px) {
      .chat-button { width: 3.5rem; height: 3.5rem; }
      .material-icons { font-size: 1.65rem; }
    }
  `,
})
export class ChatButtonComponent {
  readonly chat = inject(CustomerChatService);
  private readonly locale = inject(LocaleService);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
