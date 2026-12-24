import { CONTENT_SECURITY_POLICY, EVENT_REPLAY, useSharedEventReplay } from './security-headers';

/** SEC-10. The hashes themselves are checked against the built pages by scripts/apply-csp.mjs. */
describe('Content security policy', () => {
  const page = (events: string) => `<body><script>window.__jsaction_bootstrap(document.body,"ng",${events});</script></body>`;

  it('gives every page the same event line, which the policy allows', async () => {
    expect(useSharedEventReplay(page('["click"],[]'))).toBe(`<body><script>${EVENT_REPLAY}</script></body>`);
    expect(useSharedEventReplay(page('["click","keydown"],["focus"]'))).toContain(EVENT_REPLAY);

    const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(EVENT_REPLAY));
    expect(CONTENT_SECURITY_POLICY).toContain(`'sha256-${btoa(String.fromCharCode(...new Uint8Array(digest)))}'`);
  });

  it('leaves a line with an event it does not know', () => {
    const html = page('["click","wheel"],[]');
    expect(useSharedEventReplay(html)).toBe(html);
  });

  it('runs no script that is not named', () => {
    const scripts = CONTENT_SECURITY_POLICY.split('; ').find((rule) => rule.startsWith('script-src '))!;
    expect(scripts).not.toContain("'unsafe-inline'");
    expect(scripts).not.toContain("'unsafe-eval'");
    expect(CONTENT_SECURITY_POLICY).toContain("frame-ancestors 'self'");
  });
});
