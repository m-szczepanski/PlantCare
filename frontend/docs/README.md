# Frontend Documentation

React + Vite + TypeScript single-page app — the `frontend/` directory. Consumes the backend REST API and is served by nginx in the Docker Compose `web` service.

> See `../../docs/architecture.md` for the system-level picture.

## Project Layout

```
frontend/
├── src/
│   ├── components/     # app components, grouped by domain (tests colocated)
│   │   ├── ui/         # generated shadcn primitives (never edited in place)
│   │   ├── layout/     # AppShell, Breadcrumbs, scroll restoration, shortcuts
│   │   ├── theme/      # ThemeProvider + theme/language toggles
│   │   ├── plants/     # plant card/form/photo, pickers, plant badges
│   │   ├── plant-detail/ # detail-page cards (care, notes, journal, health)
│   │   ├── dashboard/  # stats strip + checkup banner
│   │   ├── charts/     # monthly bar chart + watering history
│   │   ├── setup/      # first-run gate + wizard
│   │   └── shared/     # cross-page pieces (EmptyState, NoPlantsEmptyState)
│   ├── pages/          # route views (React Router paths)
│   ├── api/            # typed API client helpers
│   ├── hooks/          # custom React hooks for data fetching
│   └── lib/            # utility libraries, config
├── public/             # static assets
├── index.html
├── vite.config.ts
└── Dockerfile          # web service image (serves via nginx)
```

