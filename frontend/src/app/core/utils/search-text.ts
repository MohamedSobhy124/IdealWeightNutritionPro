/** The same letter rules as the product search in the API (ProductSearch.cs): واي and واى are equal. */
export function normalizeSearchText(text: string): string {
  return text
    .normalize('NFC')
    .toLowerCase()
    .replace(/[أإآٱ]/g, 'ا')
    .replace(/[ىئ]/g, 'ي')
    .replace(/ؤ/g, 'و')
    .replace(/ة/g, 'ه')
    .replace(/[\u0640\u0670\u064B-\u0655]/g, '')
    .replace(/[\u0660-\u0669]/g, (digit) => String(digit.charCodeAt(0) - 0x0660));
}

/** Punctuation around a word ("whey, 2kg"). The same list is in ProductSearch.cs. */
const AROUND = String.raw`[,.;:!?"'()\[\]{}<>«»“”‘’،؛؟\-–—/|]+`;
const PUNCTUATION = new RegExp(`^${AROUND}|${AROUND}$`, 'g');

/** Every word of the search is in the text, in any order. A search of symbols only ("%") is one word. */
export function hasSearchWords(text: string, search: string): boolean {
  const typed = normalizeSearchText(search).trim();
  if (!typed) return false;
  const target = normalizeSearchText(text);
  const words = typed.split(/\s+/).map((word) => word.replace(PUNCTUATION, '')).filter((word) => /[\p{L}\p{N}]/u.test(word));
  return words.length > 0 ? words.every((word) => target.includes(word)) : target.includes(typed);
}
