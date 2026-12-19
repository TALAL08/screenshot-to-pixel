# Ledgerly ASP.NET Core API

A standalone .NET 10 LTS Web API with PostgreSQL, EF Core, JWT authentication,
Swagger, server-calculated accounting, and the REST contracts used by Ledgerly.
This API is deployed separately from the Lovable frontend. No live service is provisioned
by adding these source files. The frontend remains in sample mode until integration.

## Quick start: Docker

Requirements: Docker with Compose. From this directory:

1. Copy `.env.example` to `.env` and supply `POSTGRES_PASSWORD`, `JWT_KEY`,
   `OWNER_EMAIL`, and `OWNER_PASSWORD`. Use a randomly generated signing key of
   at least 32 bytes and an owner password of at least 12 characters.
   There are no checked-in credentials or default accounts.
2. Run `docker compose up -d db` and `docker compose build api`.
3. Apply schema once: `docker compose run --rm api --migrate`.
4. Provision the owner once: `docker compose run --rm api --bootstrap`.
5. Run `docker compose up -d api`.
6. Open `http://localhost:5000/swagger` to inspect endpoints.

The database is persisted in `ledgerly-data`. Do not delete this volume to restart
an existing business. Initial bootstrap creates only the owner and PKR settings:
**no fabricated customers, invoices, balances, or payments are inserted**.
The API never automatically applies migrations on ordinary startup.

## Local .NET development

Install the .NET 10 SDK and use a PostgreSQL 16+ database (or run the Compose `db` service).
Set environment variables before running dotnet; example variable names:

```text
ConnectionStrings__Ledgerly=Host=localhost;Port=5432;Database=ledgerly;Username=ledgerly;Password=<your database password>
Jwt__Key=<your random signing key>
Bootstrap__OwnerEmail=<your email>
Bootstrap__OwnerPassword=<your initial password>
```

These are examples, not real credentials. Prefer `dotnet user-secrets` locally
and your hosting provider's secret store in production. Do not commit `.env`.

```sh
dotnet tool restore
dotnet build Ledgerly.slnx
dotnet run --project Ledgerly.Api -- --migrate
dotnet run --project Ledgerly.Api -- --bootstrap
dotnet run --project Ledgerly.Api
```

From `Ledgerly.Api`, subsequent schema changes can use
`dotnet ef migrations add <Name>` followed by `dotnet ef database update`.
Review migrations and back up PostgreSQL before applying them to production.

## Authentication and errors

- `POST /api/auth/login`: `{ "email": "...", "password": "..." }` or `{ "username": "...", "password": "..." }`.
- `GET /api/users`, `POST /api/users` (SystemAdmin only): list users / create an Admin user `{ "displayName", "username", "email"?, "password" }`.
- Migration `SystemAdminUsers` seeds the system admin `talal` (only its password hash is stored); change that password after first sign-in.
- `POST /api/auth/refresh-token`: `{ "refreshToken": "..." }`.
- Both return `{ accessToken, refreshToken, expiresAt }`.
- Access tokens last 15 minutes; refresh tokens last seven days and rotate on use.
  Passwords and refresh tokens are stored only as hashes. Refresh replay fails.
- `POST /api/auth/logout` revokes a supplied refresh token. Access tokens already
  issued remain valid until expiration; this is not immediate session revocation.
- Every business endpoint requires `Authorization: Bearer <accessToken>`.
  There is no public registration or additional staff account workflow.
- `/health` is public and reports process liveness only, not database readiness.
- Validation errors use ASP.NET Core ValidationProblemDetails (400).
  Business errors use ProblemDetails (422), missing records use 404, conflicts
  use 409, and invalid authentication uses 401. Internal errors omit private details.

## Endpoint coverage

```text
GET/POST        /api/customers, /api/vendors, /api/products
GET/PUT/DELETE  /api/customers/{id}, /api/vendors/{id}, /api/products/{id}
GET             /api/customers/{id}/ledger, /api/vendors/{id}/ledger
GET/POST        /api/sales, /api/purchases, /api/payments
GET             /api/sales/{id}, /api/purchases/{id}
POST            /api/purchases/{id}/receive
GET             /api/dashboard/summary
GET             /api/reports/sales, /api/reports/purchases, /api/reports/outstanding
GET/PUT         /api/settings, /api/users/me
GET             /api/audit-logs
```

Names, decimal amounts, date-only strings, statuses, and camelCase JSON align
with `src/types` and `src/services/api/endpoints.ts`. Product input `status` is ignored:
stock status is derived. Customer/vendor input `balanceDue` is an opening balance
on creation; on updates it must equal the computed current balance.

