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
