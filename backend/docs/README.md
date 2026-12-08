# Backend Documentation

ASP.NET Core Web API (.NET 10) — the `backend/PlantCare.Api/` project. REST/JSON API backed by EF Core + SQLite, with a Coravel-scheduled daily watering check that pushes notifications through a self-hosted ntfy container.

> See `../../docs/architecture.md` for the system-level picture.

## Project Layout

```
backend/
├── PlantCare.Api/
│   ├── Controllers/    # REST endpoints (thin — HTTP ↔ DTO mapping only)
│   ├── Models/         # EF Core entities
│   ├── Dtos/           # Request/response DTOs (separate from entities)
│   ├── Data/           # DbContext, EF Core migrations
│   ├── Configuration/  # AddPlantCare registration + config reading/validation
│   ├── Services/       # Business logic: scheduling, notification, care tips
│   │   └── Logging/    # source-generated [LoggerMessage] partial methods
│   ├── Seed/           # Default species/profile seed data (JSON)
│   ├── Program.cs      # Thin composition root
│   └── Dockerfile      # API service image
└── PlantCare.Api.Tests/   # unit/integration tests
```

## API Endpoints

```
GET    /api/plants                 list owned plants (+ due status)
POST   /api/plants
GET    /api/plants/{id}
PUT    /api/plants/{id}            full replace — send every field; `acquiredDate` is required (400 if omitted), `lastWateredAt: null` clears the watering anchor
DELETE /api/plants/{id}
POST   /api/plants/{id}/water      logs a watering event (note + optional `amountMilliliters`, `method`: Tap/Filtered/Rainwater) — marks the Watering care task
POST   /api/plants/{id}/photo      multipart upload (field `file`) — stores the photo, sets PhotoUrl to its /uploads/ path
DELETE /api/plants/{id}/water      undo: removes the newest watering log, rewinds LastWateredAt to the previous one (no-op without logs)
GET    /api/plants/{id}/watering-logs   watering history for a plant (newest first)
GET    /api/plants/{id}/care-tasks      typed care tasks with due info + seasonal/flush hints (incl. the derived TopUpWatering row for permeable soils)
POST   /api/plants/{id}/care-tasks      add a schedule {type, intervalDays, reduceInWinter}
DELETE /api/plants/{id}/care-tasks/{taskId}
POST   /api/plants/{id}/care-tasks/{type}/done   generic "mark as done" (TopUpWatering: 404 when the plant has no top-up task)
GET    /api/plants/{id}/notes           health notes (pinned first, then newest first)
POST   /api/plants/{id}/notes           add a note {text}
PUT    /api/plants/{id}/notes/{noteId}  edit a note's text {text} — 404 when missing or another plant's
DELETE /api/plants/{id}/notes/{noteId}  delete a note — 404 when missing or another plant's
POST   /api/plants/{id}/notes/restore   re-insert a deleted note {createdAt?, text, pinned} (undo); restores unpinned when the 3-pin cap is already reached
PUT    /api/plants/{id}/notes/{noteId}/pin   pin/unpin a note {pinned} — at most 3 pinned per plant (400 beyond); 404 when missing or another plant's
GET    /api/plants/{id}/health-checks   monthly checkup history (newest first)
POST   /api/plants/{id}/health-checks   answer a checkup {status: Sick|Bad|Good|Excellent, note?} — returns the plant with rescheduled due info
GET    /api/plants/{id}/journal         care journal entries (newest first)
POST   /api/plants/{id}/journal         multipart {entryDate?, text?, file?} — photo stored under /uploads plants/{id}/journal/
DELETE /api/plants/{id}/journal/{entryId}

GET    /api/rooms                  list rooms (+ orientation, environment params, plant counts)
POST   /api/rooms                  create room (unique name, 409 on duplicate)
PUT    /api/rooms/{id}             update room
DELETE /api/rooms/{id}             delete room (plants keep existing, RoomId set null)

GET    /api/plant-profiles         list species/profiles
POST   /api/plant-profiles
PUT    /api/plant-profiles/{id}

GET    /api/dashboard              due today / overdue / upcoming summary
GET    /api/calendar.ics           iCalendar (RFC 5545) feed: one recurring all-day event per scheduled plant
GET    /api/insights               read-only collection stats: totals, species diversity, most-neglected, 30-day adherence, on-time streaks, 12-month watering counts

GET    /api/vacation               vacation mode: enabled flag, computed phase (Off/Planned/Active/Ended), stored dates, pre-water day, season drying adjustment, the pre-departure watering plan, the watering-aid picker options and the stored per-plant aids
PUT    /api/vacation               set the trip {enabled, departureDate?, returnDate?, passiveWatering?} — enabling requires both dates (return >= departure, 400 otherwise); the aid list fully replaces the stored one (unknown plant ids dropped); returns the same shape as GET with the plan

GET    /api/reference-data/soil-types   pickable soil types with their watering-permeability factors, the known substrate blends offered as picker presets, and the `topUpWateringEligible` flag for fast-draining mixes (drives the plant-form picker, live preview and the top-up hint)

GET    /api/status                 scheduler cron, last job run, last digest, live ntfy probe (reachable/latency + browser-facing subscribe URL) and the list of configured delivery channels
POST   /api/notifications/test     sends an ad-hoc test push through every configured `INotificationChannel`; body `{ message? }` (blank -> localized default); returns per-channel `delivered`/`error` results and never fails a channel aborts the rest
POST   /api/notifications/run-check runs the daily watering check immediately (same path as the Coravel job; honors the once-per-day digest dedup)

GET    /api/devices                list devices (+ latest reading, plant count)
POST   /api/devices                create device {name, type, commandStyle, commandTopic?, stateTopic?}
GET    /api/devices/{id}           single device
PUT    /api/devices/{id}           update device
DELETE /api/devices/{id}           delete device (plants keep existing, DeviceId set null)
POST   /api/plants/{id}/device-water   publish a "water now" command to the plant's linked device (202; 400 no-device, 502 publish-failed)
```

