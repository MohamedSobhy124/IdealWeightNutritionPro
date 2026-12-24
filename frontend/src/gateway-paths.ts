/**
 * Addresses registered in the Geidea, Tabby and Tamara portals since the old MVC shop. The API
 * answers them (GatewayPaths.cs), so the storefront domain has to hand them over.
 * deploy/smarterasp/web.config carries the same list for IIS.
 */
const GATEWAY_PATH =
  /^\/customer\/(?:cart\/(?:GeideaCallback|TappyCallback|TamaraCallback|TamaraWebhook|TamaraNotification)|servicesubscription\/paymentsuccess)\/?$/i;

export function isGatewayPath(pathname: string): boolean {
  return GATEWAY_PATH.test(pathname);
}
