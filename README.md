# Welcome to your Lovable project

This project was built with [Lovable](https://lovable.dev).

## Ledgerly frontend

Ledgerly is an owner-operated small-business workspace. Its dashboard and business sections
currently use clearly labelled, illustrative preview records; no business data is stored yet.

All API communication lives in `src/services`. Page code uses typed models and service methods,
while one shared Fetch client handles the base URL, query parameters, bearer tokens, and HTTP
errors. To point the frontend at an ASP.NET Core API, set `VITE_API_BASE_URL` to its `/api` base
URL (for example, `http://localhost:5000/api`). The selected display currency defaults to PKR and
can be overridden with `VITE_CURRENCY`.

REST paths are centralized in `src/services/api/endpoints.ts`; module services and DTOs are kept
separate so endpoint changes and response-to-screen mappings do not need to be repeated in pages.

## ASP.NET Core backend

The standalone PostgreSQL API lives in `backend`. See `backend/README.md` for
Docker and local .NET setup, owner provisioning, migrations, and verification.
It is not deployed or connected to this preview yet; protected frontend loaders
still need sign-in/session integration and a reachable HTTPS API.

## Build with Lovable

Open your project in the [Lovable editor](https://lovable.dev) and keep building.

- **Ship faster**: describe what you want to build and Lovable handles the code.
- **Stay in sync**: connect the project to GitHub and every change made in Lovable is committed straight to your repository.
- **Full ownership**: this code is yours. Push to your repository and your changes sync back into Lovable, ready for your next prompt.

## Development

Prefer working locally? You need Node.js and npm — [install with nvm](https://github.com/nvm-sh/nvm#installing-and-updating).

```sh
git clone <this-repository-url>
cd <repository-name>
npm i
npm run dev
```

## Built with

- TanStack Start
- TypeScript
- React
- Tailwind CSS
