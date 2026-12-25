/**
 * The page to go back to after signing in: a path on this site, or null. Another site's address
 * and the sign-in pages themselves are not accepted.
 */
export function safeReturnUrl(target: string | null | undefined): string | null {
  if (!target || !target.startsWith('/') || target.startsWith('//')) return null;
  if (/[\\\u0000-\u001f]/.test(target) || /^\/auth(?:[/?#]|$)/.test(target)) return null;
  return target;
}
