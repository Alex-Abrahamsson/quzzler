# Quzzler

Quzzler is a quiz game for a TV screen, with players using their phones as controllers.

The repository contains both applications:

- `app/` — Next.js frontend
- `backend/Quzzler.Api/` — ASP.NET Core Web API

## Run locally

Start the frontend from the repository root:

```bash
npm install
cp .env.example .env.local
# Set the Firebase web config in .env.local
npm run dev
```

Start the API in a separate terminal:

```bash
cd backend/Quzzler.Api
dotnet run
```

The API health endpoint is available at `/health`. Build the backend solution with:

```bash
dotnet build backend/Quzzler.sln
```

The local API test endpoint is `/api/test`. For deployment, configure
`NEXT_PUBLIC_API_BASE_URL` for the frontend and `AllowedOrigins__0` for the API.
