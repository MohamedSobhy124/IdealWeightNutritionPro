/** For `npm start` and the tests: everything stays on this computer. Published builds use environment.prod.ts. */
export const environment = {
  production: false,
  /** The dev server passes this on to the local API (proxy.conf.json). */
  apiBaseUrl: '/api',
  signalRHubUrl: '/hubs/notifications',
  /** Stored pictures come from the local API itself: the shop has its own files under /images. */
  legacyAssetsBaseUrl: 'http://localhost:5228',
  siteName: 'Ideal Weight Nutrition',
  siteNameAr: 'ايديال ويت للتغذية',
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
