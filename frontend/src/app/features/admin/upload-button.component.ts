import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { UiSpinnerComponent } from '../../shared/ui';

/** Chooses one picture. The browser's own file field looks different everywhere and speaks its own language. */
@Component({
  selector: 'admin-upload-button',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [UiSpinnerComponent],
  template: `
    <label class="ui-btn-secondary admin-upload" [class.opacity-60]="busy()">
      @if (busy()) {
        <ui-spinner size="sm" [label]="label()" />
      } @else {
        <span class="material-icons !text-[18px]" aria-hidden="true">upload</span>
      }
      {{ label() }}
      <input type="file" accept="image/*" class="sr-only" [disabled]="busy()" (change)="choose($event)" />
    </label>
  `,
})
export class UploadButtonComponent {
  readonly label = input.required<string>();
  readonly busy = input(false);
  readonly picked = output<File>();

  choose(event: Event): void {
    const field = event.target as HTMLInputElement;
    const file = field.files?.[0];
    // Emptied, so the same file can be chosen again after a failure.
    field.value = '';
    if (file) this.picked.emit(file);
  }
}