> The device endpoints and the plant `deviceId`/`soilMoisturePct` fields are
> gated by `ENABLE_DEVICES` (default `false` — every route returns 404 when off).

Profile data: `DiagnosisChecklist` is a validated JSON array (`[{symptom, causes[]}]`, `DiagnosisChecklist.TryValidate`) served inside `PlantProfile` responses and the embedded care tips; `ToxicToPets`/`ToxicToChildren` flags surface on cards, the detail page and the watering digest. `SeedLoader` also scans `SEED_CUSTOM_PATH` (default `/data/seed-custom`, on the plant-data volume) at startup for drop-in `*.json` user species — existing names skipped, malformed files logged and ignored. (single source of truth). ICS output uses CRLF line endings with 74-char folding and text escaping; adherence counts logs in the last 30 days against `window / interval` expectations; a streak is consecutive recent waterings whose gaps stay within `interval + 2` days.

## API Documentation

`GET /openapi/v1.json` serves the OpenAPI 3.1 document (`Microsoft.AspNetCore.OpenApi`); XML doc comments on controllers/DTOs are included. The interactive Swagger UI is served at `/swagger` and points at that document, so endpoints can be browsed and tried out from the browser. Both `/openapi` and `/swagger` are proxied by nginx, and the API is also reachable directly on `5001` in the compose stack.

## Data Model

