import {
  Component,
  effect,
  ElementRef,
  forwardRef,
  inject,
  Input,
  OnDestroy,
  ViewChild,
  AfterViewInit,
  ViewEncapsulation,
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import Quill from 'quill';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { LocaleService } from '../../../core/services/locale.service';

/** What a screen reader calls each control of the toolbar. */
const CONTROL_NAMES: Record<string, AdminUiKey> = {
  '.ql-bold': 'editorBold',
  '.ql-italic': 'editorItalic',
  '.ql-underline': 'editorUnderline',
  '.ql-strike': 'editorStrike',
  '.ql-list[value="ordered"]': 'editorNumbered',
  '.ql-list[value="bullet"]': 'editorBullets',
  '.ql-link': 'editorLink',
  '.ql-clean': 'editorClean',
  '.ql-tooltip input': 'editorEnterLink',
};

@Component({
  selector: 'app-rich-text-editor',
  standalone: true,
  template: `<div #host class="rich-text-host"></div>`,
  styleUrl: './rich-text-editor.component.css',
  // The editor builds its own elements, so its styles cannot be scoped to this component.
  encapsulation: ViewEncapsulation.None,
  host: { class: 'rich-text' },
  providers: [
    {
      provide: NG_VALUE_ACCESSOR,
      useExisting: forwardRef(() => RichTextEditorComponent),
      multi: true,
    },
  ],
})
export class RichTextEditorComponent implements ControlValueAccessor, AfterViewInit, OnDestroy {
  @ViewChild('host', { static: true }) host!: ElementRef<HTMLDivElement>;
  @Input() placeholder = '';
  @Input() direction: 'ltr' | 'rtl' = 'ltr';

  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly locale = inject(LocaleService);
  private quill?: Quill;
  private pendingValue = '';
  private onChange: (value: string) => void = () => undefined;
  private onTouched: () => void = () => undefined;

  constructor() {
    effect(() => this.nameControls());
  }

  ngAfterViewInit(): void {
    this.quill = new Quill(this.host.nativeElement, {
      theme: 'snow',
      placeholder: this.placeholder,
      modules: {
        toolbar: [
          [{ header: [1, 2, 3, false] }],
          ['bold', 'italic', 'underline', 'strike'],
          [{ list: 'ordered' }, { list: 'bullet' }],
          ['link'],
          ['clean'],
        ],
      },
    });

    this.host.nativeElement.querySelector('.ql-editor')?.setAttribute('dir', this.direction);
    this.nameControls();
    if (this.pendingValue) this.show(this.pendingValue);

    this.quill.on('text-change', () => {
      this.onChange(this.html());
    });

    this.quill.on('selection-change', (range) => {
      if (!range) this.onTouched();
    });
  }

  /** Quill's own texts are English. Those it draws with CSS come from variables that are set here. */
  private nameControls(): void {
    const text = (key: AdminUiKey) => this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
    const drawn = {
      normal: text('editorNormal'),
      'heading-1': `${text('editorHeading')} 1`,
      'heading-2': `${text('editorHeading')} 2`,
      'heading-3': `${text('editorHeading')} 3`,
      'open-link': text('editorOpenLink'),
      'enter-link': text('editorEnterLink'),
      edit: text('edit'),
      save: text('save'),
      remove: text('remove'),
    };
    for (const [name, value] of Object.entries(drawn)) this.element.style.setProperty(`--editor-${name}`, JSON.stringify(value));
    for (const [control, key] of Object.entries(CONTROL_NAMES)) {
      this.element.querySelector(control)?.setAttribute('aria-label', text(key));
    }
  }

  ngOnDestroy(): void {
    this.quill = undefined;
  }

  writeValue(value: string | null): void {
    const html = value ?? '';
    if (this.quill) {
      if (this.html() !== html) this.show(html);
    } else {
      this.pendingValue = html;
    }
  }

  /**
   * Goes through Quill's converter: HTML put straight into the editor loses its bullet lists.
   * Silent, because loading a text is not an edit by staff.
   */
  private show(html: string): void {
    if (!this.quill) return;
    this.quill.setContents(this.quill.clipboard.convert({ html }), 'silent');
  }

  /** The text as normal HTML. The editor's own markup writes bullets as a numbered list. */
  private html(): string {
    if (!this.quill || this.quill.getLength() <= 1) return '';
    // Quill writes every space as &nbsp;, which stops lines from wrapping.
    const html = this.quill.getSemanticHTML().replaceAll('&nbsp;', ' ');
    const body = new DOMParser().parseFromString(html, 'text/html').body;
    // Quill opens every link in a new tab. Links inside the shop stay in the same one.
    body.querySelectorAll('a[href^="/"]').forEach((link) => {
      link.removeAttribute('target');
      link.removeAttribute('rel');
    });
    // An empty paragraph has no height on the page, so a blank line needs its line break back.
    body.querySelectorAll('p:empty').forEach((line) => line.append(document.createElement('br')));
    return body.innerHTML;
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.quill?.enable(!isDisabled);
  }
}
