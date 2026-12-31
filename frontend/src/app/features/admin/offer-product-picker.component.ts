import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, TemplateRef, computed, contentChild, inject, input, output, signal, viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { map, of } from 'rxjs';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { AdminProductListItem, AdminProductVariant } from '../../core/models/admin-product.models';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { AdminProductService } from '../../core/services/admin-product.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { LatestRequest } from '../../core/utils/list-query';
import { UiSpinnerComponent } from '../../shared/ui';
import { UiToastService } from '../../shared/ui/ui-toast.service';

const SEARCH_AFTER_MS = 250;

/** A product in an offer, or one variant of it. */
export interface OfferProduct {
  productId: number;
  productVariantId?: number;
}

/**
 * Finds a product to add to a flash sale or combo and, when it has variants, one of them.
 * The `<ng-template>` inside holds what the offer asks about it; it shows under the open product.
 */
@Component({
  selector: 'admin-offer-product-picker',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, IwnCurrencyPipe, NgTemplateOutlet, UiSpinnerComponent],
  templateUrl: './offer-product-picker.component.html',
  styleUrl: './offer-products.css',
})
export class OfferProductPickerComponent {
  private readonly productsApi = inject(AdminProductService);
  private readonly catalogue = inject(CatalogueService);
  private readonly toast = inject(UiToastService);
  readonly locale = inject(LocaleService);

  /** What the offer already holds, so that nothing is offered twice. */
  readonly taken = input<OfferProduct[]>([]);
  /** Name of the choice that is not one variant. */
  readonly anyVariant = input<AdminUiKey>('allVariants');
  readonly busy = input(false);
  /** Another product or variant is open: its price is known now. */
  readonly choice = output<void>();

  readonly fields = contentChild(TemplateRef);
  readonly alone = { standalone: true };

  private readonly searchBox = viewChild.required<ElementRef<HTMLInputElement>>('searchBox');
  private readonly searches = new LatestRequest();
  private readonly details = new LatestRequest();
  private timer: ReturnType<typeof setTimeout> | undefined;

  readonly term = signal('');
  readonly searching = signal(false);
  /** null until the first answer to what is typed. */
  readonly found = signal<AdminProductListItem[] | null>(null);
  /** The open product. */
  readonly chosen = signal<AdminProductListItem | null>(null);
  /** null while they load. */
  readonly variants = signal<AdminProductVariant[] | null>(null);
  readonly variantId = signal<number | null>(null);

  /** The price today; without one variant the cheapest one's, as the offer holds for that one too. */
  readonly normalPrice = computed(() => {
    const product = this.chosen();
    const variants = this.variants() ?? [];
    if (!product) return 0;
    if (!variants.length) return product.price;
    return variants.find((v) => v.id === this.variantId())?.price ?? Math.min(...variants.map((v) => v.price));
  });
  /** The dearest variant's price when the choice covers variants of different prices. */
  readonly dearestPrice = computed(() => {
    const dearest = Math.max(0, ...(this.variants() ?? []).map((v) => v.price));
    return this.variantId() === null && dearest > this.normalPrice() ? dearest : null;
  });
  /** What to add, or null when it is not ready or already in the offer. */
  readonly product = computed<OfferProduct | null>(() => {
    const product = this.chosen();
    if (!product || !this.variants() || this.isTaken(product.id, this.variantId())) return null;
    return { productId: product.id, productVariantId: this.variantId() ?? undefined };
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  picture(url: string | undefined): string {
    return url ? this.catalogue.resolveImageUrl(url, 56) : '';
  }

  focus(): void {
    this.searchBox().nativeElement.focus();
  }

  search(term: string): void {
    this.term.set(term);
    this.close();
    clearTimeout(this.timer);
    if (!term.trim()) {
      // Also drops an answer that is still on its way.
      this.searches.run(of(null), { next: () => this.found.set(null) });
      this.searching.set(false);
      return;
    }
    this.searching.set(true);
    this.timer = setTimeout(() => {
      this.searches.run(this.productsApi.list({ search: term.trim(), pageSize: 20 }), {
        next: (res) => {
          this.found.set(res.items);
          this.searching.set(false);
        },
        error: (err: unknown) => {
          this.searching.set(false);
          this.toast.failure(err, this.t('loadProductsError'));
        },
      });
    }, SEARCH_AFTER_MS);
  }

  isTaken(productId: number, variantId: number | null): boolean {
    return this.taken().some((item) => item.productId === productId && (item.productVariantId ?? null) === variantId);
  }

  /** A product with variants can be in the offer several times. */
  isDone(product: AdminProductListItem): boolean {
    return product.productType !== 'Variable' && this.isTaken(product.id, null);
  }

  toggle(product: AdminProductListItem): void {
    if (this.chosen()?.id === product.id) {
      this.close();
      return;
    }
    this.chosen.set(product);
    this.variantId.set(null);
    this.variants.set(null);
    this.details.run(product.productType === 'Variable' ? this.productsApi.get(product.id).pipe(map((detail) => detail.variants)) : of([]), {
      next: (variants) => {
        this.variants.set(variants.filter((v) => !v.isDeleted));
        const free = [null, ...this.variants()!.map((v) => v.id)].find((id) => !this.isTaken(product.id, id));
        this.setVariant(free ?? null);
      },
      error: (err: unknown) => {
        this.close();
        this.toast.failure(err, this.t('loadProductsError'));
      },
    });
  }

  setVariant(id: number | null): void {
    this.variantId.set(id);
    this.choice.emit();
  }

  close(): void {
    // Also drops variants that are still on their way.
    this.details.run(of(null), { next: () => this.chosen.set(null) });
  }

  /** Call after adding. The search stays; after one variant the next one that is not in the offer can open. */
  added(product: OfferProduct, openNext: boolean): void {
    if (this.chosen()?.id !== product.productId) return;
    // `taken` still lacks the one just added: it arrives with the next check of the page.
    const isFree = (id: number) => id !== product.productVariantId && !this.isTaken(product.productId, id);
    const next = openNext && product.productVariantId ? this.variants()?.find((v) => isFree(v.id)) : undefined;
    if (next) this.setVariant(next.id);
    else this.close();
  }

  variantLabel(variant: AdminProductVariant): string {
    return variant.variantName || variant.sku || `#${variant.id}`;
  }
}
