/**
 * Text colours against the backgrounds they are used on, in both themes.
 * Reads the real tokens (`styles/_tokens.scss`), so a new shade that is too pale fails here.
 */
type Rgb = [number, number, number];

const luminance = (rgb: Rgb): number => {
  const [r, g, b] = rgb.map((v) => {
    const c = v / 255;
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};

const contrast = (a: Rgb, b: Rgb): number => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

const token = (name: string): Rgb => {
  const value = getComputedStyle(document.documentElement).getPropertyValue(`--rgb-${name}`).trim();
  const parts = value.split(/\s+/).map(Number);
  expect(parts.length).withContext(`--rgb-${name}`).toBe(3);
  return parts as Rgb;
};

const WHITE: Rgb = [255, 255, 255];
const AA = 4.5;

const PAPER = ['surface', 'surface-raised', 'ink-50', 'admin-canvas'];
const TEXT_ON_PAPER = [
  'ink-400', 'ink-500', 'ink-600', 'ink-900',
  'brand-500', 'brand-600', 'brand-700',
  'danger', 'danger-fg', 'info', 'success-fg', 'warning', 'warning-fg', 'citrus',
];
const SOFT = ['danger', 'info', 'success', 'warning', 'citrus', 'sky', 'berry', 'sun', 'violet'];
const SOLID = ['brand', 'berry', 'sky', 'violet', 'citrus', 'danger'];

describe('theme contrast', () => {
  let wasDark: boolean;

  beforeEach(() => (wasDark = document.documentElement.classList.contains('dark')));
  afterEach(() => document.documentElement.classList.toggle('dark', wasDark));

  for (const theme of ['light', 'dark']) {
    describe(theme, () => {
      beforeEach(() => document.documentElement.classList.toggle('dark', theme === 'dark'));

      it('keeps text readable on pages and cards', () => {
        for (const paper of PAPER)
          for (const text of TEXT_ON_PAPER)
            expect(contrast(token(text), token(paper)))
              .withContext(`${text} on ${paper}`)
              .toBeGreaterThanOrEqual(AA);
      });

      it('keeps coloured labels readable on their soft fill', () => {
        for (const name of SOFT)
          expect(contrast(token(`${name}-fg`), token(`${name}-soft`)))
            .withContext(name)
            .toBeGreaterThanOrEqual(AA);
      });

      it('keeps white text readable on solid fills', () => {
        for (const name of SOLID)
          expect(contrast(WHITE, token(`${name}-solid`))).withContext(name).toBeGreaterThanOrEqual(AA);
      });
    });
  }

  it('does not change solid fills with the theme', () => {
    const read = () => SOLID.map((name) => token(`${name}-solid`).join(' '));
    document.documentElement.classList.remove('dark');
    const light = read();
    document.documentElement.classList.add('dark');
    expect(read()).toEqual(light);
  });
});
