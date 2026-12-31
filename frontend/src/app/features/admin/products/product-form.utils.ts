import { AdminProductOption, AdminProductOptionValue, AdminProductVariant } from '../../../core/models/admin-product.models';

/** Limits mirrored from the API (AdminProductService). */
export const SLUG_MAX_LENGTH = 100;
export const TITLE_AR_MAX_LENGTH = 500;

/**
 * Client-side preview of the slug the API will generate from a title. The server stays the
 * source of truth: it normalises again and adds a suffix when the slug is already taken.
 */
export function previewSlug(text: string): string {
  // Mirrors UrlSlugHelper.GenerateSlug: whitespace and punctuation become hyphens,
  // any other non letter/number character is dropped (Arabic letters are kept).
  return text
    .toLowerCase()
    .trim()
    .normalize('NFKD')
    .replace(/\p{M}/gu, '')
    .replace(/\s+/g, '-')
    .replace(/[,.;:!?()[\]{}"'`~@#$%^&*+=|\\/<>_]/g, '-')
    .replace(/[^\p{L}\p{N}-]/gu, '')
    .replace(/-+/g, '-')
    .replace(/^-|-$/g, '')
    .slice(0, SLUG_MAX_LENGTH)
    .replace(/-+$/g, '');
}

/** The stock part of a save: nothing when staff did not touch it, so a sale made meanwhile is never undone. */
export function stockEdit(seen: number | undefined, edited: number): { stockQuantity?: number; expectedStockQuantity?: number } {
  return edited === seen ? {} : { stockQuantity: edited, expectedStockQuantity: seen };
}

/** The value a variant has for each option, or undefined. The API only sends its English name: "Size: 1kg / Flavor: Vanilla". */
export function variantValues(variant: AdminProductVariant, options: AdminProductOption[]): (AdminProductOptionValue | undefined)[] {
  const plain = (text: string) => ` / ${text} / `.toLowerCase().replace(/\s*:\s*/g, ':').replace(/\s+/g, ' ');
  const name = plain(variant.variantName ?? '');
  return options.map((option) => option.values.find((v) => name.includes(plain(`${option.name}: ${v.value}`))));
}

/** How many combinations of the option values have no variant yet; 0 while an option has no values. */
export function missingVariants(variants: AdminProductVariant[], options: AdminProductOption[]): number {
  if (!options.length) return 0;
  const existing = new Set(
    variants.map((v) => variantValues(v, options)).filter((values) => values.every(Boolean)).map((values) => values.map((v) => v!.id).join()),
  );
  return options.reduce((total, option) => total * option.values.length, 1) - existing.size;
}

/** Several values typed at once, separated by commas. The comma in 1,000 separates nothing. */
export function splitValues(text: string): string[] {
  return text.split(/(?<!\d)[,،]|[,،](?!\d)/).map((part) => part.trim()).filter(Boolean);
}
