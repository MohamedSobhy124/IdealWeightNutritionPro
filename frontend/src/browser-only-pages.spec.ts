import { routes } from './app/app.routes';
import { isBrowserOnlyPage } from './browser-only-pages';

/** CUS-58. The server drew these pages for a guest, and parts of that stayed after a refresh. */
describe('Pages drawn only in the browser', () => {
  const known = routes.filter((route) => route.path !== '**' && !route.redirectTo);
  const address = (path = '') => '/' + path.replace(/:\w+/g, '12');

  it('holds every private route, and no public one', () => {
    for (const route of known) {
      expect(isBrowserOnlyPage(address(route.path)))
        .withContext(address(route.path))
        .toBe(!!route.data?.['seoNoIndex']);
    }
  });

  it('holds the pages below account, admin and sign in', () => {
    for (const path of ['/account/orders', '/admin/orders/740', '/auth/login', '/cart/']) {
      expect(isBrowserOnlyPage(path)).withContext(path).toBeTrue();
    }
  });

  it('leaves unknown addresses to the server, which answers 404', () => {
    for (const path of ['/nothing-here', '/cart/nothing', '/orders/12', '/accounts', '/product/cart']) {
      expect(isBrowserOnlyPage(path)).withContext(path).toBeFalse();
    }
  });
});
