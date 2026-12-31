import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { concat, finalize, tap } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminProductOption, AdminProductOptionValue, AdminProductVariant } from '../../../core/models/admin-product.models';
import { AdminProductService } from '../../../core/services/admin-product.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiCardComponent, UiSpinnerComponent } from '../../../shared/ui';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { missingVariants, splitValues } from './product-form.utils';

/** Mirrors the limit of the API. */
const MAX_VARIANTS = 200;

const nextOrder = (list: { displayOrder: number }[]): number => Math.max(-1, ...list.map((item) => item.displayOrder)) + 1;
const same = (a: string, b: string): boolean => a.trim().toLowerCase() === b.trim().toLowerCase();

/** What a customer chooses (size, flavour) and the values of each. Everything here is saved at once. */
@Component({
  selector: 'admin-product-options',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiCardComponent, UiSpinnerComponent],
  templateUrl: './admin-product-options.component.html',
  styleUrl: './admin-product-variants.css',
})
export class AdminProductOptionsComponent {
  private readonly productsApi = inject(AdminProductService);
  private readonly confirm = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly locale = inject(LocaleService);

  readonly productId = input.required<number>();
  readonly options = model.required<AdminProductOption[]>();
  readonly variants = input.required<AdminProductVariant[]>();
  readonly creating = input(false);
  /** Create the variants that are missing. */
  readonly create = output<void>();
  /** An option or value is gone, and with it the variants that used it. */
  readonly removed = output<void>();

  readonly alone = { standalone: true };
  readonly busy = signal(false);
  readonly ownOpen = signal(false);
  name = '';
  nameAr = '';
  /** What is typed for each option, by its id. */
  readonly typed: Record<number, { en: string; ar: string }> = {};

  private readonly presets = [
    { name: 'Size', nameAr: 'الحجم' },
    { name: 'Flavor', nameAr: 'النكهة' },
    { name: 'Color', nameAr: 'اللون' },
    { name: 'Servings', nameAr: 'عدد الحصص' },
  ];
  readonly suggestions = computed(() => this.presets.filter((p) => !this.options().some((o) => same(o.name, p.name))));

  readonly missing = computed(() => missingVariants(this.variants(), this.options()));
  readonly withoutValues = computed(() => this.options().find((option) => !option.values.length));
  readonly total = computed(() => this.options().reduce((total, option) => total * option.values.length, 1));
  readonly tooMany = computed(() => this.total() > MAX_VARIANTS);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  say(key: AdminUiKey, values: Record<string, string | number>): string {
    return Object.entries(values).reduce((text, [name, value]) => text.replace(`{${name}}`, String(value)), this.t(key));
  }

  label(item: { name: string; nameAr: string }): string {
    return this.locale.pick(item.name, item.nameAr);
  }

  valueLabel(value: AdminProductOptionValue): string {
    return this.locale.pick(value.value, value.valueAr);
  }

  text(option: AdminProductOption): { en: string; ar: string } {
    return (this.typed[option.id] ??= { en: '', ar: '' });
  }

  openOwn(): void {
    this.ownOpen.set(true);
    this.focus('po-own-en');
  }

  addOwn(): void {
    const own = { name: this.name.trim(), nameAr: this.nameAr.trim() };
    if (!own.name || !own.nameAr) {
      this.toast.error(this.t('optionRequiredFields'));
      return;
    }
    this.addOption(own);
  }

  addOption(option: { name: string; nameAr: string }): void {
    this.busy.set(true);
    this.productsApi
      .addOption(this.productId(), { ...option, displayOrder: nextOrder(this.options()) })
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: (added) => {
          this.options.update((list) => [...list, added]);
          this.name = this.nameAr = '';
          this.ownOpen.set(false);
          this.focus(`po-en-${added.id}`);
        },
        error: (err: unknown) => this.toast.failure(err, this.t('actionFailed')),
      });
  }

  /** Enter goes on to the Arabic field, and from there adds. */
  onEnter(event: Event, option: AdminProductOption): void {
    event.preventDefault();
    const { en, ar } = this.text(option);
    if (en.trim() && !ar.trim() && /\p{L}/u.test(en)) this.focus(`po-ar-${option.id}`);
    else this.addValues(option);
  }

  addValues(option: AdminProductOption): void {
    if (this.busy()) return;
    const typed = this.text(option);
    const english = splitValues(typed.en);
    // Plain numbers read the same in both languages.
    const arabic = splitValues(typed.ar || (/\p{L}/u.test(typed.en) ? '' : typed.en));
    if (!english.length || !arabic.length) {
      this.toast.error(this.t('optionValueRequiredFields'));
      return;
    }
    if (english.length !== arabic.length) {
      this.toast.error(this.say('optionValuesUneven', { en: english.length, ar: arabic.length }));
      return;
    }
    const fresh = english
      .map((value, i) => ({ value, valueAr: arabic[i] }))
      .filter(({ value }, i) => !option.values.some((v) => same(v.value, value)) && english.findIndex((other) => same(other, value)) === i);
    if (!fresh.length) {
      this.toast.error(this.t('optionValueExists'));
      return;
    }

    const first = nextOrder(option.values);
    this.busy.set(true);
    // One after the other, so they keep the order they were typed in.
    concat(
      ...fresh.map((value, i) =>
        this.productsApi.addOptionValue(this.productId(), option.id, { ...value, displayOrder: first + i }).pipe(
          tap((added) =>
            this.options.update((list) => list.map((o) => (o.id === option.id ? { ...o, values: [...o.values, added] } : o))),
          ),
        ),
      ),
    )
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        complete: () => {
          this.typed[option.id] = { en: '', ar: '' };
          this.focus(`po-en-${option.id}`);
        },
        error: (err: unknown) => this.toast.failure(err, this.t('actionFailed')),
      });
  }

  async removeOption(option: AdminProductOption): Promise<void> {
    const message = `${this.label(option)} (${option.values.length} ${this.t('values')}). ${this.t('deleteOptionHint')}`;
    if (!(await this.confirm.danger(this.t('confirmDeleteOption'), message, this.t('delete')))) return;
    this.busy.set(true);
    this.productsApi
      .deleteOption(this.productId(), option.id)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({ next: () => this.removed.emit(), error: (err: unknown) => this.toast.failure(err, this.t('actionFailed')) });
  }

  async removeValue(option: AdminProductOption, value: AdminProductOptionValue): Promise<void> {
    const message = `“${this.valueLabel(value)}” · ${this.label(option)}. ${this.t('deleteOptionValueHint')}`;
    if (!(await this.confirm.danger(this.t('confirmDeleteOptionValue'), message, this.t('delete')))) return;
    this.busy.set(true);
    this.productsApi
      .deleteOptionValue(this.productId(), value.id)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({ next: () => this.removed.emit(), error: (err: unknown) => this.toast.failure(err, this.t('actionFailed')) });
  }

  /** After the next drawing, as the field may be new. */
  private focus(id: string): void {
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>(`#${id}`)?.focus());
  }
}
