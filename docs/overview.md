# Plant Care App — Project Overview

A self-hosted, highly customizable web app for tracking owned plants, watering reminders, and care tips. Designed to be deployed via Docker by end users as a personal/home template — **not** a multi-tenant SaaS.

> Source of truth for this document: the root `README.md`. Update both when decisions change.

## Core Features (v1)

- CRUD for owned plants (name, species, room, photo URL, acquired date)
- Watering schedule per plant, derived from a species/profile default but overridable per plant
- "Top up water" prompt for plants in highly permeable (fast-draining) soil: a small mid-cycle drink between full waterings — the watering interval stays as scheduled instead of being shortened
- Daily background check that flags plants due for watering and sends a push notification
- Care tips per species (light, humidity notes, plus markdown care notes covering topics like temperature and fertilizing)
- Simple dashboard: "due today / overdue / upcoming" view
- "Mark as watered" action with a per-plant watering history
- Monthly health checkups: four statuses (sick/bad/good/excellent) answered once a month (prompted on the dashboard and via the ntfy digest); the latest answer adjusts the watering/fertilizing schedule until the next checkup
- Vacation mode: a sidebar page with an on/off switch; once on, the user picks departure and return dates and the app calculates which plants need a drink the day before leaving and how much (pot size × month-based sun/heat factor, survival from per-species dry tolerance). The user can mark plants as covered by a **passive watering aid** (drip bottle, wicking rope, clay spike, capillary mat) and the plan factors its water supply in. The mode **moves every watering that falls inside the chosen window to the day after the return** (dashboard, calendar, ICS and digests all see the shifted schedule; overdue counts from the first day back), snoozes all watering notifications for the timeframe, sends one pre-trip watering digest, and shows absence care tips
- Bilingual UI (English + Polish) with a language switch; localized species profiles, due messages and push notifications

**Explicit non-goals for v1:** multi-user auth, mobile app, cloud sync. The app stays single-user and local-network friendly.

**Optional hardware integration (Epic 11, off by default):** ESP32-class
self-watering / monitoring devices over MQTT, gated by `ENABLE_DEVICES`. Add
devices, link them to plants, see live soil moisture, trigger **Water now**, and
let the scheduled auto-water job run — guarded by a moisture threshold, a
duration cap and a per-day cap. Reference firmware lives in
[`docs/firmware/`](firmware/README.md) and no hardware is required to build or
test it (a stub device stands in). See [`hardware-integration.md`](hardware-integration.md).

## Repository Structure

**Decision: single repo (monorepo) for backend + frontend.** For a project of this size, run by one supervisor + an AI agent, a monorepo is the right call — one Docker Compose file, one set of issues/PRs, no version drift between API and UI. Split into separate repos only if this ever becomes a multi-team or publicly distributed product with independent release cadences.

```
plant-care-app/
├── docker-compose.yml
├── docker-compose.override.yml.example
├── .env.example
├── README.md
├── AGENTS.md                     # working instructions for agents and humans
├── backend/
│   ├── PlantCare.Api/               # ASP.NET Core Web API (.NET 10)
│   │   ├── Controllers/             # REST endpoints
│   │   ├── Models/                  # EF Core entities
│   │   ├── Dtos/                    # Data transfer objects
│   │   ├── Data/                    # DbContext, migrations
│   │   ├── Services/                # scheduling, notification, care-tip logic
│   │   ├── Seed/                    # default species/profile seed data (JSON)
│   │   ├── Program.cs
│   │   ├── PlantCare.Api.csproj
│   │   └── Dockerfile               # for the API service
│   ├── PlantCare.Api.Tests/         # unit/integration tests
│   └── docs/                        # backend documentation
├── frontend/                        # React + Vite SPA
│   ├── src/
│   │   ├── components/              # app components grouped by domain (+ ui/ primitives)
│   │   ├── pages/                   # route views
│   │   ├── api/                     # typed API client helpers
│   │   ├── hooks/                   # custom React hooks for data fetching
│   │   └── lib/                     # utility libraries, config
│   ├── docs/                        # frontend documentation
│   ├── public/                      # static assets
│   ├── index.html
│   ├── vite.config.ts
│   └── Dockerfile                   # for the web service (serves via nginx)
├── mosquitto/                       # Mosquitto broker config (ENABLE_DEVICES)
├── tools/                           # helper scripts (stub-device.py simulator)
└── docs/                            # project-level docs (incl. firmware/ templates)
```

> Note: the legacy `client/` folder and stray top-level `src/` were removed during Step 1 scaffolding; `frontend/` is the canonical SPA location.

## Tech Stack