`components/` is grouped by the domain a component serves, one level deep, with each test next to its component (React's file-structure FAQ: group by feature, avoid deep nesting, colocate what changes together). `ui/` stays flat: the shadcn `components.json` alias and the `no-restyle` exemption in `.oxlintrc.json` both target `src/components/ui/**`, so generated primitives are imported from there unchanged. New app components go in the folder of the domain they belong to; add a new folder only when a domain appears.

## Approach

### Build toolchain

- Node 26+ (`engines` in `package.json`) — the Dockerfile builds on `node:26-alpine` and CI matches. Toolchain: Vite 8 (Rolldown), `@vitejs/plugin-react` 6, Vitest 5 + Testing Library, TypeScript 7, oxlint.
- Bundle chunking uses Vite 8's `build.rollupOptions.output.codeSplitting.groups` (`markdown` = `react-markdown` + its deps, `vendor` = `react`/`react-dom`/`react-router-dom`/`@tanstack/react-query`) because Rolldown dropped Rollup's object-form `manualChunks`.
- `overrides.postcss-selector-parser` forces `^7.1.6` for the version `@tailwindcss/typography` pins (`6.0.10`, advisory GHSA-rj75-hqrm-r3gf); the generated CSS is byte-identical under the override.
- TypeScript 7 removed `baseUrl`; the `@/*` path alias resolves relative to `tsconfig.json` via `paths` alone.

### SPA, not SSR

No Next.js / server-side rendering. This is a personal, self-hosted app on a local network — a static SPA behind nginx is the simplest deployment that still gives a full app experience.

### UI Kit: shadcn/ui + Tailwind CSS

shadcn/ui is the single source for all visuals in this app. The project is registered via
`frontend/components.json`, so any component can be pulled in with:

```bash
npx shadcn@latest add <component>   # e.g. dialog, select, table, sonner
```

This drops the canonical component source into `src/components/ui/` and installs its Radix /
cva / lucide dependencies. See `components.json` for the active preset (`new-york` style,
`cssVariables`, green brand accent, `@/` path alias).

- shadcn components are **composed, not modified in place** — extend via wrapper components (e.g. `src/components/plants/DueStatusBadge.tsx`, `src/components/plants/PlantForm.tsx`, `src/components/plants/PlantCard.tsx`, `src/components/plants/PlantPhoto.tsx`, `src/components/plant-detail/CareTipsCard.tsx`) when customization is needed.
- `PlantPhoto` renders the profile `PhotoUrl` (lazy, `alt` = nickname) on cards and detail, swapping in a dashed placeholder illustration when there is no photo or the image fails to load (`onError` fallback). Uploaded photos live under `/uploads/...` (served by nginx from the shared `plant-photos` volume); the detail page's "Upload photo" button posts multipart to `POST /api/plants/{id}/photo` via `useUploadPlantPhoto`. The URL field in the plant form remains for externally hosted photos. On the detail page the photo sits to the **right** of the Details card on `lg+` and is **exactly as tall as the card**: a `relative` wrapper carries the layout (`lg:self-stretch`, no fixed height) and the `PlantPhoto` is `absolute inset-0 h-full w-full` with `object-cover` cropping — the absolute image contributes no intrinsic height, so the card defines the row and the photo fills it (class-based stretch on the replaced `<img>` itself proved unreliable in Chrome; measured via headless Chrome to keep them equal). Stacked on top with a `3/4` portrait ratio on mobile.
- `PhotoPicker` (`src/components/plants/PhotoPicker.tsx`) is the shared file-picker block in `PlantForm` (add **and** edit; the setup wizard's plant step inherits it): the button opens the OS picker (`accept` limited to jpeg/png/webp/gif — camera on phones), a thumbnail previews the selection via `URL.createObjectURL` (revoked on change), "Remove" clears it, and >5 MB / wrong-type files are rejected inline (`role="alert"`) before any request. `PlantForm.onSubmit(input, photoFile)` hands the file to the caller; `PlantFormPage` and the wizard save the plant first, then upload through `useUploadPlantPhotoToId` (the endpoint is per-plant, so the upload rides on the saved id; the hook owns invalidation + toasts). The external-URL input stays below as a fallback — a picked file replaces it server-side.
- `PlantCard` layout: a full-width `PlantPhoto` banner across the top (`aspect-16/7`, edge-to-edge via the card's `overflow-hidden`), then name (`text-xl`), room line (compass icon + light-match badge when set), species line (with the toxicity warning icon), and the badge row: `DueStatusBadge` (short status **text + icon** — accessible without relying on color) plus `HealthBadge`/checkup prompt when present. `DueCount` — days-until-due as the primary number ("3 / days overdue" red, "Now / due today", "4 / days to go", "— / not scheduled") — sits top-right next to the name. A `mt-auto` footer block (top border) carries two icon rows — relative "Watered 3 days ago" (`src/lib/dates.ts`, with a "Soil wet — recheck {date}" suffix through the whole recheck day (`soilWetPending` in `src/lib/dates.ts`, mirroring the server's UTC-day clamp)) and "Next due {date}" (falling back to "Every N days" / "No watering schedule") — with the Water button beneath; cards in a grid stretch to equal height (`h-full` card + `li`). When `topUpWateringEnabled` a third footer row (droplet icon, `role="status"`) shows "Top up water: {due message}" — the derived mid-cycle prompt for permeable soils.
- Health checkups (Epic 10): `HealthBadge` maps the `HealthStatus` enum to a variant+icon pair (Sick/HeartCrack destructive, Bad/ThumbsDown outline, Good/ThumbsUp secondary, Excellent/Sparkles default — icon **and** text, never color alone). `HealthCheckCard` on the detail page shows the current status + "Last checkup {date}" (or "no checkup yet"), a `role="status"` due prompt while `checkupDue`, an optional note field and the **one-tap four buttons** (order Sick→Excellent from `HEALTH_STATUSES` in `src/lib/health.ts`) posting `POST /api/plants/{id}/health-checks` via `useAddHealthCheck`, plus the checkup history (everything after the newest entry) — logging a checkup also refreshes the care-tasks card since the schedule shifts. `CheckupBanner` sits under the stats strip on the dashboard: title + pluralized "N plant(s) are due…" + one chip-link per due plant to its detail page. All strings under `health.*` (EN/PL), toasts under `toasts.checkup*`.
- Profile care tips render via `react-markdown` (markdown text from `PlantProfile.CareTips`); no raw-HTML plugin is enabled, so profile text is XSS-safe. Output is styled with `@tailwindcss/typography` (`prose prose-sm prose-neutral dark:prose-invert max-w-none` on the care-notes block in `CareTipsCard`) — headings, lists, links and quotes all theme-aware. A TOC for very long tips is not built (seed tips are short; revisit with `feature/seed-expansion`).
- All base tokens (colors including `popover`, `chart`, `sidebar`, light + dark) and the theme mapping (`@theme inline`, radius scale, `dark` variant) live in `src/index.css` — Tailwind v4 CSS-first config, no `tailwind.config.ts`. Animations come from `tw-animate-css`, markdown prose from `@tailwindcss/typography` (loaded via `@plugin`). Restyling should never require touching component logic.
- Existing primitives: `button`, `input`, `label`, `card`, `badge`, `select`, `dropdown-menu`, `sidebar` (+ `sheet`, `separator`, `skeleton`, `tooltip` pulled in by it), `sonner`, `popover` + `command` + `dialog` (profile combobox), `alert-dialog`. Add more as features need them.

### Forms

- `PlantForm` also edits the repot-lifecycle fields (pot cm, soil type, propagated-from) and a "Reduce watering in winter" checkbox (`reduceInWinter`, doubles the interval Dec–Feb; profiles can default it).
- Soil type picker: a `SoilType` `Select` in the plant form is populated from `GET /api/reference-data/soil-types` (`useSoilTypes`), so the permeability factors stay server-owned (single source of truth). The live next-due preview multiplies the base interval by the selected type's factor via `applySoilFactor` (`src/lib/soilTypes.ts` — rounding matches the backend's away-from-zero), and a hint line explains the adjustment (e.g. "Semi-hydroton (LECA) changes watering from 10 to 13 days"). Each type also lists its known substrate blends (`mixes` from the same endpoint — the merged old soil-mix catalog) as extra selectable options under the type; picking a blend stores the underlying `SoilType`. Fast-draining types (`topUpWateringEligible` from the same endpoint) keep the base interval and show an extra hint line promising the mid-cycle "top up water" prompt.
- `PlantForm` UX: the species profile picker is a searchable combobox (`ProfileCombobox` = Popover + Command); a `role="status"` line previews the effective next watering date (custom interval wins, otherwise profile default, otherwise "no schedule"); `acquiredDate` defaults to today for new plants; the custom-interval placeholder shows the selected profile's default.
- API 400 responses with `ProblemDetails.errors` map to per-field messages via `splitApiError` (`src/lib/validation.ts`) — PascalCase keys become camelCase field names, inputs get `aria-invalid`; only non-field errors (e.g. unknown profile) render as the banner above the buttons.
- `CareTasksCard` (detail page) is the generic typed-task UI: each task row shows the due message (destructive when overdue) and the server's seasonal hint ("Winter rest…", flush reminder, "Winter: watering interval is doubled"), with "Mark done" per type, an "Add fertilizing" interval/skip-winter form and "Add repotting (yearly)". The derived `TopUpWatering` row (permeable soils) rides the same card: label "Top up water", server hint explaining the small drink, "Mark done" (which absorbs an already-due full watering) and "Remove"; it is never added from the UI — the plant's soil type drives it. Mutations live in `useCareTaskMutations(plantId)` (`src/hooks/usePlants.ts`).
- Reminder controls: the plant form has a "Send watering reminders for this plant" checkbox (`notifyEnabled`); detail offers per-plant vacation snooze (3/7/14/30 days + resume, `useSnoozePlant`/`useUnsnoozePlant`), the dashboard has a "Snooze all" vacation control (`useSnoozeAllPlants`). Notifications themselves are a backend concern (daily digest, see `backend/docs/README.md`).
- Soil-wet deferral: the detail page has a "Soil is still wet" control (`useSetSoilWet(id)` with a 2/3/5/7-day recheck picker; when a deferral is active it shows "deferred until …" + "Check now" to clear via `useClearSoilWet(id)`), posting to `POST`/`DELETE /api/plants/{id}/soil-wet`. It pushes the watering due date out (the backend schedule floors it at the recheck day), so the plant drops out of the overdue/due buckets until the recheck day, resurfaces as "due today" on that day, and counts overdue from the recheck day afterwards; watering clears it. The active/expired switch is `soilWetPending` (`src/lib/dates.ts`) — date-based, agreeing with the server's UTC-day clamp — used by both this control and the read-only "Soil wet — recheck {date}" note on `PlantCard`. Distinct from vacation snooze (notification-only); both are independent.
- Watering details: `plantsApi.water(id, details?)` sends `{note?, amountMilliliters?, method?}`; history rows render amount + method when set. `useWaterPlant`'s variables carry the same shape.
- Pinnable notes (`feature/pinned-notes`): `usePlantNotes` feeds both a `PinnedNotesCard` rendered immediately after the Care tips card and the regular Notes card. `PinnedNotesCard` renders pinned notes as shadcn `Card`s (matching the surrounding page) in a responsive grid — one note spans the full width, two share it, three use 2 columns on tablet and 3 on desktop. Each note carries a pin toggle in the top-right corner (filled `Pin` button with `aria-pressed`) that unpins it; note text is clamped to a few lines on wider screens and expands on hover/focus (full text on mobile, where hover is unavailable). Pinned notes appear only in the top card; unpinned notes appear only in the Notes card (each with a pin button), toggled through `useSetNotePinned` → `PUT /api/plants/{id}/notes/{noteId}/pin`. Pin buttons disable and a hint appears at the server-enforced limit of 3 pinned notes per plant; the list order (pinned first) is server-owned. Editing and deleting live **only in the Notes list**, so a pinned note must be unpinned first — its card offers just the unpin toggle. Unpinned notes can be edited inline (`NoteEditForm` swaps the text for a `textarea` with Save/Cancel, `useUpdatePlantNote` → `PUT /api/plants/{id}/notes/{noteId}`); deleting is optimistic and offers an **Undo** toast (`useDeletePlantNote` → `DELETE /api/plants/{id}/notes/{noteId}`, Undo → `POST /api/plants/{id}/notes/restore`) instead of a confirm dialog, mirroring the watering undo. Note text renders `whitespace-pre-wrap break-words` in the list, and the new-note `textarea` caps at 2000 chars with a live counter (Cmd/Ctrl+Enter adds).
- `WateringHistoryChart` renders the last 6 months of watering counts as simple div-bars above the history list; it shares the `MonthlyBarChart` component with the Insights page (uses the `chart-1` token, no chart library), counts are grouped by local month from the naive-UTC log timestamps, an sr-only table exposes the localized month labels + data, and it hides itself when the window is empty.
- jsdom needs `ResizeObserver`/`scrollIntoView` stubs (in `src/test/setup.ts`) for Popover/Command/dialog rendering in tests.

