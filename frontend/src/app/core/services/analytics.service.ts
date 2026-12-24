import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { inject, Injectable, PLATFORM_ID } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs/operators';
import { environment } from '../../../environments/environment';

type DataLayerWindow = Window & { dataLayer?: unknown[] };

/**
 * Google Tag Manager loader. Does nothing unless `environment.gtmId` is set, and never runs
 * on the server. Configure GA4 inside the GTM container (GA4 Configuration tag) and use the
 * `page_view` custom event pushed below for SPA navigations.
 *
 * Before setting `gtmId`: the content security policy (src/security-headers.ts and web.config) blocks
 * Google Tag Manager. Allow https://www.googletagmanager.com, and what the container loads, there first.
 */
@Injectable({ providedIn: 'root' })
export class AnalyticsService {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);
  private readonly router = inject(Router);
  private started = false;

  init(): void {
    const gtmId = (environment as { gtmId?: string }).gtmId?.trim();
    if (this.started || !gtmId || !isPlatformBrowser(this.platformId)) return;
    if (!/^GTM-[A-Z0-9]+$/.test(gtmId)) return;
    this.started = true;

    const win = window as DataLayerWindow;
    win.dataLayer = win.dataLayer || [];
    win.dataLayer.push({ 'gtm.start': Date.now(), event: 'gtm.js' });

    const script = this.document.createElement('script');
    script.async = true;
    script.src = `https://www.googletagmanager.com/gtm.js?id=${encodeURIComponent(gtmId)}`;
    this.document.head.appendChild(script);

    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe((event) => {
        win.dataLayer?.push({
          event: 'page_view',
          page_path: event.urlAfterRedirects,
          page_location: window.location.href,
          page_title: this.document.title,
        });
      });
  }
}
