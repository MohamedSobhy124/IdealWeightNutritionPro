# Deploying to SmarterASP.NET

**First release of the new shop: follow [RELEASE-CHECKLIST.md](RELEASE-CHECKLIST.md).** This guide has the details.

SmarterASP.NET is a **Windows / IIS** host with **SQL Server included** — a good fit for this project (unlike Render, which has no SQL Server).

This guide deploys:

| Site | Technology | Example URL |
|------|------------|-------------|
| **Storefront** | Angular 19 (static SPA) | `https://idealweightnutrition.ae` |
| **API** | .NET 8 FastEndpoints | `https://admin.idealweightnutrition.ae` |

The storefront calls the API on a **subdomain** (CORS + cookies are configured for that).

Official SmarterASP references:

- [ASP.NET Core hosting](https://www.smarterasp.net/asp.net_core_hosting)
- [Angular hosting](https://www.smarterasp.net/angular)
- [Publish ASP.NET Core + Angular](https://www.smarterasp.net/support/kb/a2203/how-to-publish-asp_net-core-with-angular-to-our-server.aspx)

---

## 1. SmarterASP control panel — before you deploy

### A. Create / locate your SQL database

1. Log in to **SmarterASP.NET control panel**.
2. Open **Databases → SQL Server**.
3. Create a database (or use existing `db_ac153b_idealweightdb`).
4. Copy the connection string from the panel. It looks like:

```
Server=SQL####.site4now.net;Database=db_ac153b_idealweightdb;User Id=db_ac153b_idealweightdb;Password=YOUR_PASSWORD;TrustServerCertificate=True;MultipleActiveResultSets=True;
```

> **Important:** Use **SQL authentication** from the panel — not `Integrated Security=True`.

### B. Create two websites (recommended)

| Site name | Purpose | .NET version |
|-----------|---------|--------------|
| Main site | Angular storefront (`www` or root domain) | Static / HTML |
| API site | .NET API (`api.` subdomain) | **ASP.NET Core 8** |

In the control panel for the **API site**:

- Set **ASP.NET Core version** to **8.x**
- Enable **WebSockets** (needed for SignalR notifications and the live chat)
- Enable **Always On** / disable idle timeout if available (background jobs: stock alerts, payment verification)

### C. Upload product media (legacy wwwroot)

Product images live outside the git repo. Upload your legacy `wwwroot` folder to the server, e.g.:

```
D:\home\site\wwwroot\legacy-media\
  Images\Products\     ← product photos
  images\              ← banners, blogs, flash sales
  videos\              ← home banner video
```

You can FTP the folder from your PC:

```
IdealWeightNutrition\IdealWeightNutrition\wwwroot\
```

---

## 2. Build publish packages on your PC

In the repository folder:

```powershell
node scripts/publish-smarterasp.mjs
```

Output:

```
publish\smarterasp\
  api\          ← upload to API site root
  web\          ← upload to storefront site root
```

### Before building the frontend

Edit `frontend/src/environments/environment.prod.ts` if your URLs differ:

```typescript
apiBaseUrl: 'https://admin.idealweightnutrition.ae/api',
legacyAssetsBaseUrl: 'https://admin.idealweightnutrition.ae',
siteUrl: 'https://idealweightnutrition.ae',
```

For a SmarterASP **temporary URL** (e.g. `http://yoursite-001.site4now.net`), use those URLs instead.

---

## 3. Deploy the API (`iwn-api`)

### Upload files

Upload **everything** inside `publish\smarterasp\api\` to the **API site root** via:

- **FTP** (FileZilla), or
- **Web Deploy** (Visual Studio publish profile from SmarterASP panel)

The folder must contain `IdealWeightNutrition.Api.dll`, `web.config`, and all DLL dependencies.

### Database scripts first

Run the seven scripts named in [RELEASE-CHECKLIST.md](RELEASE-CHECKLIST.md) on the live database **before** publishing the
API. In production the API does not run them itself; it only names the missing ones in its log. The live chat finds its address from `apiBaseUrl`, so there is
nothing to set in `environment.prod.ts`. It counts who is online in the memory of the API, so the API must run as one
process (one worker, the default).

### Configure production settings on the server

Create this file on the server (FTP), next to `appsettings.json`. Publishing never uploads or replaces it. The API does
not start in production while `Jwt:SigningKey` is missing, short or an example:

**`appsettings.Production.local.json`** (never commit — contains secrets):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=SQL####.site4now.net;Database=db_ac153b_idealweightdb;User Id=...;Password=...;TrustServerCertificate=True;MultipleActiveResultSets=True;"
  },
  "Jwt": {
    "SigningKey": "YOUR-32-CHAR-OR-LONGER-RANDOM-SECRET"
  },
  "LegacyStorage": {
    "WwwRootPath": "D:\\home\\site\\wwwroot\\legacy-media"
  },
  "ProductStorage": {
    "ProductsPath": "D:\\home\\site\\wwwroot\\legacy-media\\Images\\Products"
  },
  "Authentication": {
    "Google": {
      "ClientId": "...",
      "ClientSecret": "..."
    }
  },
  "Smtp": {
    "Password": "..."
  },
  "Geidea": {
    "MerchantPublicKey": "...",
    "MerchantApiPassword": "..."
  },
  "Tamara": {
    "ApiToken": "...",
    "NotificationToken": "..."
  },
  "Tappy": {
    "ApiKey": "...",
    "MerchantId": "..."
  }
}
```

Adjust `LegacyStorage:WwwRootPath` to the **actual absolute path** on your SmarterASP account (check via FTP or control panel file manager).

Alternatively, set these as **Environment Variables** in the SmarterASP control panel using .NET naming:

| Env var | Example |
|---------|---------|
| `ConnectionStrings__DefaultConnection` | SQL connection string |
| `Jwt__SigningKey` | random secret |
| `TrustedProxies__0` | optional: address or range of a public proxy in front of the API, such as a CDN |
| `LegacyStorage__WwwRootPath` | `D:\home\site\wwwroot\legacy-media` |
| `Cors__AllowedOrigins__0` | `https://idealweightnutrition.ae` |
| `App__FrontendBaseUrl` | `https://idealweightnutrition.ae` |
| `App__PublicApiBaseUrl` | `https://admin.idealweightnutrition.ae` |

### Test the API

Open in browser:

```
https://admin.idealweightnutrition.ae/api/health
```

Expected: JSON with `"status": "healthy"`.

Also test an image URL:

```
https://admin.idealweightnutrition.ae/Images/Products/SOME-GUID.png
```

---

## 4. Deploy the storefront (`iwn-web`)

> **IIS requirement:** SmarterASP (IIS) will **not** serve the Angular app unless **`index.html`** exists in the **site root**.  
> Without it you get **403 Forbidden** or a blank/default page.

### Build (always use the SmarterASP script)

```powershell
node scripts/publish-smarterasp.mjs
```

This prerenders every public page to static HTML for search engines (see [SEO.md](SEO.md)):

1. `ng build --configuration smarterasp` — Arabic pages (clean URLs) + `index.csr.html` client shell.
2. `npm run verify:prerender` — fails the publish if any page was baked with missing data, `noindex`, no canonical or a broken JSON-LD block.
3. `ng build --configuration smarterasp-en` — English pages, copied to `web/_en/` (served by `web.config` for `?culture=en`).
4. Downloads `sitemap.xml` / `robots.txt` from the API into the site root.

**The live API must be reachable while building** (product, blog, service and offer pages are fetched at build time).
**Re-run the script and re-upload `web/` whenever products, prices, blog posts, services or offers change**, so the
prerendered HTML and the sitemap stay current. Useful switches: `--skip-api` (storefront only), `--skip-web`,
`--skip-english`, `--skip-seo-files`. `sitemap.xml` and `robots.txt` come from the API in `apiBaseUrl`.

Preview the exact static output locally (mirrors the `web.config` routing): `cd frontend; npm run preview:static` → http://localhost:4300

Verify locally before upload:

```powershell
Test-Path .\publish\smarterasp\web\index.html   # must be True
```

### Upload

Upload **the contents** of `publish\smarterasp\web\` into the **frontend site root** (not into a subfolder):

| Must be in site root | Example |
|----------------------|---------|
| `index.html` | `/index.html` |
| `web.config` | `/web.config` |
| JS bundles | `/chunk-xxxxx.js` |

**Delete** SmarterASP placeholder files first: `Default.asp`, `Default.htm`, etc.

The folder includes:

- `index.html` — **required** IIS default document (prerendered home page)
- `index.csr.html` — client-rendered shell for cart, checkout, account, admin
- `<route>/index.html` — prerendered pages; `_en/` — English prerendered pages
- `sitemap.xml`, `robots.txt`, `manifest.webmanifest`
- `web.config` also holds the content security policy. `scripts/apply-csp.mjs` runs after each build and stops it when a page would be blocked.
- `web.config` — HTTPS + www→apex 301, legacy MVC URL 301s, prerender routing, `?culture=en`, caching,
  and `X-Robots-Tag: noindex` on `*.ftempurl.com` temporary hosts
- JS/CSS bundles, `images/`, etc.

### Test the storefront

1. Open `http://idealweight-001-site3.ftempurl.com/` (or your custom domain)
2. Browse shop, open a product
3. Try login / add to cart

---

## 5. DNS (custom domain)

In your domain DNS panel:

| Record | Points to |
|--------|-----------|
| `@` or `www` | SmarterASP IP for main site |
| `api` | SmarterASP IP for API site |

Bind both domains in the SmarterASP control panel and enable **free SSL**.

---

## 6. Google OAuth (if used)

In [Google Cloud Console](https://console.cloud.google.com/), add:

- **Authorized JavaScript origins:** `https://idealweightnutrition.ae`
- **Authorized redirect URIs:** `https://admin.idealweightnutrition.ae/signin-google`

Update `App__FrontendBaseUrl` and `App__PublicApiBaseUrl` to match your live URLs.

---

## 7. Payment gateways

Nothing changes in the Geidea, Tabby and Tamara dashboards: the API answers on the old shop's exact addresses.

| Gateway | Address |
|---------|---------|
| Geidea callback | `https://idealweightnutrition.ae/Customer/Cart/GeideaCallback?orderId=` |
| Tabby return | `/customer/cart/TappyCallback?orderId=` |
| Tamara return | `/customer/cart/TamaraCallback?orderId=&status=` |
| Tamara webhook | `https://idealweightnutrition.ae/customer/cart/TamaraWebhook` |
| Service purchases (all three) | `/customer/servicesubscription/paymentsuccess?purchaseId=` |

The storefront domain hands them to the API: `web.config` answers with a 307 to
`https://admin.idealweightnutrition.ae`, and the Node server proxies them. If the API host changes, change it in that rule too.
A 307 only works for callers that follow redirects, so after the first deploy check in the API log that
`TamaraWebhook` and `GeideaCallback` arrive. If they don't, either ask SmarterASP to enable ARR proxying and set the
rule to `type="Rewrite"`, or (Geidea only) set `Geidea__CallbackUrlOverride` to the API host.

`Tamara__NotificationToken` must be the real notification token from the Tamara dashboard. The old shop only checked that
a token was present; the API verifies it and answers 401 otherwise.

---

## 8. Troubleshooting

| Problem | Fix |
|---------|-----|
| API 500 on startup | Check `logs\stdout` in API site folder; verify SQL connection string |
| CORS errors in browser | Set `Cors__AllowedOrigins__0` to exact storefront URL (with `https://`) |
| Product images 404 | Check `LegacyStorage__WwwRootPath`; ensure `Images/Products` uploaded |
| Angular routes 404 | Ensure `web.config` is in storefront root |
| SignalR not connecting | Enable WebSockets on API site; check `apiBaseUrl` in environment.prod.ts (the hubs are beside the API) |
| Upload fails | `web.config` allows 50 MB (`maxAllowedContentLength`) |

---

## 9. Visual Studio publish (optional)

1. Open `backend/IdealWeightNutrition.Modernized.sln` in Visual Studio.
2. Right-click **IdealWeightNutrition.Api → Publish**.
3. Import the publish profile downloaded from SmarterASP control panel (or edit `Properties/PublishProfiles/SmarterASP.pubxml`).
4. Set **Environment** to `Production`.
5. Publish.

---

## 10. Local test before upload

```powershell
# in the repository folder
docker compose up --build
# storefront: http://localhost:4000
# API health: http://localhost:8080/api/health
```

Or run API + frontend separately (see `README.md`).
