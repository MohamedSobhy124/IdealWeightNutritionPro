import { isPlatformBrowser } from '@angular/common';
import { DestroyRef, PLATFORM_ID, Signal, inject, signal } from '@angular/core';
import { NgForm } from '@angular/forms';
import { discardChangesQuestion } from '../../core/guards/unsaved-changes.guard';
import { LocaleService } from '../../core/services/locale.service';
import { UiConfirmService } from '../../shared/ui/ui-confirm.service';

/**
 * The form in the side panel (or dialog) of a list page. Closing it, leaving the page or closing
 * the tab asks first when something was typed. Create it in a field, after `viewChild(NgForm)`.
 */
export class FormPanel {
  private readonly confirm = inject(UiConfirmService);
  private readonly locale = inject(LocaleService);

  readonly open = signal(false);

  constructor(private readonly form: Signal<NgForm | undefined>) {
    if (!isPlatformBrowser(inject(PLATFORM_ID))) return;
    const warn = (event: BeforeUnloadEvent) => {
      if (this.dirty()) event.preventDefault();
    };
    window.addEventListener('beforeunload', warn);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', warn));
  }

  dirty(): boolean {
    return this.open() && !!this.form()?.dirty;
  }

  show(): void {
    this.form()?.form.markAsPristine();
    this.open.set(true);
  }

  /** Closes without a question: the form was saved. */
  hide(): void {
    this.form()?.form.markAsPristine();
    this.open.set(false);
  }

  async cancel(): Promise<void> {
    if (this.dirty() && !(await this.confirm.ask(discardChangesQuestion(this.locale)))) return;
    this.hide();
  }
}
