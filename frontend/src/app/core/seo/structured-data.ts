/**
 * Pure JSON-LD builders (schema.org). Every value must come from data the page shows —
 * never invent ratings, prices, stock or business facts here.
 */

export type JsonLd = Record<string, unknown>;

const CONTEXT = 'https://schema.org';
const CURRENCY = 'AED';

export interface OrganizationInput {
  siteUrl: string;
  name: string;
  alternateName?: string;
  logoUrl: string;
  phone?: string;
  email?: string;
  city?: string;
  region?: string;
  country?: string;
}

export function organizationSchema(input: OrganizationInput): JsonLd {
  const org: JsonLd = {
    '@context': CONTEXT,
    '@type': 'Organization',
    '@id': `${input.siteUrl}/#organization`,
    name: input.name,
    url: input.siteUrl,
    logo: input.logoUrl,
  };
  if (input.alternateName) org['alternateName'] = input.alternateName;
  if (input.email) org['email'] = input.email;
  if (input.phone) {
    org['telephone'] = input.phone;
    org['contactPoint'] = {
      '@type': 'ContactPoint',
      telephone: input.phone,
      ...(input.email ? { email: input.email } : {}),
      contactType: 'customer service',
      areaServed: input.country ?? 'AE',
      availableLanguage: ['Arabic', 'English'],
    };
  }
  if (input.city || input.country) {
    org['address'] = compact({
      '@type': 'PostalAddress',
      addressLocality: input.city,
      addressRegion: input.region,
      addressCountry: input.country,
    });
  }
  return org;
}

export function websiteSchema(siteUrl: string, name: string, inLanguage: string): JsonLd {
  return {
    '@context': CONTEXT,
    '@type': 'WebSite',
    '@id': `${siteUrl}/#website`,
    url: siteUrl,
    name,
    inLanguage,
    publisher: { '@id': `${siteUrl}/#organization` },
    potentialAction: {
      '@type': 'SearchAction',
      target: { '@type': 'EntryPoint', urlTemplate: `${siteUrl}/shop?search={search_term_string}` },
      'query-input': 'required name=search_term_string',
    },
  };
}

export interface Crumb {
  name: string;
  /** Absolute URL; omit for the current page (last item). */
  url?: string;
}

export function breadcrumbSchema(crumbs: Crumb[]): JsonLd | null {
  const items = crumbs.filter((c) => c.name?.trim());
  if (items.length < 2) return null;
  return {
    '@context': CONTEXT,
    '@type': 'BreadcrumbList',
    itemListElement: items.map((crumb, index) =>
      compact({
        '@type': 'ListItem',
        position: index + 1,
        name: crumb.name.trim(),
        item: crumb.url,
      })
    ),
  };
}

export interface ProductOfferVariant {
  sku?: string;
  price: number;
  inStock: boolean;
}

export interface ProductInput {
  url: string;
  name: string;
  description: string;
  images: string[];
  sku?: string;
  brand?: string;
  category?: string;
  price: number;
  inStock: boolean;
  variants?: ProductOfferVariant[];
  rating?: { average: number; count: number } | null;
  siteUrl: string;
}

export function productSchema(input: ProductInput): JsonLd {
  const availability = (inStock: boolean) =>
    inStock ? 'https://schema.org/InStock' : 'https://schema.org/OutOfStock';
  const seller = { '@id': `${input.siteUrl}/#organization` };

  const variants = (input.variants ?? []).filter((v) => v.price > 0);
  let offers: JsonLd;
  if (variants.length > 1) {
    const prices = variants.map((v) => v.price);
    offers = {
      '@type': 'AggregateOffer',
      priceCurrency: CURRENCY,
      lowPrice: round(Math.min(...prices)),
      highPrice: round(Math.max(...prices)),
      offerCount: variants.length,
      availability: availability(variants.some((v) => v.inStock)),
      url: input.url,
      seller,
    };
  } else {
    offers = {
      '@type': 'Offer',
      priceCurrency: CURRENCY,
      price: round(variants[0]?.price ?? input.price),
      availability: availability(variants[0]?.inStock ?? input.inStock),
      itemCondition: 'https://schema.org/NewCondition',
      url: input.url,
      seller,
    };
  }

  const product: JsonLd = compact({
    '@context': CONTEXT,
    '@type': 'Product',
    '@id': `${input.url}#product`,
    name: input.name,
    description: input.description || undefined,
    image: input.images.length ? input.images : undefined,
    sku: input.sku || variants.find((v) => v.sku)?.sku || undefined,
    category: input.category || undefined,
    brand: input.brand ? { '@type': 'Brand', name: input.brand } : undefined,
    url: input.url,
    offers,
  });

  // Only genuine, on-page review data; never emit an empty or zero rating.
  if (input.rating && input.rating.count > 0 && input.rating.average > 0) {
    product['aggregateRating'] = {
      '@type': 'AggregateRating',
      ratingValue: round(input.rating.average, 1),
      reviewCount: input.rating.count,
      bestRating: 5,
      worstRating: 1,
    };
  }
  return product;
}

