# Project memory

## Product intent & audience

- ERP-style business workspace (Overview, Sales, Purchases, Customers, Vendors, Products, Payments, Reports, Activity log, Settings) built on Vite + React.
- Data comes from an external ASP.NET Core API authenticated per owner; no dummy/sample data anywhere by explicit user requirement.
- Audience: authenticated business users/owners managing their own records via the live API.
- Sales and Purchase Orders have full Create/Update/View/Soft-Delete end to end.

## Brand personality & voice

- Professional, utilitarian business tool; concise UI copy and clear, actionable error messages.

## Visual design & UX direction

- App shell with sidebar navigation plus a top bar; both include a "Sign out" button.
- Login page at `/login` with email/password fields, inline error messages, and a loading state on submit.
- Empty/error states matter: screens show errors when the API is unreachable or unconfigured.
- Sales/Purchases share one page component parameterized by service: table with search box, payment-status filter (Paid / Partially Paid / Unpaid / Overdue), date-range filters, pagination; row actions open a detail window with printable slip (print styles target the slip only), record-payment control, edit, and confirm-then-soft-delete.
- Sales form: customer optional (walk-in), multiple product lines (product, quantity, optional weight, price, auto line total), plus "description-only sale" mode (description + total amount, no products); discount, amount received, payment method; live grand total and remaining receivable.
- Purchase form: vendor required, at least one product line (purchase price, optional weight); discount, amount paid, payment method; remaining payable; detail window has "Mark received" to restock.
- Pattern to avoid: dummy buttons, placeholder functionality, or "preview data"/sample-data fallbacks.

## Decisions, constraints & rationale

- All routes require an authenticated session; unauthenticated visitors redirect to `/login`, signed-in users on `/login` redirect to the workspace. Post-login returns to the originally requested page (default Overview).
- Auth token in browser storage via a shared session helper (single source of truth); auto-renewed before expiry.
- API base URL via `VITE_API_BASE_URL`; API must run with an owner account (no fallback data).
- SSR disabled app-wide (`ssr: false`) to avoid a TanStack Router auth `beforeLoad` redirect vs hydration race (issue #7947) in installed router versions (1.170.42); workaround chosen over pinning. Route tree is generated (file-based routing).
- Financial records are never permanently deleted — soft delete only, marked "Deleted", kept for history/audit.
- Payment status supports full, partial, and unpaid transactions; edits and deletes must recalculate party balances/ledgers correctly.
- Customer/vendor balances, ledgers, stock, and audit log are updated server-side by the ASP.NET Core API on every create, edit, payment, or delete — frontend does not duplicate these mutations.
- Layering: frontend components kept separate from API services so the backend can be swapped later; service list query parameter names match the backend contract.
- Customer/Vendor create/update contract trimmed: no email, no manual last-order/last-purchase date. Frontend payloads send only name, company, phone, status, balance due; backend request DTO no longer accepts email or the date fields, and the response DTO drops email. Last-activity date is fully server-managed (stamped on create, bumped on sale/purchase); frontend reads `lastActivityAt`, backend response unified to that name. List rows show phone where email used to be.
- Backend contract changes require a rebuild/restart of the ASP.NET Core API on the user's side to take effect.

## Open questions & assumptions

- Single-owner auth model assumed; role-based access beyond authenticated/not is not established.
- Assumed token refresh endpoint exists for silent renewal; mid-session expired/invalid token flow may need a defined redirect/refresh.
- No password reset or account creation flow in the frontend; assumed handled elsewhere.
- If SSR is re-enabled, the redirect-vs-hydration race must be re-addressed.
- Live end-to-end click-through (sale create → payment → print) against the running API has not been manually verified.
- Email tracking for customers/vendors removed by user decision; if email is needed later (e.g., invoicing), the contract must be re-added on both sides.