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
`NEXT_PUBLIC_API_BASE_URL` and `NEXT_PUBLIC_SITE_URL` (used in the join QR code)
for the frontend, and `AllowedOrigins__0`, `Firebase__DatabaseUrl` and
`Firebase__CredentialsJson` for the API.

The API removes rooms older than `RoomCleanup:MaxAgeHours` (default 6) every
`RoomCleanup:IntervalMinutes` (default 30). On Azure App Service, enable
**Always On** so the background cleanup keeps running.

Questions live in the Firestore `questions` collection
(`category`, `text`, `options` (4), `correctIndex`). If the collection is empty
on startup, the API seeds it from `backend/Quzzler.Api/Data/questions.seed.json`.
Each game picks `Rooms:QuestionsPerGame` (default 10) random questions.
The API also needs `Firebase__ProjectId`.
