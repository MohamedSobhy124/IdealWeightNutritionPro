import { UiKey } from '../core/i18n/ui-text';

export interface CustomerNavItem {
  labelKey: UiKey;
  link: string;
  exact: boolean;
}

/** Routes that are bottom-nav destinations, so the mobile header hides the back button. */
const TOP_LEVEL_PATHS = new Set(['/', '/shop', '/cart', '/wishlist', '/account', '/auth/login']);

export function isTopLevelPath(url: string): boolean {
  return TOP_LEVEL_PATHS.has(url.split(/[?#]/)[0]);
}
