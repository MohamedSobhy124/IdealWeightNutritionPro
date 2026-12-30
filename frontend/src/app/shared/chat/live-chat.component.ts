import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CustomerChatService } from '../../core/services/customer-chat.service';
import { ChatWindowComponent } from './chat-window.component';

/** Loads the chat window the first time it is opened. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-live-chat',
  standalone: true,
  imports: [ChatWindowComponent],
  template: `
    @defer (when chat.open()) {
      @if (chat.open()) {
        <app-chat-window />
      }
    }
  `,
})
export class LiveChatComponent {
  readonly chat = inject(CustomerChatService);

  constructor() {
    // The link in the email about a reply.
    if (new URLSearchParams(location.search).get('chat') === 'open') this.chat.open.set(true);
  }
}