Lists return `{ items, total, page, pageSize }`. Page starts at 1; pageSize is 1–100.
`search` and `status` filters are supported on business lists. Documents and payments
support inclusive `from`/`to` dates. Sort uses `sortOrder=asc|desc`; default field is
party/product name or document/payment date. Products also support `sortBy=unitPrice`,
documents support `sortBy=total`. Other sort fields use the default.
Ledgers always use accounting order (date, reference), not arbitrary filters/sorting;
opening balance appears first. Reports return arrays capped at 100 recent records;
this is a basic operational report, not an unlimited export.

## Accounting and inventory behavior

- PKR amounts use two decimal places; each invoice line rounds away from zero.
  No tax or discount is invented because those fields are absent from the current contracts.
- A sale requires positive quantities/prices and unique product lines. It reduces stock
  immediately; insufficient stock rejects the entire operation.
- A purchase creates an `Ordered` payable. Receiving it through `/receive` increases
  stock atomically; a second receive is rejected. Receipt does not create a second payable.
- Customer/vendor balance = opening balance + document grand totals (after discount) − live payments.
- Payments must not exceed the outstanding party balance, must have two decimal
  places at most, and cannot be dated in the future. Each accepted payment is Completed.
- Every payment is one `Payments` row, whichever screen it came from, so Payment Records,
  invoices, balances and ledgers always show the same money:
  - **Order** — the "Amount received/paid" on a sales or purchase order. At most one live per
    document; editing the order adjusts that same payment (never a duplicate), setting it to 0
    deletes it.
  - **Invoice** — a payment recorded on one document from its detail window.
  - **Manual** — a payment entered on Payment Records.
- `PaymentAllocations` record how much of each payment is applied to which document
  (`DocumentId` null = opening balance). Order/Invoice payments are applied only to their own
  document. Manual payments are applied FIFO: opening balance first, then the oldest open
  documents by date and number. No document is ever allocated more than its grand total and a
  payment is never applied to another party's document.
- When a document shrinks, is deleted or moves to another party, its own payments follow it
  (deleted with it, or moved with it) and Manual money applied to it is released and re-applied
  FIFO. Anything that cannot be applied stays on the payment as unallocated customer credit /
  vendor advance (shown as a negative balance) and is used automatically by the next document.
- Changed allocations are soft-deleted and re-inserted rather than edited, keeping history.
- `--migrate` also runs a one-off, idempotent re-allocation for payments that predate allocation
  tracking; `--reallocate` runs it on its own.
- Stock is Out of stock at zero, Low stock at or below reorder level, otherwise In stock.
- Records with accounting history cannot be deleted. Set parties inactive instead.
- Inventory, document, receipt, and payment writes use serializable transactions.
  Concurrent conflicts return 409: refresh and retry, avoiding blind automatic POST retries.
- Dashboard uses UTC dates for periods; the timezone setting is stored for future
  localized reporting. Its weekly bars cover the last seven UTC dates.
- Returns, cancellations, tax, bank imports, password reset/change, and full accounting
  journal reconciliation are not part of this initial API.

## Connect the frontend

For local development, the frontend's `VITE_API_BASE_URL` can be
`http://localhost:5000/api`. Hosted Lovable SSR cannot reach your computer's localhost:
use a separately deployed **HTTPS** API for the hosted site.

Set `Cors__Origins__0` (and numbered additional origins) to the exact frontend origins.
Do not use wildcard CORS. Configure the preview origin only if you want it connected.
The frontend still needs a sign-in screen/session integration: connect `authService`,
resolve browser access tokens with `setAccessTokenProvider`, and pass SSR credentials
per request. Merely setting the base URL does **not** authenticate protected loaders.
No frontend pages or token storage were changed by this backend addition.

## Verify

```sh
dotnet test Ledgerly.slnx --maxcpucount:2
```

For integration checks, run a migrated/bootstrap API against a **disposable test database**.
Set `LEDGERLY_API_URL`, `LEDGERLY_TEST_EMAIL`, and `LEDGERLY_TEST_PASSWORD`, then run:

```sh
python3 tests/smoke.py
```

`python3 tests/payments_smoke.py` (same environment variables) exercises order payments,
FIFO allocation, edits, deletes, credit, vendors and concurrent payments, and checks that
invoices, Payment Records, balances, ledger and statement agree.

The script creates test business records, changes settings, and exercises auth,
refresh replay, CRUD, stock, payments, purchase receipt, ledgers and reports.
Never run it against real business data. Use a fresh database per run.

## Production checklist

Deploy the Docker image on a .NET-compatible host. Use HTTPS at the reverse proxy,
`ASPNETCORE_ENVIRONMENT=Production` (Swagger is then disabled), external PostgreSQL,
strong secrets, narrowly scoped CORS, database backups, and reviewed migration jobs.
Remove bootstrap credentials from runtime configuration after provisioning.
Compose is a loopback-only development setup, not a production deployment template.
