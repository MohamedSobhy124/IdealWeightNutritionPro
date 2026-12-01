import { IMAGE_LOADER, ImageLoaderConfig } from '@angular/common';
import { ApplicationConfig, provideZoneChangeDetection } from '@angular/core';
import { provideRouter, withInMemoryScrolling } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideAnimationsAsync } from '@angular/platform-browser/animations/async';

import { routes } from './app.routes';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { devProxyInterceptor } from './core/interceptors/dev-proxy.interceptor';
import { errorInterceptor } from './core/interceptors/error.interceptor';
import { localeInterceptor } from './core/interceptors/locale.interceptor';
import { prerenderHttpInterceptor } from './core/interceptors/prerender-http.interceptor';
import { provideClientHydration, withEventReplay } from '@angular/platform-browser';

/** Passthrough loader so NgOptimizedImage accepts absolute CDN / legacy asset URLs as-is. */
const passthroughImageLoader = (config: ImageLoaderConfig): string => config.src;

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes, withInMemoryScrolling({ scrollPositionRestoration: 'top', anchorScrolling: 'enabled' })),
    provideAnimationsAsync(),
    provideHttpClient(
      withFetch(),
      // prerenderHttpInterceptor stays last (closest to the network) so retries resend the final request.
      withInterceptors([devProxyInterceptor, localeInterceptor, authInterceptor, errorInterceptor, prerenderHttpInterceptor])
    ),
    provideClientHydration(withEventReplay()),
    { provide: IMAGE_LOADER, useValue: passthroughImageLoader },
  ],
};