| Layer | Choice | Notes |
|-------|--------|-------|
| Backend | ASP.NET Core Web API (.NET 10) | REST/JSON API |
| ORM / DB | EF Core + SQLite (default) | Swappable to Postgres via provider change only |
| Scheduling | Coravel (`IInvocable` jobs on a hosted scheduler) | No extra infra; avoid Hangfire/Quartz unless job history/UI becomes a requirement |
| Frontend | React + Vite + TypeScript | SPA, not Next.js |
| UI kit | shadcn/ui + Tailwind CSS | Consistent, accessible components |
| Notifications | ntfy (self-hosted container) | API POSTs to ntfy on due/overdue plants |
| Devices | MQTT (Mosquitto sidecar) + ESPHome/Tasmota firmware | Optional, gated by `ENABLE_DEVICES`; ESP32-class, Home Assistant optional |
| Containerization | Docker Compose | `api`, `web`, `ntfy`, optional `postgres`, optional `mqtt` |

## Data Model

```
PlantProfile (species-level defaults — seedable/customizable)
- Id
- CommonName
- ScientificName (nullable)
- DefaultWateringIntervalDays
- DryToleranceDays (nullable — how long the species endures without water; vacation planning, estimated from the interval when unset)
- LightRequirement (enum: Low/Medium/Bright/DirectSun)
- HumidityNotes
- CareTips (text/markdown)

Plant (user's owned instance)
- Id
- PlantProfileId (FK, nullable — user can create a plant without a profile)
- NickName
- Room (FK to a `Room` entity: name + orientation, optional light/humidity/temperature; replaced the old free-text location, migrated from distinct values)
- PhotoUrl (nullable)
- AcquiredDate
- SoilType (nullable enum: AllPurpose/CactusMix/ChunkyBark/PeatCoco/SemiHydro/SelfWatering — its water permeability scales the watering interval; fast-draining mixes keep the base interval and instead enable the derived "Top up water" task)
- CustomWateringIntervalDays (nullable — overrides profile default)
- LastWateredAt
- SoilWetUntil (nullable — "soil is still wet" deferral that floors the watering due date at its recheck day: the plant is due on that day and overdue counts from it, never from the pre-deferral schedule)
- SoilWetSource (nullable enum: Manual/Sensor — who set the deferral; device state ingestion only refreshes or clears Sensor-owned deferrals and never overrides a human-set one)
- DeviceId (FK, nullable — links the plant to a self-watering/monitoring device; see Device)

WateringLog
- Id
- PlantId (FK)
- WateredAt
- Note (nullable)

CareTask (superseded WateringLog as the typed schedule/log store)
- Type (Watering/Fertilizing/Repotting/TopUpWatering — TopUpWatering rows exist only
  for plants in highly permeable soil; their due date is derived from the watering
  cycle at half its interval)

PlantHealthCheck (monthly checkup answer — immutable history)
- Id
- PlantId (FK)
- CheckedAt
- Status (enum: Sick/Bad/Good/Excellent)
- Note (nullable)

NotificationLog (optional, for dedup/audit)
- Id
- PlantId (FK)
- SentAt
- Type (e.g., WateringDue)

VacationSettings (single row — sidebar switch + dates)
- Id (always 1)
- Enabled
- DepartureDate (nullable, date-only)
- ReturnDate (nullable, date-only)
- PreWaterReminderSentAt (nullable — per-trip dedup of the pre-trip digest)
- PassiveWateringJson (nullable — aids left for the trip: [{plantId, method, days?}]; methods: DripBag/WickingRope/TerracottaSpike/CapillaryMat)

Device (MQTT self-watering / monitoring appliance — optional, ENABLE_DEVICES)
- Id (also the MQTT identifier)
- Name
- Type (enum: Valve/Pump/Sensor)
- CommandStyle (enum: Pulse/OnOff/Tasmota)
- CommandTopic / StateTopic (nullable overrides; default plantcare/{Id}/command|state)
- LastMoisturePct / WaterLevel / LastSeenAt (latest-reading mirror)

DeviceWateringLog (one row per auto-water command, for confirmation + dedup)
- Id, PlantId (FK), DeviceId (FK), SentAt, ConfirmedAt (nullable), ReportedAt (nullable)
```

`PlantProfile` data is seeded from a JSON file in `backend/PlantCare.Api/Seed/` so users can extend/edit species defaults without touching code — this is the main "customization" lever for care tips and default schedules.

## API Surface

