# MediDocs

An enterprise **medical document ingestion pipeline** — upload a PDF / image of a patient intake form, OCR it, extract structured medical entities with AI, store them relationally in MySQL, index them for semantic search, and review everything on an audit dashboard.

Built as a microservices-style full-stack portfolio project.

## Architecture

```
┌────────────┬───────────────┐   upload    ┌────────────────────┐
│  Frontend  │  React + Vite │ ───────────→│   ASP.NET Core API │
│  (Tailwind)│  :3000        │  /api (JWT) │   (pure ADO.NET)   │
└────────────┴───────────────┘             │   :5000            │
                                           └───────┬────────────┘
                                      BackgroundService polls Pending
                                                   │  POST /process
                                                   ▼
                                        ┌──────────────────────┐
                                        │  Python FastAPI       │  :8010
                                        │  OCR + AI extraction  │
                                        │  + vector upsert      │
                                        └──────────────────────┘
```

- **Frontend** — React 18 + Vite 5 + Tailwind 3 (`:3000`). Pages: Login, Upload, Audit dashboard, Semantic Search, Patients.
- **Backend** — ASP.NET Core (`:5000`), **pure ADO.NET** (MySqlConnector + `DBHandler`, no EF), RizikiAPI-style response envelope `{success, message, action, data}`. A `BackgroundService` orchestrates the queue: poll pending documents → call the Python worker → persist results.
- **Worker** — Python FastAPI microservice (`:8010`). Does OCR (PyMuPDF), AI entity extraction (Groq), and vector upsert (Pinecone). Ships with fully offline fallbacks so the whole pipeline runs without API keys.
- **Database** — MySQL 8. Tables: `patients`, `encounters`, `documents`, `audit_trail`.

The **.NET backend orchestrates** the pipeline; the **Python worker owns OCR/AI/vectors** — the microservice boundary. AI keys (Groq / Pinecone) are optional: without them the worker falls back to a local regex parser and a deterministic hash-based local vector index, so the demo works end-to-end offline. Groq has no embedding API, so vectors are always produced locally.

## Project layout

```
backend/MediDocs.API/     ASP.NET Core API (ADO.NET, NLog, JWT)
worker/                   Python FastAPI worker (OCR / AI / vectors)
frontend/                 React + Tailwind SPA
database/schema.sql       MySQL schema + seed data
samples/                  Sample intake PDF for live demo
```

## Prerequisites

- .NET 10 SDK
- Node 18+ / npm
- Python 3.10+
- MySQL Server 8.x (running locally)

## Setup

### 1) Database

Create the database, all tables, the 36 stored procedures and seed data in one
shot. `database/schema.sql` is the **single source of truth** — the API never
creates tables or procedures at runtime (it only calls stored procedures):

```bash
mysql -u root -p < database/schema.sql
```

`schema.sql` is the single, complete source of truth for the schema and every
stored procedure; it is applied by the integration-test fixture, the Docker
Compose init, and CI.

### 2) Backend connection string

Real credentials are kept in `backend/MediDocs.API/appsettings.Development.json` (git-ignored):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=127.0.0.1;Port=3306;User ID=root;Password=YOUR_PASSWORD;Database=medidocs;"
  }
}
```

Cookie-cutter `appsettings.json` keeps a `CHANGE_ME_IN_DEVELOPMENT` placeholder so no real password is committed.

### 3) Python worker

```bash
cd worker
pip install -r requirements.txt
# optional: copy .env.example to .env and add GROQ_API_KEY / PINECONE_API_KEY
uvicorn main:app --host 127.0.0.1 --port 8010
```

### 4) Backend API

```bash
cd backend/MediDocs.API
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

Swagger at `http://localhost:5000/swagger`.

### 5) Frontend

```bash
cd frontend
npm install
npm run dev
```

Open `http://localhost:3000`. The Vite dev server proxies `/api` to `http://localhost:5000`.

## Demo walkthrough

1. **Log in** with a seeded demo user (two-step OTP login: password → OTP):

   | Role  | Username (email)      | Password         |
   |-------|-----------------------|------------------|
   | Admin | `admin@medidocs.local`  | `MediDocs2026!`  |
   | Doctor| `doctor@medidocs.local` | `MediDocs2026!`  |
   | Clerk | `clerk@medidocs.local`  | `MediDocs2026!`  |

   In the demo the OTP is returned inline in the login response, so you can
   complete verification without a real MFA provider. The sidebar is driven by
   the `/api/menus` endpoint, which returns only what that role's `menu_access`
   allows (Admin: Ingestion, Patients, Smart Search, Audit Trail; Doctor:
   Ingestion, Patients, Smart Search; Clerk: Ingestion, Patients).

2. Upload `samples/jane_wanjiku_sample.pdf`. The API saves the doc as `Pending`.
3. The background service forwards it to the worker, which OCRs it and extracts structured fields, upserts a vector, then the API persists the patient + encounter and marks the doc `Completed`.
4. **Audit** page shows the document lifecycle (`Pending → Processing → Completed`) with a full audit trail.
5. **Patients** page lists patients and their encounter timeline.
6. **Search** page runs natural-language semantic search — vector hits hydrated from MySQL, with a relational fallback.

## Security notes

- AI/DB credentials live only in env vars / git-ignored `appsettings.Development.json` / `.env`. No real keys are committed.
- JWT auth guards all `/api` routes via middleware.
