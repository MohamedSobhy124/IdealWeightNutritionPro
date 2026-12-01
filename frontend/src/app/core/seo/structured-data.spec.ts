import {
  blogPostingSchema,
  breadcrumbSchema,
  itemListSchema,
  organizationSchema,
  plainText,
  productSchema,
  serviceSchema,
} from './structured-data';

const SITE = 'https://idealweightnutrition.ae';

describe('structured-data builders', () => {
  it('builds a Product with a single Offer and no rating when there are no reviews', () => {
    const schema = productSchema({
      siteUrl: SITE,
      url: `${SITE}/product/whey`,
      name: 'Whey',
      description: 'Protein',
      images: [`${SITE}/a.jpg`],
      price: 120,
      inStock: true,
      rating: { average: 0, count: 0 },
    });
    const offers = schema['offers'] as Record<string, unknown>;
    expect(schema['@type']).toBe('Product');
    expect(offers['@type']).toBe('Offer');
    expect(offers['price']).toBe(120);
    expect(offers['priceCurrency']).toBe('AED');
    expect(offers['availability']).toBe('https://schema.org/InStock');
    expect(schema['aggregateRating']).toBeUndefined();
    expect(schema['brand']).toBeUndefined();
  });

  it('uses AggregateOffer for multiple variants and includes a genuine rating', () => {
    const schema = productSchema({
      siteUrl: SITE,
      url: `${SITE}/product/whey`,
      name: 'Whey',
      description: '',
      images: [],
      brand: 'Brand',
      price: 100,
      inStock: false,
      variants: [
        { sku: 'A', price: 100, inStock: false },
        { sku: 'B', price: 150.456, inStock: true },
      ],
      rating: { average: 4.36, count: 7 },
    });
    const offers = schema['offers'] as Record<string, unknown>;
    expect(offers['@type']).toBe('AggregateOffer');
    expect(offers['lowPrice']).toBe(100);
    expect(offers['highPrice']).toBe(150.46);
    expect(offers['offerCount']).toBe(2);
    expect(offers['availability']).toBe('https://schema.org/InStock');
    expect(schema['sku']).toBe('A');
    expect(schema['image']).toBeUndefined();
    expect(schema['aggregateRating']).toEqual(
      jasmine.objectContaining({ ratingValue: 4.4, reviewCount: 7 })
    );
  });

  it('marks out-of-stock single products as OutOfStock', () => {
    const schema = productSchema({
      siteUrl: SITE, url: `${SITE}/product/x`, name: 'X', description: '', images: [], price: 5, inStock: false,
    });
    expect((schema['offers'] as Record<string, unknown>)['availability']).toBe('https://schema.org/OutOfStock');
  });

  it('builds BreadcrumbList positions and omits item for the current page', () => {
    const schema = breadcrumbSchema([
      { name: 'Home', url: SITE },
      { name: 'Shop', url: `${SITE}/shop` },
      { name: 'Whey' },
    ])!;
    const items = schema['itemListElement'] as Record<string, unknown>[];
    expect(items.map((i) => i['position'])).toEqual([1, 2, 3]);
    expect(items[2]['item']).toBeUndefined();
  });

  it('returns null for breadcrumbs or lists that would be empty', () => {
    expect(breadcrumbSchema([{ name: 'Home', url: SITE }])).toBeNull();
    expect(itemListSchema('Empty', [])).toBeNull();
  });

  it('builds Organization only from supplied facts', () => {
    const schema = organizationSchema({ siteUrl: SITE, name: 'IWN', logoUrl: `${SITE}/images/logo.png` });
    expect(schema['@id']).toBe(`${SITE}/#organization`);
    expect(schema['telephone']).toBeUndefined();
    expect(schema['address']).toBeUndefined();
    expect(schema['sameAs']).toBeUndefined();
  });

  it('builds BlogPosting and Service entities linked to the organization', () => {
    const post = blogPostingSchema({
      siteUrl: SITE, url: `${SITE}/blog/a`, headline: 'Title', inLanguage: 'en', datePublished: '2026-01-02T00:00:00.000Z',
    });
    expect(post['@type']).toBe('BlogPosting');
    expect(post['author']).toEqual({ '@id': `${SITE}/#organization` });
    expect(post['dateModified']).toBe('2026-01-02T00:00:00.000Z');

    const service = serviceSchema({ siteUrl: SITE, url: `${SITE}/services/1`, name: 'Plan', price: 0 });
    expect(service['offers']).toBeUndefined();
    expect(service['provider']).toEqual({ '@id': `${SITE}/#organization` });
  });

  it('plainText strips markup and truncates on a word boundary', () => {
    expect(plainText('<p>Hello&nbsp;<b>world</b></p>')).toBe('Hello world');
    const long = plainText('one two three four five six seven eight nine ten', 20);
    expect(long.length).toBeLessThanOrEqual(20);
    expect(long.endsWith('…')).toBeTrue();
    expect(plainText(null)).toBe('');
  });
});
