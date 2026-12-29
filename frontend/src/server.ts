import { APP_BASE_HREF } from '@angular/common';
import { CommonEngine, isMainModule } from '@angular/ssr/node';
import express from 'express';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { PAGE_STATUS } from './app/core/seo/page-status';
import { isBrowserOnlyPage } from './browser-only-pages';
import bootstrap from './main.server';
import { resolveLegacyRedirect } from './legacy-redirects';
import { SECURITY_HEADERS, useSharedEventReplay } from './security-headers';
import { createBackendProxy, resolveBackendUrl } from './server-proxy';

const serverDistFolder = dirname(fileURLToPath(import.meta.url));
const browserDistFolder = resolve(serverDistFolder, '../browser');
const indexHtml = join(serverDistFolder, 'index.server.html');
const emptyPageHtml = join(browserDistFolder, 'index.csr.html');

/**
 * Hosts allowed to be server-rendered (SSRF protection in @angular/ssr). Without this list
 * Angular silently falls back to client-side rendering for every request, which hides all
 * content from crawlers. Extend with ALLOWED_HOSTS="host1,*.example.com".
 */
const allowedHosts = [
  'idealweightnutrition.ae',
  'www.idealweightnutrition.ae',
  '*.onrender.com',
  'localhost',
  ...(process.env['ALLOWED_HOSTS'] ?? '')
    .split(',')
    .map((host) => host.trim())
    .filter(Boolean),
];

const app = express();
const commonEngine = new CommonEngine({ allowedHosts });
const backendUrl = resolveBackendUrl();
const backendProxy = createBackendProxy(backendUrl);

/**
 * Permanent redirects from legacy MVC storefront URLs (SEO / bookmark parity).
 */
app.use((req, res, next) => {
  const requestUrl = new URL(req.originalUrl, 'http://localhost');
  const target = resolveLegacyRedirect(requestUrl.pathname, requestUrl.searchParams);
  if (target) {
    res.redirect(301, target);
    return;
  }
  next();
});

/**
 * Forward API, SignalR, static media, SEO, and OAuth paths to the .NET backend.
 * Set BACKEND_URL when the API is not on https://localhost:7128.
 */
app.use(backendProxy);

/** Everything from here on is the shop itself. The API sets its own headers. */
app.use((_req, res, next) => {
  res.set(SECURITY_HEADERS);
  next();
});

/**
 * Serve static files from /browser
 */
app.get(
  '**',
  express.static(browserDistFolder, {
    maxAge: '1y',
    index: 'index.html'
  }),
);

/**
 * Private pages: send the start page undrawn, as the static site does. Drawn here, they would
 * show a guest's page, and Angular leaves parts of it beside the real one.
 */
app.get('**', (req, res, next) => {
  if (!isBrowserOnlyPage(req.path)) {
    next();
    return;
  }
  res.set({ 'Cache-Control': 'no-cache', 'X-Robots-Tag': 'noindex, follow' });
  res.sendFile(emptyPageHtml, { cacheControl: false });
});

/**
 * Handle all other requests by rendering the Angular application.
 */
app.get('**', (req, res, next) => {
  const { protocol, originalUrl, baseUrl, headers } = req;
  // The page sets 404 when it finds nothing at this address, 503 when it could not load.
  const status = { code: 200 };

  commonEngine
    .render({
      bootstrap,
      documentFilePath: indexHtml,
      url: `${protocol}://${headers.host}${originalUrl}`,
      publicPath: browserDistFolder,
      providers: [
        { provide: APP_BASE_HREF, useValue: baseUrl },
        { provide: PAGE_STATUS, useValue: status },
      ],
    })
    .then((html) => {
      if (status.code === 503) res.set('Retry-After', '60');
      res.status(status.code).send(useSharedEventReplay(html));
    })
    .catch((err) => next(err));
});

/**
 * Start the server if this module is the main entry point.
 * The server listens on the port defined by the `PORT` environment variable, or defaults to 4000.
 */
if (isMainModule(import.meta.url)) {
  const port = process.env['PORT'] || 4000;
  const server = app.listen(port, () => {
    console.log(`Node Express server listening on http://localhost:${port}`);
    console.log(`Proxying backend traffic to ${backendUrl}`);
  });
  server.on('upgrade', backendProxy.upgrade);
}

export default app;
