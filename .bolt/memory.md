# Project memory

## Product intent & audience

- ERP-style business workspace (Overview, Sales, Purchases, Customers, Vendors, Products, Payments, Reports, Activity log, Settings) built on Vite + React.
- Data comes from an external ASP.NET Core API authenticated per owner; no dummy/sample data anywhere by explicit user requirement.
- Audience: authenticated business users/owners managing their own records via the live API.
- Backend work (13 tests) and frontend (7 tests, production build) are complete and passing.

## Brand personality & voice

- Professional, utilitarian business tool; concise UI copy and clear, actionable error messages.

## Visual design & UX direction

- App shell with sidebar navigation plus a top bar; both include a "Sign out" button.
- Login page at `/login` with email/password fields, inline error messages for failed credentials, and a loading state ("Signing in…") on the submit button.
- Empty/error states matter: screens show error states when the API is unreachable or unconfigured.
- Pattern to avoid: "preview data" banners / sample-data fallbacks.

## Decisions, constraints & rationale

- All routes require an authenticated session; unauthenticated visitors are redirected to `/login`, and signed-in users visiting `/login` are redirected to the workspace.
- Post-login redirect returns the user to the originally requested page, defaulting to Overview.
- Auth token is kept in browser storage via a shared session helper (single source of truth — avoid hardcoded storage keys); token is auto-renewed before expiry.
- API base URL configured via `VITE_API_BASE_URL`; API must be running with an owner account created (no fallback data).
- Server-side rendering is disabled app-wide (`ssr: false` everywhere): the auth `beforeLoad` redirect (e.g. `/dashboard` → `/login`) raced React hydration and caused a known TanStack Router hydration mismatch (issue #7947). With SSR off, the server delivers only a page shell, eliminating server/client tree divergence. All pages render client-side anyway since auth checks live in browser storage.
- Installed router stack (`@tanstack/react-router` 1.170.42 / `router-core` 1.171.35) still exhibits the race in this combination; the SSR-off workaround was chosen over version pinning.
- Route tree is generated (file-based routing).

## Open questions & assumptions

- Assumed single-owner auth model with email/password login; role-based access (beyond authenticated/not) is not yet established.
- Assumed token refresh endpoint exists on the API to support silent renewal.
- Behavior for expired/invalid tokens mid-session (beyond proactive renewal) may need a defined redirect/refresh flow.
- No password reset or account creation flow in the frontend yet; assumed handled elsewhere.
- If SSR is ever re-enabled, the redirect-vs-hydration race must be re-addressed (framework fix or restructured guards).