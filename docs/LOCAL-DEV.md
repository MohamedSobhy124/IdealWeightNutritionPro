# Local development — frontend, API, and SSMS

## 1. Database (SQL Server / SSMS)

Your machine already has the legacy database locally. Connect in **SSMS** with:

| Setting | Value |
|--------|--------|
| Server type | Database Engine |
| Server name | `MSOBHI-20175\SQLEXPRESS` |
| Authentication | Windows Authentication |
| Database | `db_ac153b_idealweightdb` |

### Missing tables and columns

In Development the API adds them by itself when it starts: it runs the `2026-12` scripts in `backend/sql`. They can run more than once.

### API connection string

`backend/src/IdealWeightNutrition.Api/appsettings.Development.json` is set to:

```
Server=MSOBHI-20175\SQLEXPRESS;Database=db_ac153b_idealweightdb;Integrated Security=True;TrustServerCertificate=True
```

`appsettings.Development.local.json` (not in git) is read last. A `ConnectionStrings` entry there wins, so keep the hosted one switched off.

**Careful:** that file can also hold the live keys for payments and email. With them, a refund, an online payment or an email from your local shop is real, and the local database holds real customers.

Redis is disabled in Development (`Redis:ConnectionString` is empty) so the API uses in-memory cache and does not require `localhost:6379`.

---

## 2. Backend API

```bash
cd backend
dotnet run --project src/IdealWeightNutrition.Api --launch-profile https
```

- Swagger: https://localhost:7128/swagger  
- Health: https://localhost:7128/api/health  
- HTTP (no TLS): http://localhost:5228 — works with both launch profiles, `https` and `http`

Trust the dev HTTPS certificate once:

```bash
dotnet dev-certs https --trust
```

---

## 3. Frontend (proxied to API)

```bash
cd frontend
npm install
npm start
```

- App: http://localhost:4200  
- API calls go to `/api/*` → proxied to `http://localhost:5228` (`proxy.conf.json`)
- Stored pictures come straight from `http://localhost:5228`. The shop's own pictures are in `frontend/public/images`
- `src/environments/environment.ts` holds these addresses. Published builds use `environment.prod.ts`
- Google sign-in goes to `https://localhost:7128`, so it needs the `https` launch profile. It returns to port 4200, and so do online payments (`App:FrontendBaseUrl`)

---

## 4. Verify end-to-end

1. Open http://localhost:4200/shop — products load from local DB  
2. Swagger https://localhost:7128/swagger — `GET /api/health` returns OK  
3. Log in with an existing user from `AspNetUsers` in SSMS  

---

## Docker (optional)

If you use Docker instead of local SSMS:

```bash
cd modernization
docker compose up -d
```

For **Redis only** (guest cart + catalogue cache across API restarts):

```bash
cd modernization
docker compose up -d redis
```

Then set `Redis:ConnectionString` to `localhost:6379` in `appsettings.Development.json` or user secrets.

Then set the connection string to:

```
Server=localhost,1433;Database=IdealWeightNutrition;User Id=sa;Password=Your_strong_Password123;TrustServerCertificate=True
```

and run `apply-database.ps1` with `-Server` / `-SqlUser` / `-SqlPassword` as above.
