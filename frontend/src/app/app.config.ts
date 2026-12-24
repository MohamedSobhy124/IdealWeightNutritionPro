import { IMAGE_LOADER, ImageLoaderConfig } from '@angular/common';
import { ApplicationConfig, ErrorHandler, provideZoneChangeDetection } from '@angular/core';
import { provideRouter, RouteReuseStrategy, withInMemoryScrolling, withNavigationErrorHandler, withViewTransitions } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideAnimationsAsync } from '@angular/platform-browser/animations/async';

import { routes } from './app.routes';
import { RecordRouteReuseStrategy } from './core/utils/record-route-reuse';
import { ChunkLoadErrorHandler, handleChunkNavigationError } from './core/utils/chunk-load-recovery';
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
    provideRouter(
      routes,
      withInMemoryScrolling({ scrollPositionRestoration: 'top', anchorScrolling: 'enabled' }),
      // A lazy page whose chunk is gone after a new publish: reload into the new version.
      withNavigationErrorHandler(handleChunkNavigationError),
      // Soft cross-fade between pages (styles in _base.scss); browsers without the API just navigate.
      withViewTransitions({ skipInitialTransition: true }),
    ),
    { provide: RouteReuseStrategy, useClass: RecordRouteReuseStrategy },
    provideAnimationsAsync(),
    provideHttpClient(
      withFetch(),
      // prerenderHttpInterceptor stays last (closest to the network) so retries resend the final request.
      withInterceptors([devProxyInterceptor, localeInterceptor, authInterceptor, errorInterceptor, prerenderHttpInterceptor])
    ),
    provideClientHydration(withEventReplay()),
    { provide: IMAGE_LOADER, useValue: passthroughImageLoader },
    { provide: ErrorHandler, useClass: ChunkLoadErrorHandler },
  ],
};
