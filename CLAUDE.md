# ProPair

Pairing matrix and live pairing assistant for T9A team tournaments. Design, decisions and open points:
[docs/design.md](docs/design.md). Running, release, sync and APIs: [README.md](README.md).

## Working style (requested by the user)

- Talk to the user in German, short and concise, no AI fluff. Everything written in the repo (routes, code, comments,
  UI texts, docs, domain terms) is in English.
- Mobile first: check every UI change at 375px.
- Record decisions in the design doc (table "Decisions"), open work in its section "Open points".
- Commit and push after each step (`main`, repo `modmoto/ProPair`, private).
- Strict DDD + hexagonal: logic only in domain/application, UI replaceable, UI without its own logic.
- No network or recalculation on every click: pairing is local-first (the domain runs in the browser).

## Credentials

- New Recruit access (`NewRecruit:Login`, `NewRecruit:Password`): locally user secrets (`--id propair`), on servers and
  in the cloud env vars `NewRecruit__Login` / `NewRecruit__Password`. The user sets them; do not ask for the values.
- Never print, log or commit credentials. List secrets only masked.
- Without them the sync process does not start; the app and the demo tournaments still run. Not set in the cloud.

## Local setup

- Commands: see the README. Windows runs MongoDB as a service on `localhost:27017` (no `mongod --fork`).
- Mac: `/usr/local/share/dotnet` must come first in the PATH (the x64 dotnet in `/usr/local/bin` has no .NET 11;
  otherwise `~/.dotnet/dotnet`). `.claude/launch.json` starts `dotnet` from the PATH.
- UI checks without touching the user's data: run the API with `Mongo__Database=propair_uitest`.

## Pitfalls

- `wwwroot/index.html` loads `_framework/blazor.webassembly.js` without a fingerprint placeholder – otherwise the
  published PWA hangs on "Loading".
- The service worker only works in the publish build.
- Hangfire.Mongo needs `CheckQueuedJobsStrategy.TailNotificationsCollection` (standalone mongod without a replica set).
  Newtonsoft.Json is pinned to 13.0.4 (CVE).
- The Blazor component is called `NewRecruitStatus` because an enum `SyncStatus` already exists (local pairing).
- No users yet: the database (local and deployed) may be wiped at any time (design decision 56).
- No test login locally: the test identity provider blocks localhost (CORS). To look at sign-in-only pages (profile,
  practice) the sign-in check was lifted locally for the check and put back before committing – never commit that.
- `tools/ProPair.Simulation` takes about 15 minutes for 2000 matrices × 3 noise levels; run it in the background.