- **`PlantProfile`** — species-level defaults (common/scientific name, `DefaultWateringIntervalDays`, optional `DryToleranceDays` — how long the species endures without water, used by vacation planning and estimated from the interval when unset, `LightRequirement` enum Low/Medium/Bright/DirectSun, humidity notes, care tips text/markdown). Seeded from JSON in `Seed/`.
- **`PlantProfileTranslation`** — per-language localized profile content (`Language` two-letter code, nullable `CommonName`/`HumidityNotes`/`CareTips`/`DiagnosisChecklist`), FK-cascaded with a unique `(PlantProfileId, Language)` index. The English row on `PlantProfile` stays canonical; reads fall back field-by-field (`ProfileTranslations`). Shipped languages come from `Seed/plant-profiles.<lang>.json` (keyed by the English `commonName`, upserted at startup); PUT `/api/plant-profiles/{id}` in a non-English request language upserts that language's translation row (structural fields stay on the canonical row).
- **`Room`** — a physical room: `Name` (unique), optional `Orientation` (North/East/South/West) and environment params (`LightExposure` reusing the `LightRequirement` scale, `Humidity` Low/Medium/High, `TemperatureCelsius`). Replaced the old free-text `Plant.Location` (migration copies distinct values into rooms and rewires the FK).
- **`Device`** — a self-watering / monitoring appliance (ESP32-class, MQTT-backed): `Name`, `Type` (Valve/Pump/Sensor, stored as text), `CommandStyle` (Pulse/OnOff/Tasmota), optional `CommandTopic`/`StateTopic` overrides, and a latest-reading mirror (`LastMoisturePct`, `WaterLevel` Ok/Low/Empty, `LastSeenAt`). `Plant.DeviceId` references it (SetNull on delete). Reading ingestion over MQTT arrives in a later chunk; the device CRUD + plant link are live behind `ENABLE_DEVICES`.
- **`CareTask`** — one recurring activity per plant+type (`Watering`, `Fertilizing`, `Repotting`, `TopUpWatering`): `IntervalDays` (null = profile default for watering; for `TopUpWatering` null means the derived half-cycle, see "Top-up watering" below), `LastDoneAt`, `ReduceInWinter` (null = profile's `DefaultReduceInWinter`). `CareTaskLog` rows record completions (note + watering-only `AmountMilliliters`/`Method`). This replaced the old `WateringLog` table and the `CustomWateringIntervalDays`/`LastWateredAt` columns (data migrated in `AddCareTasks`); the `/water` and `/watering-logs` endpoints kept their contracts via the task layer.

### Top-up watering (`feature/top-up-water`)

Plants in **highly permeable soil** (fast-draining mixes — `SoilTypes.IsHighlyPermeable`: `CactusMix`, `ChunkyBark`) get a small mid-cycle "top up" drink between full waterings **instead of a shortened watering interval**: permeable types keep their base interval factor at 1.0 (`SoilTypes.Factor`) — retentive/reservoir mixes (`≥ 1`) are unaffected. The top-up is a `CareTaskType.TopUpWatering` row, auto-synced by `TopUpWatering.SyncTask` on plant create/update/water whenever the soil is (or stops being) permeable; a task the user removed is only re-created on the next soil change.

- **Derived schedule** (single source of truth in `WateringScheduleService.GetTopUpDueInfo`): due at **half of the unadjusted watering interval** after the last watering (or after the previous top-up, then one prompt per cycle), health- and winter-scaled like watering but *without* the soil factor (it is the soil's answer to the full cycle). A manual `IntervalDays` on the top-up task replaces the half-cycle with its own clock. Cycles below `MinWateringCycleForTopUp` (3 days), plants without a watering schedule, and top-ups that would land on/after the next watering report `NotScheduled` — the full watering always absorbs the prompt.
- **Interactions**: `POST /api/plants/{id}/water` re-anchors (and re-syncs) the top-up; marking a top-up done **absorbs an already-due/overdue full watering** (the drink counts — `TopUpWatering.AbsorbDueWatering` moves the watering anchor to now; no watering log row) but leaves a non-due watering schedule untouched; `MarkDone` on a plant without a top-up task is a 404 (the row is soil-driven). Watering-status buckets, ICS and insights stay watering-only.
- **API surface**: plant/dashboard DTOs carry `topUpWateringEnabled`/`TopUpWateringStatus`/`TopUpWateringDaysUntilDue`/`TopUpWateringNextDueDate`/`TopUpWateringMessage` (the localized due message from the shared `due.*` catalog); the generic care-task endpoints accept the `TopUpWatering` type; `GET /api/reference-data/soil-types` adds `topUpWateringEligible` per soil. The daily digest gains a "Water top-ups due (N):" section (`digest.topups.*` EN/PL) — or its own digest ("N plants need a water top-up") when nothing needs a full watering; muted/snoozed plants are skipped. Export/import round-trip the task row (no schema change — the type is stored as text, so **no migration**).

- **`PlantNote`** — dated free-text health note per plant (list + create + edit + delete + restore + pin endpoints; pinning pushes the note to the top of the list and is capped at `PlantService.MaxPinnedNotes` = 3 per plant; the restore endpoint re-inserts a deleted note with its original timestamp for undo; cascade-deleted with the plant).
- **`PlantHealthCheck`** — one immutable monthly checkup answer per plant (`CheckedAt`, `Status` enum `Sick/Bad/Good/Excellent` stored as text, optional `Note`; newest-first history endpoint, no edit/delete). The current answer is mirrored on the plant (`HealthStatus`, `LastCheckupAt`) so schedule/dashboard/digest reads never touch the history table. `HealthPolicy` is the single source of truth for the health factors and the 30-day checkup period: watering intervals scale by status (sick ×1.5, bad ×1.25, good ×1, excellent ×0.8) after the soil factor and before the winter doubling; fertilizing is shortened to ×0.8 for excellent plants and *paused* while sick/bad (the due date clamps out to the next checkup day, the soil-wet pattern, with a matching `hint.fertilizingPaused` care-task hint). `Plant.CheckupReminderSentAt` stamps the per-plant ntfy reminder dedup. Plant/care-task/dashboard responses carry `healthStatus`, `lastCheckupAt` and `checkupDue` (true 30 days after acquisition and whenever the last answer goes stale); export/import include the current status and the checkup history.
- **`JournalEntry`** — growth-journal entry per plant: date + optional photo (managed upload) + optional note; feeds the detail-page before/after comparison. Photo files are cleaned up on entry delete and cascade with the plant.
- **`Plant`** — the user's owned instance. Optional FK to `PlantProfile`; `CustomWateringIntervalDays` (nullable) overrides the profile default; tracks `RoomId` (FK, SetNull), `PhotoUrl`, `AcquiredDate`, plus repot-lifecycle fields (`PotSizeCm`, `SoilType`, `PropagatedFrom`). `SoilType` (nullable enum `AllPurpose`/`CactusMix`/`ChunkyBark`/`PeatCoco`/`SemiHydro`/`SelfWatering`, stored as text) has a water-permeability factor that scales the effective watering interval — **fast-draining mixes keep the base interval (factor 1.0)**: their answer to drying out sooner is the derived mid-cycle "top up water" prompt (see **Top-up watering** above and `SoilTypes.IsHighlyPermeable`), not a shortened cycle; retentive/reservoir mixes hold water (factor > 1, water later). See `SoilTypes` and `WateringScheduleService`. `SoilTypes` also carries the known substrate blend names per category (`Mixes`, served on the `soil-types` endpoint) — the old soil-mix catalog folded in as picker presets that resolve to a type (the former `SoilMix` column was backfilled into `SoilType` and dropped in `RemoveSoilMix`). `PlantService` also exposes `RoomLightMatch` on the response: profile `LightRequirement` vs the room's `LightExposure` (`Good` / `SlightlyToo*` / `MuchToo*` — the "wrong room" flag at ≥2 levels), null when either side is unknown. `SoilWetUntil` (nullable instant) records a "soil is still wet" deferral: `WateringScheduleService` floors the **watering** due date at its day (the UTC date part, never pulling it earlier), so the plant is out of the overdue/due buckets (and the digest) while the deferral is pending, resurfaces as due on the recheck day itself, and counts overdue from that day afterwards — a deferral postpones the watering instead of hiding the old schedule; watering clears it. `SoilWetSource` (nullable enum `Manual`/`Sensor`, stored as text) records who set it: device state ingestion refreshes/clears Sensor-owned deferrals only and never overwrites an active Manual one. Set/cleared via `POST`/`DELETE /api/plants/{id}/soil-wet`. The plant also mirrors its current health state: `HealthStatus` (nullable enum `Sick/Bad/Good/Excellent`, stored as text) and `LastCheckupAt` — written from the newest `PlantHealthCheck` by the health-check endpoint — plus `CheckupReminderSentAt`, the notification-only stamp for the monthly digest reminder; see `PlantHealthCheck`/`HealthPolicy` for the schedule factors and the `checkupDue` rule.
- **`NotificationLog`** — audit/dedup for sent notifications (`SentAt`, `Type`), preventing duplicate sends on the same day.
- **`VacationSettings`** — single row (Id fixed to 1, `ValueGeneratedNever`) holding vacation mode: `Enabled`, `DepartureDate`/`ReturnDate` (midnight-UTC date-only instants), `PreWaterReminderSentAt` (the per-trip digest stamp; reset when the dates change) and `PassiveWateringJson` — the aids left for this trip as a JSON array of `{plantId, method, days?}` (`PassiveWateringMethod` stored as text; unknown plant ids dropped on write, a corrupt blob degrades to "no aids"). The window shifts the schedule itself: `WateringScheduleService` floors a **watering** (or derived top-up) due date landing inside `departure..return` to `return + 1` — due dates, buckets, ICS and digests all consume the shifted schedule, and overdue after the trip counts from the first day back (never from the pre-vacation date); overdue from before the departure stays overdue, fertilizing/repotting are untouched. The shift is read through `IVacationWindows` (per-request cached row); callers that need the base schedule — the pre-trip planner and the device auto-water pass, which must keep watering while the user is away — use `GetDueInfo(..., applyVacation: false)` overloads. Survival math: a plant's reach after the pre-trip drink is its species **dry tolerance** (`PlantProfile.DryToleranceDays`, or `DryTolerances.EstimatedDays` from the interval when unset) × the stay-window season factor, **plus** the reach of an assigned passive aid (`PassiveWaterings` default days: drip bag 10 / wicking rope 14 / clay spike 12 / capillary mat 7; user-overridable 1–365, season-scaled too) — that sum decides `PreWater` vs `PreWaterAtRisk` (`coveredUntil` + `shortfallDays` on the DTOs) and the suggested amount (`PotSizeCm` cylinder volume × 20% deep-watering share, 25 ml rounding; unknown pot size → the UI suggests "water until it drains"). `VacationSeasons` owns the monthly sun/heat coverage table. Not part of export/import (device/config state, like `NotificationDigest`).

### Persistence Approach

- **EF Core + SQLite** by default; the SQLite file lives on a Docker volume (`/data`). Postgres is reachable later via a provider/connection-string change only — no query rewrites expected.
- Every schema change ships with an EF Core migration, committed alongside the code change that requires it.
- Seed data is loaded from JSON at startup so users can extend species defaults without touching code.

## Localization

The API speaks two languages — English (canonical/default) and Polish (`pl`). Server-generated text (due messages in plant/care-task DTOs, the watering digest, care-task hints, ICS summaries, quick-action responses, ProblemDetails titles/details) comes from a static message catalog (`Services/Localization/Messages.cs`) behind the scoped `IAppLocalizer`. The language for HTTP requests is resolved from the caller's `Accept-Language` header (the SPA sends its UI language explicitly; unsupported values fall back to English). Background jobs have no request context and use the `APP_LANGUAGE` env default. Plurals use per-language cardinal categories (`one/few/many/other` — Polish needs all three for integers). Enum values keep crossing the wire as stable PascalCase names — the frontend maps them to localized labels; `JobRunLog.Outcome` stays a machine token for the same reason. Profile content localization is per-row (`PlantProfileTranslation`, see Data Model).

## Background Scheduling & Notifications

Handled with **Coravel** — `IInvocable` jobs run on Coravel's hosted scheduler, deliberately chosen over Hangfire/Quartz since a single daily job needs no job-store infrastructure. The scheduled job type must be registered in DI (Coravel resolves invocables via `GetRequiredService`).

Daily check flow (one digest per day, not one message per plant):

1. Coravel fires at the cron from `WATERING_CHECK_CRON` (default `0 8 * * *`).
2. **Vacation mode is the schedule + notification override for the whole chosen timeframe** (`VacationSettings`): every watering due inside `departure..return` is floored to the day after the return (shifted in the plant/dashboard/calendar DTOs and the ICS feed; overdue from the first day back), and while the window covers today nothing watering-related is sent at all — not even plants that were overdue before departure (job outcome `vacation-active`). The day before departure one "Water N plants before your trip" digest (`digest.vacation.*` EN/PL) lists every plant that would go dry away with its pre-calculated amount (pot size × season, see `VacationService`) and, where assigned, the passive watering aid left for it (`digest.vacation.aid` + `digest.vacation.method.*`), once per trip (stamped on `PreWaterReminderSentAt`, reset when the dates change; muted plants stay out of the list). Device auto-watering deliberately reads the unshifted schedule (`applyVacation: false`) — watering while away is the point.
3. Collect due/overdue plants (task interval: `IntervalDays ?? profile default`, soil-permeability scaled, health-status scaled (`HealthPolicy`), winter-doubled when reduced); shared logic lives in `WateringScheduleService`. Plants whose **derived top-up** (permeable soils, see Top-up watering) is due/overdue join a trailing "Water top-ups due (N):" section of the same digest — or its own digest when nothing needs a full watering. Plants with `NotifyEnabled = false` (per-plant mute) or an active `SnoozedUntil` (vacation, set via `/api/plants/{id}/snooze` or `/api/plants/snooze-all`) are skipped. An active `SoilWetUntil` deferral (`/api/plants/{id}/soil-wet`) needs no explicit skip: it moves the watering due date out via `WateringScheduleService`, so the plant is no longer in the due/overdue set until the recheck day.
4. Also collect the monthly **health-checkup reminders**: `checkupDue` plants (30+ days past acquisition or their last answer) not yet nudged within the period (`CheckupReminderSentAt`). They ride the same digest as a trailing "Health checkups due (N):" section, or — when nothing needs water — form their own digest ("N health checkups are due"). The per-plant stamp is only written once a channel delivers, so delivery failures re-try next run; muted and snoozed plants are excluded.
5. Publish ONE digest message (`"N plants need water"`, bulleted lines, `1 plant needs water (1 overdue)` style) through every registered `INotificationChannel`. Priority 5 when anything is overdue, else 3 — delivered to ntfy always, and to Telegram when `TELEGRAM_BOT_TOKEN` + `TELEGRAM_CHAT_ID` are set (email stays unimplemented pending an SMTP decision).
6. Write a `NotificationDigest` row so a second run the same day sends nothing; the digest is only recorded if at least one channel delivered (same-day retry after a total failure).
7. Channel failure must never crash the run — each channel is try/caught; the old per-plant `NotificationLog` table was replaced by the digest log.
8. Quick actions: when `QUICK_ACTION_SECRET` is set, a digest for exactly one due plant carries an ntfy action button POSTing to `/api/plants/{id}/quick-water?key=SECRET` (constant-time compare, in-process sliding-window rate limit of 10/plant+IP per 10 min, every attempt logged). Disabled without the secret (404).

## Configuration (env-driven)

All runtime knobs come from environment variables / `.env`:

| Variable | Purpose |
|----------|---------|
| `WATERING_CHECK_CRON` | Watering-check cron expression (default `0 8 * * *`) |
| `APP_LANGUAGE` | Default language (`en`/`pl`) for server text without a request context (digests); HTTP responses follow `Accept-Language` |
| `NTFY_URL` / `NTFY_TOPIC` | Where notification POSTs go (defaults `http://ntfy:80`, `plant-care`) |
| `NTFY_PUBLIC_PORT` | Host port ntfy is published on; the browser-facing subscribe link is built as `<scheme>://<request host>:<port>/<topic>` so it follows wherever the app is served from (empty → fall back to `NTFY_URL`) |
| `TELEGRAM_BOT_TOKEN` / `TELEGRAM_CHAT_ID` | Set both to also deliver digests via Telegram |
| `QUICK_ACTION_SECRET` / `QUICK_ACTION_URL_BASE` | Shared secret for quick-water buttons / public origin used to build the links |
| `ConnectionStrings__Default` | SQLite path; with the postgres profile use `Host=db;Database=plantcare;Username=plantcare;Password=…` |
| `DB_PROVIDER` | `postgres` forces the Npgsql provider (otherwise inferred from a `Host=` connection string); default SQLite |
| `POSTGRES_PASSWORD` | Password for the optional `db` service under the `postgres` compose profile |
| `PHOTO_STORAGE_PATH` | Directory for uploaded plant photos (default `/data/uploads`, the `plant-photos` volume; override for bare local runs) |
| `ENABLE_CARE_TIPS` | Set to `false` to hide the care tips section on plant detail (default on) |
| `ENABLE_DEVICES` | Gates the self-watering / sensor device surfaces (device endpoints + plant `deviceId`/`soilMoisturePct`); default `false` |
| `MQTT_HOST` / `MQTT_PORT` | Broker the MQTT device bus connects to (defaults `mqtt` / `1883`) |
| `MQTT_USERNAME` / `MQTT_PASSWORD` | Optional broker auth (empty = anonymous, LAN default) |
| `MQTT_TOPIC_PREFIX` | Topic namespace for device command/state topics (default `plantcare`) |
| `MOISTURE_WET_THRESHOLD_PCT` | Moisture at/above which a reading defers the plant via soil-wet (default `60`) |
| `SOIL_WET_DEFER_DAYS` | Days a wet reading pushes the watering due date out (default `1`) |
| `DEVICE_WATERING_CRON` | Cron for the scheduled auto-water job (default `0 8 * * *`) |
| `WATER_MAX_DURATION_MS` | Hard cap on a water command duration (default `60000`) |
| `MOISTURE_AUTO_WATER_THRESHOLD_PCT` | Auto-water only below this moisture (default `40`) |
| `ALLOW_AUTO_WATER_WITHOUT_READING` | Auto-water when there is no reading yet (default `false`) |
| `AUTO_WATER_MAX_PER_DAY` | Max commands per plant per day (default `1`) |
| `WATER_FEEDBACK_TIMEOUT_MS` | Report a command the device never confirmed (default `30000`) |

### Photo storage

`PlantPhotoStorage` (Services) persists uploads under `{PHOTO_STORAGE_PATH}/plants/{plantId}/{guid}{ext}` — jpeg/png/webp/gif only, max 5 MB — and returns the public URL `/uploads/plants/...`. nginx serves that prefix from the same volume (see `docs/architecture.md` decision 7). Replacing a photo deletes the previous managed file best-effort; deleting a plant removes its upload directory.

## Conventions

- Standard .NET naming (PascalCase for types/members).
- Controllers stay thin; business logic belongs in `Services/`.
- DTOs are separate from EF Core entities — never expose entities directly.
- Tests live in `PlantCare.Api.Tests/` (unit + integration).
- Lines are capped at 120 characters. `dotnet format` has no line-length rule, so the cap is
  enforced by `Roslynator.Formatting.Analyzers` (RCS0056, error severity), configured in
  `backend/.editorconfig`. EF migrations are excluded.
- RCS0056 does not flag a line that starts with a string literal (e.g. a `Message = "..."` attribute
  argument), so long messages keep under the cap by splitting the literal with `+` concatenation.
- Logging uses source-generated `[LoggerMessage]` partial methods (`private static partial void LogX(ILogger logger, …)`).
- Warnings are errors and code style runs during the build (`backend/Directory.Build.props` sets
  `EnforceCodeStyleInBuild` + `TreatWarningsAsErrors`; the Roslynator analyzer is referenced there, not per project).
  The SDK is pinned in `global.json` and line endings are LF (`.gitattributes`); CI also runs
  `dotnet format --verify-no-changes` (migrations excluded).
- `LineLengthTests` source-scans both projects for over-length lines RCS0056 skips (string-literal and comment
  lines); `LocalizationCatalogTests` guards `en`/`pl` key parity in `Messages`.
- `PlantCare.Api` generates an XML documentation file; CS1591 is suppressed (requiring a comment on every public
  member is a separate effort).
- `Program.cs` is a composition root: services register in `PlantCareServiceCollectionExtensions.AddPlantCare`
  (`Configuration/`), and a malformed port env var fails fast at startup rather than silently falling back.
