import { ChangeDetectionStrategy, Component, ElementRef, inject, input, model, output, viewChild } from '@angular/core';
import { UI } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';

/** The field for a new message. Enter sends, Shift and Enter starts a new line. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-chat-composer',
  standalone: true,
  template: `
    <div class="composer">
      <textarea
        #field
        rows="1"
        dir="auto"
        maxlength="1000"
        [value]="text()"
        (input)="text.set(field.value); typing.emit()"
        (keydown.enter)="enter($event)"
        [placeholder]="label()"
        [attr.aria-label]="label()"
      ></textarea>
      <button type="button" (click)="submit()" [disabled]="!text().trim()" [attr.aria-label]="sendLabel()">
        <span class="material-icons rtl:-scale-x-100" aria-hidden="true">send</span>
      </button>
    </div>
  `,
  styles: `
    .composer { display: flex; align-items: flex-end; gap: 0.5rem; padding: 0.75rem; border-top: 1px solid var(--border); background: var(--surface-raised); }
    textarea {
      flex: 1; min-width: 0; min-height: 2.875rem; max-height: 8rem; field-sizing: content; resize: none;
      padding: 0.65rem 0.9rem; border: 1px solid var(--border); border-radius: 14px;
      background: rgb(var(--rgb-ink-50)); color: rgb(var(--rgb-ink-900)); font: inherit; font-size: 1rem; line-height: 1.4;
    }
    textarea::placeholder { color: rgb(var(--rgb-ink-500)); }
    textarea:focus-visible { outline: 2px solid rgb(var(--rgb-brand-400)); outline-offset: 0; }
    button {
      flex: none; display: grid; place-items: center; width: 2.875rem; height: 2.875rem; padding: 0; border: 0; border-radius: 14px;
      background: rgb(var(--rgb-brand-solid)); color: #fff; cursor: pointer; transition: background 0.15s ease, opacity 0.15s ease;
    }
    button:hover:not(:disabled) { background: rgb(var(--rgb-brand-solid-hover)); }
    button:disabled { opacity: 0.45; cursor: default; }
    button:focus-visible { outline: 3px solid rgb(var(--rgb-brand-300)); outline-offset: 2px; }
    .material-icons { font-size: 1.3rem; }
  `,
})
export class ChatComposerComponent {
  private readonly locale = inject(LocaleService);
  private readonly field = viewChild.required<ElementRef<HTMLTextAreaElement>>('field');

  readonly label = input.required<string>();
  readonly text = model('');
  readonly typing = output<void>();
  readonly send = output<string>();

  sendLabel(): string {
    return this.locale.pick(UI.chatSend.en, UI.chatSend.ar);
  }

  focus(): void {
    this.field().nativeElement.focus();
  }

  enter(event: Event): void {
    const key = event as KeyboardEvent;
    // While an input method is composing a word, Enter only confirms it.
    if (key.shiftKey || key.isComposing) return;
    key.preventDefault();
    this.submit();
  }

  submit(): void {
    const text = this.text().trim();
    if (!text) return;
    this.send.emit(text);
    this.text.set('');
    this.focus();
  }
}
