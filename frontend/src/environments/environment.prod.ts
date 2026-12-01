export const environment = {
  production: true,
  apiBaseUrl: 'https://idealweight-001-site1.ftempurl.com/api',
  // Absolute: the storefront host (site3) is static IIS and has no hub; the
  // hub lives on the API host, same as apiBaseUrl.
  signalRHubUrl: 'https://idealweight-001-site1.ftempurl.com/hubs/notifications',
  legacyAssetsBaseUrl: 'https://idealweightnutrition.ae',
  siteName: 'Ideal Weight Nutrition',
  siteNameAr: 'ايديال ويت للتغذية',
  // Canonical production domain: used for canonical URLs, hreflang, sitemap and Open Graph.
  siteUrl: 'https://idealweightnutrition.ae',
  siteDescription:
    'Shop premium supplements, nutrition products, flash sales, and wellness services in the UAE.',
  siteDescriptionAr:
    'تسوق المكملات الغذائية المتميزة ومنتجات التغذية والعروض الخاطفة وخدمات العافية في الإمارات.',
  /** Optional Google Tag Manager container (GTM-XXXXXXX). Empty = analytics disabled. */
  gtmId: '',
  /** Fallback Open Graph / Twitter image (site-relative or absolute). */
  defaultOgImage: '/images/logo.png',
  /** Public business facts used in Organization structured data (mirrors API SiteSettings:Business). */
  business: {
    name: 'Ideal Weight Nutrition',
    nameAr: 'ايديال ويت للتغذية',
    phone: '+971 52 738 3841',
    email: 'info@idealweightnutrition.ae',
    city: 'Abu Dhabi',
    region: 'Abu Dhabi',
    country: 'AE',
  },
};