### List filtering

- Plant list query state (search text, due filter, sort key) lives in `PlantsPage`; the pure logic is `filterPlants` in `src/lib/plantFilters.ts` (client-side, single-user dataset, no mutation of the input). The search input keeps the accessible name "Search plants" (the `keyboard-shortcuts` chunk will focus it via `/`). No-results is a distinct empty state with a clear-filters action, separate from "No plants yet".
- The list state is synced to URL search params (`?q=&due=&sort=`, defaults omitted, `replace: true`) — shareable deep links and back-navigation restore filters automatically.

### Routing & Shortcuts

- `Breadcrumbs` (shadcn-less, hand-rolled) renders at the top of the plants list, plant detail (ends with the plant's nickname, `aria-current="page"`) and the plant form; ancestor crumbs are links.
- `ScrollRestoration` (mounted in `AppShell`) remembers window scroll per router `location.key` and reapplies it when returning forward/back; a new history entry (no saved offset) scrolls back to the top. Plant detail URLs (`/plants/:id`) remain the deep-link unit.
- `KeyboardShortcuts` (mounted in `AppShell`): `n` → new plant, `w` → water the focused card (the card carries `data-plant-card`, the button `data-water-button`; focus reaches the card's link/button, not a non-interactive wrapper), `/` → focus `#plant-search` (only present on the plants list). Ignored while typing in inputs and when modifier keys are held; the Water/Add buttons carry `title` hints.

### Feedback & Toasts

- All mutation hooks report success/failure through the `sonner` toast system; `<Toaster />` is mounted once in `src/main.tsx` (top-center).
- `src/lib/toast.ts` centralizes the rules: `toastError(title, error)` derives the description from the API error (`ApiError.detail` first, so 400 validation messages surface), plus `errorMessage()` for anything that still needs inline rendering.
- Mutation hooks (`useCreatePlant`, `useUpdatePlant`, `useDeletePlant`, `useWaterPlant`) fire the toasts themselves — pages do not message on their own; query/load errors remain inline banners.
- The `ui/sonner.tsx` wrapper deviates from the generated shadcn version: it reads `resolvedTheme` from `ThemeProvider` (this repo has no next-themes). If it is ever re-added via the CLI, that wiring must be restored.

### Loading & Empty States

- Loading uses card-shaped skeletons, never plain text: `PlantCardSkeleton` (mirrors the card's banner-photo + body + footer shape) / `PlantCardSkeletonGrid` for the dashboard and plants list, `PlantDetailSkeleton` for the detail page. Each exposes a `role="status"` container with an sr-only "Loading…" label and `aria-hidden` placeholder cards.
- Empty states share one `EmptyState` component (icon + title + description + optional action). Consistent usages: `NoPlantsEmptyState` (dashboard + plants list), the "No waterings logged yet" block on the detail page, and the "Plant not found" 404 state (`ApiError.status === 404` on the detail page).
- Query/load **errors** stay inline destructive banners (a 404 on the detail page is treated as not-found, not an error); mutation failures go to toasts.

### PWA / Installability

- `public/manifest.webmanifest` declares the standalone app (name, `start_url: /`, `theme_color #16a34a`) with 192/512 + maskable icons; `index.html` links it plus favicon (SVG with PNG fallback), `apple-touch-icon`, theme-color, and the mobile-web-app meta tags.
- Icons are generated deterministically from `scripts/generate-icons.mjs` (pure Node, no image deps): `node scripts/generate-icons.mjs` regenerates everything under `public/icons/`; `public/favicon.svg` is the same leaf mark in vector form.
- `nginx.conf` serves `.webmanifest` as `application/manifest+json` (nginx's default mime types don't know the extension).
- No service worker in v1 — install works without one; offline caching stays out of scope (see project non-goals).

### App Shell

- `src/components/layout/AppShell.tsx` is the single layout wrapper (used by `App.tsx`): a persistent shadcn sidebar with the brand and the main nav (Dashboard / Calendar / Insights / Rooms / Profiles / Status / Plants / Add plant), an active-item state driven by the route, a sticky `h-16` top bar on mobile (sidebar trigger + brand), and the theme + language toggles. The page column is a generous `max-w-7xl` (`px-4 sm:px-6 lg:px-8`) so the tile grids breathe on wide screens, and page titles are `text-3xl`. `/wall` deliberately renders outside the shell.
- The sidebar's links (nav items + brand) call `useSidebar().setOpenMobile(false)` on click (`feature/sidebar-behaviour-mobile`): on phones the off-canvas sheet navigates **and** dismisses in one tap instead of covering the page; desktop is unaffected. The wiring lives in `AppShell`'s inner provider child (`ui/sidebar.tsx` stays generated and untouched).
- The responsive "is mobile" state comes from `src/hooks/use-mobile.tsx` (shadcn's `useIsMobile`).

### First-Run Setup

- `SetupGate` (`src/components/setup/SetupGate.tsx`) wraps the shell in `App.tsx`: on load it reads the shared `["plants"]`/`["rooms"]` queries; when **both lists are empty** the app is treated as launching for the first time and `SetupWizard` replaces the shell (API failures fall through to the normal app). The decision is latched per page load so the wizard never unmounts mid-flow; on finish the gate invalidates all queries and renders the shell. Rooms/plants are never auto-created anywhere (the startup seed is the species profile catalog only), so a fresh database is exactly what triggers the wizard.
- `SetupWizard` (`src/components/setup/SetupWizard.tsx`) is a five-step card flow: Welcome → Rooms → Plants → Theme & language → All set. Rooms step reuses `useCreateRoom`/`useDeleteRoom` (name only; orientation/environment stay on `/rooms`); Plants step embeds the full `PlantForm` (remounted via `key` after each successful create so several plants can be added in a row); the preferences step writes through the existing `useTheme().setTheme` and `setLanguage()` (same `localStorage` keys as the shell toggles). Rooms/Plants steps can be skipped; the finish step summarizes the counts. All strings live under the `setup.*` i18n keys (`en`/`pl`), with Polish plural forms for the "N plants added" line.


### Internationalization (i18n)

- `i18next` + `react-i18next` are initialized in `src/i18n/index.ts` with bundled `en`/`pl` catalogs (`src/i18n/locales/*.json`); `src/main.tsx` imports it once. Components use `useTranslation()`, non-React helpers (`src/lib/*`, mutation hooks) use `i18n.t` directly.
- The language preference persists in `localStorage` under `ui-language` (same pattern as `ui-theme`) and defaults to the browser language (`pl` when it starts with `pl`). Changing it sets `<html lang>`, re-renders all text, and triggers a full query invalidation in `AppShell` so server-generated strings (due messages, localized profile content) refetch.
- `src/components/theme/LanguageToggle.tsx` is the dropdown control (English/Polski), sitting next to the `ModeToggle` in the app shell's top bar.
- The API client (`src/api/headers.ts`) sends `Accept-Language` with the active UI language on every request (including multipart uploads), so the backend localizes `dueMessage`, hints and ProblemDetails accordingly.
- Plurals use i18next's `_one/_few/_many/_other` suffixes resolved via `Intl.PluralRules` — Polish forms (1 dzień / 2–4 dni / 5+ dni) need all three; the `count` option drives the choice.
- Date/number formatting and `localeCompare` sorting pass `i18n.language` to `toLocale*`/collation, so Polish month names and diacritic ordering follow the UI language. Calendar-day values (`acquiredDate`, `nextDueDate`, journal `entryDate`) go through `formatDate`/`parseDateOnly` (read the `yyyy-mm-dd` prefix as a local day, no timezone shift) while instants (`lastWateredAt`, `soilWetUntil`, `snoozedUntil`) go through `formatInstant`/`parseInstant` (naive-UTC gets a trailing `Z`); "today" defaults are built from local parts via `dateKey`.
- Tests run in English (`src/test/setup.ts` pins `i18n.changeLanguage("en")`); `LanguageToggle.test.tsx` covers the switch itself.

### Theming

- `src/components/theme/ThemeProvider.tsx` provides `useTheme()` with three modes: `light`, `dark`, `system`. The preference persists in `localStorage` under `ui-theme` (reads/writes are wrapped in `try/catch` so private mode never crashes the first render) and defaults to `system`; in system mode the app follows `prefers-color-scheme` and reacts to live changes.
- `src/components/theme/ModeToggle.tsx` is the dropdown control for the preference; it lives in the app shell's top bar (`src/components/layout/AppShell.tsx`).
- Dark mode is class-based (`dark` on `<html>`); a small inline script in `index.html` applies the class before first paint to avoid a theme flash.
- Tokens themselves stay centralized in `src/index.css` — the provider only toggles the class.

### Mobile

- `src/lib/ui.ts` holds the shared responsive classes: `touchButton` (≥44px targets below `sm`), `touchField` (h-11 + `text-base` on phones to stop iOS focus-zoom, compact from `sm`), `touchIcon`.
- Audit (phone width ~360–390px): dashboard/list/detail cards are single-column grids; headers wrap (`flex-wrap`); action rows wrap; long plant names break (`break-words`); sidebar collapses to the off-canvas sheet with a 44px trigger; theme toggle stays 44px on mobile. Tapping any sidebar link (nav item or brand) navigates and auto-closes the sheet (`feature/sidebar-behaviour-mobile`). Generated shadcn files are untouched — classes are passed in at usage sites.
- Mobile UX round on the same branch (`feature/sidebar-behaviour-mobile`): the **calendar** drops the 7-column grid below `sm` — days stack as full-width rows with the weekday inline, the weekday header hides, month-view empty cells disappear, and the month toolbar wraps with 44px chevrons. **`MonthlyBarChart`** (Insights + watering history) scrolls horizontally instead of squishing 12 labels — the row sits in an `overflow-x-auto` wrapper and every column carries `min-w-10`. The five bare native `<select>`s (dashboard "Snooze all", detail snooze + soil-wet, journal compare) use `touchField` (44px + `text-base` — no iOS focus zoom). Every `size="sm"` action button in a core tap flow gained `touchButton` (care-task mark-done/remove, dashboard grouping toggles + "Water all", detail snooze/soil-wet buttons, room/device card footers, profile edit, journal delete, note-editor save/cancel), and the dashboard toolbar wraps.

### Server State & Data Fetching

- Typed API client helpers live in `src/api/` — all HTTP access goes through them; components never call `fetch` directly.
- Custom hooks in `src/hooks/` wrap the API client for component consumption (TanStack Query is the recommended fit for server state: caching, invalidation after mutations like "mark as watered").
- Pages in `src/pages/` compose hooks + components; no data logic in JSX.

## Key Views (v1)

| View | Contents |
|------|----------|
| Dashboard | Stats strip (overdue / due today / total, green "all caught up" state) + monthly health-checkup banner (chips linking to due plants) + "due today / overdue / upcoming" summary, toggleable to a group-by-room view (`?group=room`) |
| Calendar | Week/month grid of upcoming care, projected client-side from each plant's `nextDueDate` + interval (`src/lib/scheduleProjection.ts`); overdue plants land on today |
| Insights | Read-only collection stats from `GET /api/insights`: totals, species diversity, most-neglected, 30-day adherence, on-time streaks, monthly watering bars |
| Plant list | Owned plants with due status, search (name/species/room), due-status filter, and sort (name / room / soonest due / recently watered) |
| Rooms | Room CRUD (`/rooms`): name, orientation, optional environment (light exposure / humidity / temperature °C). Each tile leads with a three-cell stat strip (total plants / overdue / due today, computed from the room's plants), an always-present environment chip row (light / humidity / temp, each with a "not set" fallback), and a plant list (photo avatar, name, light-match badge, relative watered line, capped at 5 with a "+N more" line) or a dashed "No plants here yet" empty block with a Browse action; actions sit in a bordered footer pinned to the bottom (`mt-auto`) so tiles stay full-height and uniform in the grid |
| Vacation | Vacation mode (`/vacation`): a switch (off by default — turning it on reveals the rest of the page), departure/return date pickers, and the server-computed pre-trip plan: which plants to water the day before leaving (or "today" when the trip already started), with a ml amount per plant from pot size × season, per-species dry-tolerance info ("endures about N days without water", marked typical when estimated), a **watering-aid picker per plant** (drip bottle / wicking rope / clay spike / capillary mat, with the method's default reach shown and an optional days-of-supply override that feeds back into the risk math), "won't last the trip" risk flags with the shortfall, a device note for device-linked plants, a season drying note, and a "Tips for a happy absence" card (placement, grouping, saucers, succulents, bathtub/wicking options, neighbour instructions). The stored window also re-plans the schedule app-wide (waterings due inside it show as due the day after the return) and pauses reminders while away; the banner states both, and after return it prompts turning the mode off |
| Devices | Device CRUD (`/devices`): name, type (Valve/Pump/Sensor), command style (Pulse/OnOff/Tasmota), optional MQTT command/state topic overrides, and a three-cell stat strip (moisture % / water level / linked plants). Gated by `ENABLE_DEVICES` — a `devicesEnabled` flag on `/api/status` hides the nav item and shows a "not enabled" notice; the plant form gains a "watering device" picker and the plant detail a "Water now" button + soil-moisture readout when a device is linked |
| Plant detail | Header with the name + due badge and the action buttons directly beneath ("Mark as watered", "Water now" when a device is linked, upload/change photo, Edit, Back to list, Delete). Below it a two-column hero: the Details card (room + light-match badge, species, acquired, last watered, pot size, soil type, propagated-from, watering interval, next due, reminders, vacation snooze, soil-wet deferral) on the left and the photo on the right, stretched to the card's full height with `object-cover` cropping (stacked above the details as a 3/4 portrait on mobile). Then (full width) toxicity badges, care tips, diagnostics checklist, "log a watering" form (note + optional amount/method), care-tasks card, health checkup card (current status + one-tap 4-status checkup + history), care journal, notes (with pinned notes surfaced right after Care tips), and the watering history with monthly bar chart |
| Profiles | Species profile management (`/profiles`): list with plant counts/toxicity badges, create/edit form incl. care tips markdown, toxicity checkboxes, the vacation dry-tolerance field (days the species endures without water; empty = estimated from the interval) and the diagnostics checklist JSON |
| Plant form | Create/edit plants; species profiles are managed via the API only (no profile form UI yet) |
| Wall mode (`/wall`) | Read-only auto-refreshing (60s) full-screen route for a home tablet — no shell/nav chrome, big cards + stats strip. Not in the nav; bookmark the URL. Calendar feed for phones: `/calendar.ics` (nginx proxies to `GET /api/calendar.ics`) |

## API Surface Used

All endpoints under `/api/*` — plants CRUD, rooms CRUD (`GET/POST/PUT/DELETE /api/rooms`), device CRUD (`GET/POST/PUT/DELETE /api/devices`), `POST /api/plants/{id}/water`, `POST /api/plants/{id}/device-water` (manual water command), `POST /api/plants/{id}/photo` (multipart upload), `GET /api/plants/{id}/watering-logs` (detail page history), `POST`/`DELETE /api/plants/{id}/soil-wet` (watering deferral), `GET`/`POST /api/plants/{id}/health-checks` (monthly checkup history + one-tap answer), `GET`/`POST`/`PUT`/`DELETE …/notes` (+ `PUT …/notes/{noteId}/pin` for pinned notes), `GET`/`PUT /api/vacation` (vacation mode settings + pre-trip plan), plant-profiles list/create/update, the dashboard summary, `/api/status` (incl. `devicesEnabled`), and reference data (`GET /api/reference-data/soil-types` for the plant-form soil picker, incl. `topUpWateringEligible`). Shapes are defined by the backend's DTOs (see `backend/docs/README.md`). Uploaded photos are static files served by nginx under `/uploads/*`, outside the API surface.

## Conventions

- Functional components only.
- Server state via hooks (TanStack Query); local UI state stays in the component.
- `useWaterPlant` is optimistic: `onMutate` patches the cached plant (list + detail) **and the dashboard buckets** (`["dashboard"]`, keeping the plant in sync across pages) with the computed "just watered" state, failures roll both caches back, and the success toast carries an **Undo** action calling `DELETE /api/plants/{id}/water`. `useBulkWater` optimistically moves the watered plants out of overdue/due today the same way. All plant mutations (`create`/`update`/`delete`, snooze, soil-wet, health checkup) also invalidate `dashboardKeys.all` — `useDashboard` exports `dashboardKeys` as the single source for that query key — so a watered plant disappears from "Due today" on the dashboard instantly, without a refetch. `useAddHealthCheck` sets the returned plant into the detail cache and re-buckets the dashboard (a sick answer can push a due-today plant to upcoming) and refreshes the care-tasks + health-check history queries. Destructive actions (delete plant) go through a shadcn `alert-dialog` confirm, never `window.confirm`.
- Cross-section reactivity comes from shared query keys, not per-page refetches: the Calendar projects over the same `["plants"]` cache (`usePlants`), so an optimistic water/bulk-water updates its due markers too. Room mutations additionally invalidate `["plants"]` and `dashboardKeys.all` (room names appear on plant cards/dashboard), and plant-profile updates invalidate `["plants"]` + `["dashboard"]` since a profile supplies the watering interval, care tips, and toxicity shown on plants. Read-only derived queries (status, insights) refetch on mount via the default `staleTime: 0`; reference data (soil types) is immutable at runtime and cached up to an hour.
- Compose shadcn primitives into app-specific components rather than editing generated files.
- Design-system enforcement runs through `npm run lint` (oxlint + `@shadcn/lint`, config in `.oxlintrc.json`): `no-restyle` (layout allowed globally; per-component contracts encode the intentional class-passing sites), `no-raw-colors`, `no-unknown-classes` (error since the Tailwind v4 upgrade; `toaster` allowed via options — it's the sonner styling hook, not a Tailwind utility) and `no-arbitrary-values` (warn). Generated files under `src/components/ui/**` are exempt from the restyle rules. Widen a contract before ever restyling against one.
- Keep design tokens/theming centralized so the template is easy to re-theme.
