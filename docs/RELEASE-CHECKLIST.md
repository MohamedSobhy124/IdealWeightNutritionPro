# Release checklist: from the old shop to the new one

Written on 31 December 2026. `idealweightnutrition.ae` still shows the old shop, so this release is a switch, not an
update. Details of each step are in [DEPLOY-SMARTERASP.md](DEPLOY-SMARTERASP.md). Work from top to bottom.

## 1. Addresses

The owner chose the API at `https://idealweight-001-site1.ftempurl.com` on 31 December 2026:

| File | Setting | Value |
|---|---|---|
| `frontend/src/environments/environment.prod.ts` | `apiBaseUrl` | `https://idealweight-001-site1.ftempurl.com/api` |
| same | `legacyAssetsBaseUrl` | `https://idealweight-001-site1.ftempurl.com` |
| `frontend/deploy/smarterasp/web.config` | rule "Payment gateways to API" | `https://idealweight-001-site1.ftempurl.com/{R:0}` |
| `appsettings.Production.json` | `App:PublicApiBaseUrl` | `https://idealweight-001-site1.ftempurl.com` |
| same | `App:FrontendBaseUrl` | `https://idealweightnutrition.ae` |

While shop and API are on different domains, Safari and iPhones may block the guest cart cookie. To move the API to
`https://admin.idealweightnutrition.ae` later, change the first four together.

- [ ] `App:FrontendBaseUrl` and `App:PublicApiBaseUrl` are not set to other addresses in `appsettings.Production.local.json` or the environment
      variables of the server: those win over this file.

## 2. Server

- [ ] ASP.NET Core 8, WebSockets on, one worker process, Always On.
- [ ] `appsettings.Production.local.json` is on the server with the connection string, payment, email and Google settings,
      and `LegacyStorage:WwwRootPath`. Publishing no longer uploads this file from the computer.
- [ ] `Jwt:SigningKey` in that file is a random key of its own. **The API does not start without it.** `node scripts/add-signing-key.mjs` adds one to the file on this computer; then upload that file.
- [ ] The Tabby secret key is replaced by a new one in the Tabby dashboard and in that file.
- [ ] Google sign-in lists `https://idealweight-001-site1.ftempurl.com/signin-google` as a redirect address.

## 3. Database

- [ ] Make a backup, and check that it can be restored.
- [ ] Run `backend/sql/2026-12-release-all.sql` on the live database. It holds the seven files below, can run more than
      once, and ends with a list in which every row must say OK. The old shop keeps working. Until it has run, orders and
      the chat fail, and the shop build stops at the first product:
  1. `backend/sql/2026-12-order-refunds.sql`
  2. `backend/sql/2026-12-stock-reservation.sql`
  3. `backend/sql/2026-12-payment-references.sql`
  4. `backend/sql/2026-12-promo-usage.sql`
  5. `backend/sql/2026-12-checkout-key.sql`
  6. `backend/sql/2026-12-return-window.sql`
  7. `backend/sql/2026-12-live-chat.sql`

The export of 28 December 2026 already has everything from the November files. **Do not run
`2026-12-money-columns.sql` now:** it stops the old shop. `2026-12-old-payment-words.sql` comes after the release; read
its first lines.

## 4. Content, in the admin

- [ ] Delete the test product "ewwe". While it is there, the shop build stops, because its page has no description.
- [ ] Combo 1: the English and the Arabic description seem to be swapped.

## 5. Build and upload

The short way, with the publish settings files from the SmarterASP panel (they hold the password: keep them out of the
repository). Each command builds, uploads, deletes nothing on the server and checks the site afterwards:

```
node scripts/deploy-smarterasp.mjs api <site1.publishSettings> --with-settings
node scripts/deploy-smarterasp.mjs web <site3.publishSettings>
```

`--with-settings` replaces `appsettings.Production.local.json` on the server. The steps by hand:

```
node scripts/publish-smarterasp.mjs --skip-web
```

- [ ] Upload `publish/smarterasp/api`. Do not delete `appsettings.Production.local.json`, `App_Data` or the pictures on the server.
- [ ] `https://idealweight-001-site1.ftempurl.com/api/health` says `healthy`, and the log has no "The database is not up to date".

```
node scripts/publish-smarterasp.mjs --skip-api
```

- [ ] This reads the products from the live API, so it only works after the upload above.
- [ ] Keep a copy of the old site's folder. Then upload `publish/smarterasp/web` to the site of `idealweightnutrition.ae`.

Between these two uploads both shops use one database. Set `PaymentVerification:Enabled` to `false` on the new API until
the switch, so that only the old shop looks after its unpaid orders, and turn it on right after.

## 6. Check on the live site

- [ ] Home, shop, a product and a picture, in Arabic and English.
- [ ] Guest cart and checkout on an iPhone.
- [ ] One small real payment with each of Geidea, Tabby and Tamara. The API log shows `GeideaCallback` and `TamaraWebhook`.
- [ ] One real refund at Geidea and one at Tabby. These have never run against the real gateways.
- [ ] Order email arrives, and its link opens the order.
- [ ] Google sign-in, password reset, and an admin sign-in.
- [ ] A chat message reaches the admin at once.

## 7. Going back

Put the old site's folder back. The old shop also works after the seven scripts. Restore the
backup only if data is damaged: orders placed since then would be lost.
