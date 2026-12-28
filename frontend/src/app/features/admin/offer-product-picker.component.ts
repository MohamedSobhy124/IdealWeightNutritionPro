import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { AdminProductListItem, AdminProductVariant } from '../../core/models/admin-product.models';
import { AdminProductService } from '../../core/services/admin-product.service';
import { LocaleService } from '../../core/services/locale.service';
import { LatestRequest } from '../../core/utils/list-query';
import { UiFormFieldComponent } from '../../shared/ui';
import { UiToastService } from '../../shared/ui/ui-toast.service';

/** A product in an offer, or one variant of it. */
export interface OfferProduct {
  productId: number;
  productVariantId?: number;
}

/** Finds a product to add to a flash sale or combo. For a product with variants, staff can name one. */
@Component({
  selector: 'admin-offer-product-picker',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiFormFieldComponent],
  template: `
    <ui-form-field [label]="t('searchProductsPlaceholder')">
      <input class="ui-input" type="search" [(ngModel)]="term" name="productSearch" (ngModelChange)="search()" autocomplete="off" />
    </ui-form-field>

    @if (results().length > 0) {
      <ul class="m-0 mt-3 list-none divide-y divide-ink-100 rounded-xl border border-ink-200 p-0">
        @for (product of results(); track product.id) {
          <li class="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm">
            <span class="min-w-0 flex-1">{{ title(product) }} <small class="text-ink-400">#{{ product.id }}</small></span>
            @if (chosen()?.id === product.id) {
              <select
                class="ui-select !w-auto min-w-[12rem] max-w-full"
                [attr.aria-label]="t('variant') + ': ' + title(product)"
                [(ngModel)]="variantId"
                [name]="'variant-' + product.id"
              >
                <option [ngValue]="null" [disabled]="isTaken(product.id, null)">{{ t(anyVariant()) }}</option>
                @for (variant of variants(); track variant.id) {
                  <option [ngValue]="variant.id" [disabled]="isTaken(product.id, variant.id)">{{ variant.variantName || variant.sku || '#' + variant.id }}</option>
                }
              </select>
            }
            @if (product.productType === 'Variable' && chosen()?.id !== product.id) {
              <button type="button" class="ui-btn-secondary ui-btn-sm" (click)="choose(product)" [disabled]="busy()">{{ t('chooseVariant') }}</button>
            } @else {
              <button type="button" class="ui-btn-secondary ui-btn-sm" (click)="emit(product)" [disabled]="busy()">{{ t('add') }}</button>
            }
          </li>
        }
      </ul>
    }
  `,
})
export class OfferProductPickerComponent {
  private readonly productsApi = inject(AdminProductService);
  private readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly latest = new LatestRequest();

  /** What the offer already holds, so that nothing is offered twice. */
  readonly taken = input<OfferProduct[]>([]);
  /** Name of the choice that is not one variant. */
  readonly anyVariant = input<AdminUiKey>('allVariants');
  readonly busy = input(false);
  readonly add = output<OfferProduct>();

  private readonly found = signal<AdminProductListItem[]>([]);
  /** The product whose variants are listed. */
  readonly chosen = signal<AdminProductListItem | null>(null);
  readonly variants = signal<AdminProductVariant[]>([]);
  term = '';
  variantId: number | null = null;

  /** A product without variants leaves the list once it was added. */
  readonly results = computed(() =>
    this.found().filter((product) => product.productType === 'Variable' || !this.isTaken(product.id, null)),
  );

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  title(product: AdminProductListItem): string {
    return this.locale.pick(product.title, product.titleAr);
  }

  isTaken(productId: number, variantId: number | null): boolean {
    return this.taken().some((item) => item.productId === productId && (item.productVariantId ?? null) === variantId);
  }

  search(): void {
    const term = this.term.trim();
    this.chosen.set(null);
    if (!term) this.found.set([]);
    else {
      this.latest.run(this.productsApi.list({ search: term, pageSize: 20 }), {
        next: (res) => this.found.set(res.items),
        error: (err: unknown) => this.toast.failure(err, this.t('loadProductsError')),
      });
    }
  }

  choose(product: AdminProductListItem): void {
    this.latest.run(this.productsApi.get(product.id), {
      next: (detail) => {
        this.variants.set(detail.variants.filter((variant) => !variant.isDeleted));
        const free = [null, ...this.variants().map((variant) => variant.id)].find((id) => !this.isTaken(product.id, id));
        this.variantId = free ?? null;
        this.chosen.set(product);
      },
      error: (err: unknown) => this.toast.failure(err, this.t('loadProductsError')),
    });
  }

  emit(product: AdminProductListItem): void {
    const variantId = this.chosen()?.id === product.id ? this.variantId : null;
    this.add.emit({ productId: product.id, productVariantId: variantId ?? undefined });
  }

  /** Ready for the next product. */
  clear(): void {
    this.term = '';
    this.found.set([]);
    this.chosen.set(null);
  }
}