export interface ArticleInput {
  url: string;
  headline: string;
  description?: string;
  image?: string;
  datePublished?: string;
  dateModified?: string;
  authorName?: string;
  inLanguage: string;
  siteUrl: string;
}

export function blogPostingSchema(input: ArticleInput): JsonLd {
  return compact({
    '@context': CONTEXT,
    '@type': 'BlogPosting',
    '@id': `${input.url}#article`,
    mainEntityOfPage: input.url,
    headline: input.headline.slice(0, 110),
    description: input.description || undefined,
    image: input.image ? [input.image] : undefined,
    datePublished: input.datePublished || undefined,
    dateModified: input.dateModified || input.datePublished || undefined,
    author: input.authorName
      ? { '@type': 'Person', name: input.authorName }
      : { '@id': `${input.siteUrl}/#organization` },
    publisher: { '@id': `${input.siteUrl}/#organization` },
    inLanguage: input.inLanguage,
  });
}

export interface ServiceInput {
  url: string;
  name: string;
  description?: string;
  image?: string;
  serviceType?: string;
  price?: number | null;
  siteUrl: string;
}

export function serviceSchema(input: ServiceInput): JsonLd {
  return compact({
    '@context': CONTEXT,
    '@type': 'Service',
    '@id': `${input.url}#service`,
    name: input.name,
    description: input.description || undefined,
    image: input.image || undefined,
    serviceType: input.serviceType || undefined,
    url: input.url,
    provider: { '@id': `${input.siteUrl}/#organization` },
    areaServed: { '@type': 'Country', name: 'United Arab Emirates' },
    offers:
      input.price != null && input.price > 0
        ? { '@type': 'Offer', priceCurrency: CURRENCY, price: round(input.price), url: input.url }
        : undefined,
  });
}

export interface ListEntry {
  name: string;
  url: string;
  image?: string;
}

export function itemListSchema(name: string, entries: ListEntry[]): JsonLd | null {
  const items = entries.filter((e) => e.name?.trim() && e.url);
  if (!items.length) return null;
  return {
    '@context': CONTEXT,
    '@type': 'ItemList',
    name,
    numberOfItems: items.length,
    itemListElement: items.map((entry, index) =>
      compact({
        '@type': 'ListItem',
        position: index + 1,
        url: entry.url,
        name: entry.name.trim(),
        image: entry.image,
      })
    ),
  };
}

/** Strips HTML and collapses whitespace; truncates on a word boundary. */
export function plainText(value: string | null | undefined, maxLength = 0): string {
  const text = (value ?? '')
    .replace(/<[^>]+>/g, ' ')
    .replace(/&nbsp;/gi, ' ')
    .replace(/&amp;/gi, '&')
    .replace(/\s+/g, ' ')
    .trim();
  if (!maxLength || text.length <= maxLength) return text;
  const cut = text.slice(0, maxLength - 1);
  const lastSpace = cut.lastIndexOf(' ');
  return `${(lastSpace > maxLength * 0.6 ? cut.slice(0, lastSpace) : cut).trim()}…`;
}

function round(value: number, digits = 2): number {
  const factor = 10 ** digits;
  return Math.round(value * factor) / factor;
}

function compact<T extends Record<string, unknown>>(obj: T): T {
  for (const key of Object.keys(obj)) {
    if (obj[key] === undefined || obj[key] === null || obj[key] === '') delete obj[key];
  }
  return obj;
}
