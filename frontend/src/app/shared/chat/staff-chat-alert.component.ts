import { ChangeDetectionStrategy, Component, DestroyRef, booleanAttribute, inject, input, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { AdminChatService } from '../../core/services/admin-chat.service';
import { LocaleService } from '../../core/services/locale.service';

/** Tells staff how many chats wait for an answer, in the top bar of the admin area and of the shop. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-staff-chat-alert',
  standalone: true,
  imports: [RouterLink],
  template: `
    <a
      id="staff-chat-alert"
      routerLink="/admin/live-chat"
      class="ui-btn-icon relative no-underline"
      [class.is-new]="unread()"
      [attr.aria-label]="unread() ? t('liveChatNew') + ': ' + unread() : t('navLiveChat')"
      [title]="t(unread() ? 'liveChatNew' : 'navLiveChat')"
    >
      <span class="material-icons !text-[22px]" aria-hidden="true">{{ unread() ? 'mark_unread_chat_alt' : 'chat_bubble_outline' }}</span>
      @if (unread(); as count) {
        <span
          class="absolute -top-0.5 -end-0.5 inline-flex min-w-[18px] items-center justify-center rounded-full bg-danger-solid px-1 text-[10px] font-bold leading-[18px] text-white ring-2 ring-surface"
          aria-hidden="true"
          >{{ count > 99 ? '99+' : count }}</span
        >
      }
    </a>
    <span class="sr-only" role="status">{{ unread() ? t('liveChatNew') + ': ' + unread() : '' }}</span>
  `,
  styles: `
    :host { position: relative; display: inline-flex; }

    /* A customer is waiting for an answer. */
    .is-new {
      background: rgb(var(--rgb-danger-soft));
      color: rgb(var(--rgb-danger-fg));
    }

    .is-new .material-icons {
      animation: chat-alert 2.4s ease-in-out infinite;
    }

    @keyframes chat-alert {
      0%, 30%, 100% { transform: rotate(0); }
      5%, 15% { transform: rotate(-14deg); }
      10%, 20% { transform: rotate(14deg); }
    }

    @media (prefers-reduced-motion: reduce) {
      .is-new .material-icons {
        animation: none;
      }
    }
  `,
})
export class StaffChatAlertComponent implements OnInit {
  private readonly chats = inject(AdminChatService);
  private readonly locale = inject(LocaleService);
  private readonly destroyRef = inject(DestroyRef);

  /** In the shop nothing else looks for new messages. */
  readonly inShop = input(false, { transform: booleanAttribute });
  readonly unread = this.chats.unread;

  ngOnInit(): void {
    if (this.inShop()) this.destroyRef.onDestroy(this.chats.watchFromShop());
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }
}