```
GET    /api/plants                 list owned plants (+ due status)
POST   /api/plants
GET    /api/plants/{id}
PUT    /api/plants/{id}
DELETE /api/plants/{id}
POST   /api/plants/{id}/water      logs a watering event, updates LastWateredAt
GET    /api/plants/{id}/watering-logs   watering history for a plant (newest first)

GET    /api/plant-profiles         list species/profiles
POST   /api/plant-profiles
PUT    /api/plant-profiles/{id}

GET    /api/dashboard              due today / overdue / upcoming summary

GET    /api/vacation               vacation mode: enabled flag + dates and the computed pre-departure watering plan (which plants, when, how much)
PUT    /api/vacation               enable/disable and set the departure/return dates

GET    /api/devices                list devices (+ latest reading) — ENABLE_DEVICES
POST   /api/devices                create a device
GET    /api/devices/{id}           single device
PUT    /api/devices/{id}           update a device
DELETE /api/devices/{id}           delete a device (linked plants keep existing)
POST   /api/plants/{id}/device-water   publish a "water now" command to the plant's device
```

## Notification Flow

1. Coravel's hosted scheduler fires on a cron from `WATERING_CHECK_CRON` (default `0 8 * * *`).
2. It queries plants where `LastWateredAt + interval <= today`.
3. For each due/overdue plant, POST a message to the `ntfy` container's topic (e.g., `http://ntfy:80/plant-care`).
4. Log the notification in `NotificationLog` to avoid duplicate sends on the same day; a failed send is logged and skipped, never aborting the run.
5. User subscribes to the ntfy topic from their phone/desktop ntfy app or browser.

## Customization Strategy

Since this is meant to be a template others can adapt:

- **Data over code**: species defaults and care tips live in seed JSON, not hardcoded.
- **Env-driven config**: notification schedule, ntfy topic/URL, DB provider connection string, feature flags (e.g., `ENABLE_CARE_TIPS=true`) all come from `.env`.
- **Theming**: keep shadcn/Tailwind config centralized (`src/index.css`, Tailwind v4 CSS-first config) so restyling doesn't require touching component logic.

## Docker Compose (target shape)

```yaml
services:
  api:
    build: ./backend/PlantCare.Api
    env_file: .env
    volumes:
      - plant-data:/data      # SQLite file lives here
    ports:
      - "5001:8080"   # 5000 avoided: macOS AirPlay Receiver binds it

  web:
    build: ./frontend
    ports:
      - "3000:80"
    depends_on:
      - api

  ntfy:
    image: binwiederhier/ntfy
    command: serve
    ports:
      - "8080:80"
    volumes:
      - ntfy-data:/var/lib/ntfy

  mqtt:                       # optional; used only when ENABLE_DEVICES
    image: eclipse-mosquitto:2
    ports:
      - "1883:1883"           # LAN only
    volumes:
      - mqtt-data:/mosquitto/data
      - ./mosquitto/mosquitto.conf:/mosquitto/config/mosquitto.conf:ro

volumes:
  plant-data:
  ntfy-data:
  mqtt-data:
```

Add `postgres` as an optional service later if/when moving off SQLite.

## Conventions

- **Backend**: standard .NET naming (PascalCase for types/members), controllers thin, business logic in `Services/`, DTOs separate from EF entities.
- **Frontend**: functional components, hooks for data fetching (consider TanStack Query for server state), shadcn components composed rather than modified in place where possible.
- **Commits**: small, scoped commits; agentic AI changes should be reviewable in isolated PRs per feature slice (e.g., "add PlantProfile CRUD", "add watering scheduler").
- **Migrations**: every schema change ships with an EF Core migration, committed alongside the code change that needs it.

## Build Order (milestones)

1. Scaffold repo structure + empty Docker Compose (containers boot, health check endpoint responds).
2. EF Core models + SQLite + initial migration (`Plant`, `PlantProfile`).
3. Plant CRUD API + minimal React list/detail views.
4. Watering log endpoint + "mark as watered" UI action.
5. Dashboard endpoint (due today / overdue / upcoming) + dashboard UI.
6. Coravel background job + ntfy integration for due-plant notifications.
7. Care tips display (from `PlantProfile`) in plant detail view.
8. Seed data expansion + polish (shadcn theming, photo upload, empty states).

## Open Questions (resolved)

- **Photo storage:** uploads skipped for v1; `PhotoUrl` holds an externally hosted URL.
- **Watering intervals:** flat profile default with per-plant override; no seasonal rules in v1.
- **ntfy topics:** single topic via `NTFY_TOPIC`; revisit if a second notification category appears.

## Documentation Map

| Location | Contents |
|----------|----------|
| `docs/` (this folder) | Project overview, architecture, cross-cutting decisions |
| `docs/ideas.md` | Post-v1 improvement ideas backlog (parking lot) |
| `docs/improvement-plan.md` | Deliverable chunks derived from the ideas backlog, with proposed branches |
| `docs/hardware-integration.md` + `docs/firmware/` | Device/MQTT design and flash-ready firmware templates |
| `backend/docs/` | API design, data model & EF Core approach, scheduling/notifications, conventions |
| `frontend/docs/` | SPA architecture, state & data fetching, UI kit/theming, API client approach |
