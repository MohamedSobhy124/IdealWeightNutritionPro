import { isGatewayPath } from '../../gateway-paths';
import { resolveLegacyRedirect } from '../../legacy-redirects';

describe('isGatewayPath', () => {
  const gateway = [
    '/Customer/Cart/GeideaCallback',
    '/customer/cart/TappyCallback',
    '/customer/cart/TamaraCallback',
    '/customer/cart/TamaraWebhook',
    '/customer/cart/TamaraNotification',
    '/customer/servicesubscription/paymentsuccess',
  ];

  gateway.forEach((path) =>
    it(`hands ${path} to the API, in any casing, and never redirects it`, () => {
      expect(isGatewayPath(path)).toBeTrue();
      expect(isGatewayPath(path.toLowerCase())).toBeTrue();
      expect(resolveLegacyRedirect(path, new URLSearchParams())).toBeNull();
    })
  );

  ['/customer/cart', '/Customer/Cart/Summary', '/customer/cart/TamaraWebhook/x', '/x/customer/cart/TamaraWebhook'].forEach(
    (path) => it(`leaves ${path} to the storefront`, () => expect(isGatewayPath(path)).toBeFalse())
  );
});
