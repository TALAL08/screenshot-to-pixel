# Project memory

## Product intent & audience

- ERP-style business workspace (Overview, Sales, Purchases, Customers, Vendors, Products, Payments, Reports, Activity log, Settings) built on Vite + React.
- Data comes from an external ASP.NET Core API authenticated per owner; no dummy/sample data anywhere by explicit user requirement.
- Audience: authenticated business users/owners managing their own records via the live API.

## Brand personality & voice

- Professional, utilitarian business tool; concise UI copy and clear, actionable error messages.

## Visual design & UX direction

- App shell with sidebar navigation plus a top bar; both include a "Sign out" button.
- Login page at `/login` with email/password fields, inline error messages for failed credentials, and a loading state ("Signing in…") on the submit button.
- Empty/error states matter: with sample data removed, screens show error states when the API is unreachable or unconfigured.
- Pattern removed and to be avoided: "preview data" banners / sample-data fallbacks.

## Decisions, constraints & rationale

- All routes require an authenticated session; unauthenticated visitors are redirected to `/login`, and signed-in users visiting `/login` are redirected to the workspace.
- Post-login redirect returns the user to the originally requested page, defaulting to Overview.
- Auth token is kept in browser storage via a shared session helper (single source of truth — avoid hardcoded storage keys); token is auto-renewed before expiry so sessions aren't interrupted mid-work.
- API base URL is configured via `VITE_API_BASE_URL`; the API must be running with an owner account created for the app to function (no fallback data).
- Route tree is generated (file-based routing); test suite (7 tests) and production build pass.

## Open questions & assumptions

- Assumed single-owner auth model with email/password login; role-based access (beyond authenticated/not) is not yet established.
- Assumed token refresh endpoint exists on the API to support silent renewal.
- Behavior for expired/invalid tokens mid-session (beyond proactive renewal) may need a defined redirect/refresh flow.
- No password reset or account creation flow in the frontend yet; assumed handled elsewhere.