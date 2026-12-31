import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminProductOption, AdminProductOptionValue, AdminProductVariant } from '../../../core/models/admin-product.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiCardComponent, UiSpinnerComponent, type UiFormError } from '../../../shared/ui';
import { variantValues } from './product-form.utils';

/** Fewer rows than this are all in view: nothing to filter. */
const FILTER_FROM = 4;

interface BulkValues {
  price: number | null;
  listPrice: number | null;
  stockQuantity: number | null;
  minimumStockAlert: number | null;
  expiryDate: string;
}
const nothing = (): BulkValues => ({ price: null, listPrice: null, stockQuantity: null, minimumStockAlert: null, expiryDate: '' });

/** Price and stock of every variant. The rows are the page's own: they are changed in place and saved with the product. */
@Component({
  selector: 'admin-product-variant-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiCardComponent, UiSpinnerComponent],
  templateUrl: './admin-product-variant-list.component.html',
  styleUrl: './admin-product-variants.css',
})
export class AdminProductVariantListComponent {
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);

  readonly variants = input.required<AdminProductVariant[]>();
  readonly options = input.required<AdminProductOption[]>();
  readonly errors = input<UiFormError[]>([]);
  readonly label = input.required<(variant: AdminProductVariant) => string>();
  readonly changed = input.required<(variant: AdminProductVariant) => boolean>();
  readonly saving = input(false);
  readonly busyId = input<number | null>(null);
  readonly uploadingId = input<number | null>(null);
  readonly save = output<AdminProductVariant>();
  readonly undo = output<AdminProductVariant>();
  readonly picture = output<{ event: Event; variant: AdminProductVariant }>();

  readonly alone = { standalone: true };
  private readonly openIds = signal<ReadonlySet<number>>(new Set());
  readonly bulkOpen = signal(false);
  bulk = nothing();

  /** Values to show; none of an option means all of them. */
  readonly picked = signal<ReadonlySet<number>>(new Set());
  /** Taken when the filter is pressed, so a row stays while its stock is typed. */
  private readonly soldOut = signal<ReadonlySet<number> | null>(null);

  readonly canFilter = computed(() => this.variants().length >= FILTER_FROM);
  readonly filterOptions = computed(() => this.options().filter((option) => option.values.length > 1));
  readonly shown = computed(() => {
    if (!this.canFilter()) return this.variants();
    const picked = this.picked();
    const soldOut = this.soldOut();
    return this.variants().filter((variant) => {
      if (soldOut && !soldOut.has(variant.id)) return false;
      const values = variantValues(variant, this.options());
      return this.options().every((option, i) => !option.values.some((v) => picked.has(v.id)) || (!!values[i] && picked.has(values[i]!.id)));
    });
  });

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  say(key: AdminUiKey, count: number): string {
    return this.t(key).replace('{count}', String(count));
  }

  valueLabel(value: AdminProductOptionValue): string {
    return this.locale.pick(value.value, value.valueAr);
  }

  // Rows change in place, so these are read at each drawing.
  units(): number {
    return this.variants().reduce((sum, v) => sum + (v.stockQuantity || 0), 0);
  }

  soldOutCount(): number {
    return this.variants().filter((v) => !v.stockQuantity).length;
  }

  isLow(variant: AdminProductVariant): boolean {
    return !!variant.stockQuantity && variant.stockQuantity <= (variant.minimumStockAlert ?? 0);
  }

  discount(variant: AdminProductVariant): number {
    return variant.listPrice && variant.price < variant.listPrice ? Math.round((1 - variant.price / variant.listPrice) * 100) : 0;
  }

  error(field: string, variant: AdminProductVariant): boolean {
    return this.errors().some((e) => e.fieldId === `v-${field}-${variant.id}`);
  }

  /** A field with an error is never hidden. */
  isOpen(variant: AdminProductVariant): boolean {
    return this.openIds().has(variant.id) || this.error('min', variant);
  }

  toggle(variant: AdminProductVariant): void {
    this.openIds.update((ids) => this.flip(ids, variant.id));
  }

  pick(value: AdminProductOptionValue): void {
    this.picked.update((ids) => this.flip(ids, value.id));
  }

  onlySoldOut(): boolean {
    return this.soldOut() !== null;
  }

  toggleSoldOut(): void {
    this.soldOut.update((now) => (now ? null : new Set(this.variants().filter((v) => !v.stockQuantity).map((v) => v.id))));
  }

  isFiltered(): boolean {
    return this.picked().size > 0 || this.onlySoldOut();
  }

  showAll(): void {
    this.picked.set(new Set());
    this.soldOut.set(null);
  }

  hasBulk(): boolean {
    return Object.values(this.bulk).some((value) => value !== null && value !== '');
  }

  /** Puts what is filled in into every row shown; the rest of each row stays. */
  applyBulk(): void {
    if (!this.hasBulk()) return;
    const { price, listPrice, stockQuantity, minimumStockAlert, expiryDate } = this.bulk;
    for (const variant of this.shown()) {
      if (price !== null) variant.price = price;
      if (listPrice !== null) variant.listPrice = listPrice;
      if (stockQuantity !== null) variant.stockQuantity = stockQuantity;
      if (minimumStockAlert !== null) variant.minimumStockAlert = minimumStockAlert;
      if (expiryDate) variant.expiryDate = expiryDate;
    }
    this.bulk = nothing();
    this.bulkOpen.set(false);
  }

  private flip(ids: ReadonlySet<number>, id: number): ReadonlySet<number> {
    const next = new Set(ids);
    if (!next.delete(id)) next.add(id);
    return next;
  }
}
