# Handover

Status: 30.11.2026 – site concept built (decisions 40–61), recommendation strategies reworked and practice pairing
added (decisions 15, 15a, 15b, 62). For a new session (e.g. cloud) that continues without prior history.

## What is ProPair

Pairing matrix for T9A team tournaments (3–8 players per team). Rate the matrix, share it via link (edit/read without login), live pairing assistant with recommendations (Nash game tree), works offline (PWA). Details: [design.md](design.md), [README](../README.md).

## Working style (requested by the user)

- Talk to the user in German, short and concise, no AI fluff. Everything written in the repo (code, comments, UI texts, docs) is in English.
- Mobile first: check every UI change at 375px.
- Record decisions in the design doc (table "Decisions"), commit and push after each step (`main`, repo `modmoto/ProPair`, private).
- Strict DDD + hexagonal: logic only in domain/application, UI replaceable, UI without its own logic.
- No network or recalculation on every click: pairing is local-first (the domain runs in the browser).

## Setup

- .NET 11 SDK, MongoDB (local: `mongod --dbpath .data/mongo --fork --logpath .data/mongod.log`).
- On the user's Mac: `/usr/local/share/dotnet` must come first in the PATH (the x64 dotnet in `/usr/local/bin` has no .NET 11).
- App: `dotnet run --project src/ProPair.Adapters.Rest --launch-profile http` → http://localhost:5054
- Sync: `dotnet run --project src/ProPair.Adapters.Sync --launch-profile http` → http://localhost:5090
- Tests: `dotnet test` (228 domain + 102 application, all green). If `dotnet` picks the x64 8.0 SDK: `~/.dotnet/dotnet`.
- Sign-in: settings `Auth:*` (see README); in Development the test identity provider.
- UI checks without touching your own data: run the API with `Mongo__Database=propair_uitest`.

### New Recruit access

- Locally as user secrets (`--id propair`): `NewRecruit:Login`, `NewRecruit:Password`.
- Cloud/server: env vars `NewRecruit__Login`, `NewRecruit__Password`. **Not set in the cloud** – without them the sync process does not start (Rest + demo tournaments still run).
- Never print, log or commit credentials. List secrets only masked.
- NR logs every call: requests one after another, pauses, one Hangfire worker.

## Setup on Windows (move from the Mac)

For Claude on the Windows PC: run these steps in order, or check them. Steps the user must do themselves are marked.

1. **Tools** (PowerShell):
   ```powershell
   winget install Git.Git GitHub.cli MongoDB.Server MongoDB.DatabaseTools
   ```
   Install the .NET 11 SDK from https://dotnet.microsoft.com/download/dotnet/11.0. Check: `dotnet --list-sdks` shows 11.x.
   MongoDB then runs as a Windows service on `localhost:27017` (no `mongod --fork` as on the Mac). Check: `Get-Service MongoDB`.
2. **Repo** (private, the user signs in):
   ```powershell
   gh auth login
   gh repo clone modmoto/ProPair
   ```
3. **`.claude/launch.json`**: `runtimeExecutable` is the Mac path `/usr/local/share/dotnet/dotnet`. On Windows change it locally to `dotnet`, **do not commit** (the Mac needs the path).
4. **New Recruit access – the user does this themselves** (Claude does not ask for the values):
   ```powershell
   dotnet user-secrets set "NewRecruit:Login" "<login>" --id propair
   dotnet user-secrets set "NewRecruit:Password" "<password>" --id propair
   ```
   Stored in `%APPDATA%\Microsoft\UserSecrets\propair\secrets.json`.
5. **Database**, one of two variants:
   - With all ratings, marks and pairing states: the user copies the folder `.data/propair-dump` from the Mac (not in Git) to the PC, e.g. via USB stick or cloud drive, into the repo at `.data\propair-dump`. Then:
     ```powershell
     mongorestore --drop .data\propair-dump
     ```
   - Only tournaments, freshly from New Recruit: start the sync (step 6), then
     ```powershell
     Invoke-RestMethod -Method Post "http://localhost:5090/sync/backfill?from=2025-11-27&to=2026-11-27"
     Invoke-RestMethod -Method Post "http://localhost:5090/sync/upcoming"
     ```
6. **Start and check**:
   ```powershell
   dotnet test
   dotnet run --project src/ProPair.Adapters.Rest --launch-profile http
   dotnet run --project src/ProPair.Adapters.Sync --launch-profile http
   ```
   App http://localhost:5054 shows the tournament list, sync http://localhost:5090 the overview. With the dump: `curl http://localhost:5054/api/tournaments` returns about 56 tournaments.
7. **Remember preferences**: Create the points under "Working style" as memory (they were only local on the Mac).

## Architecture

```
src/
  ProPair.Domain              Aggregates (Team, Tournament, Preparation, Matrix, PairingSession, User), pairing rules,
                              solver/advisor, ArmyDetector. Also runs in the browser.
  ProPair.Application         Use cases + ports (repositories, ITournamentSource, ISyncQueue, IClock).
  ProPair.Contracts           DTOs.
  ProPair.Adapters.Mongo      Repos (optimistic versioning) + Hangfire job storage (prefix "hangfire").
  ProPair.Adapters.NewRecruit Api/NewRecruitClient (real) + Fake/ (demo tournaments).
  ProPair.Adapters.Rest       Web API, hosts Blazor WASM. Only uses the demo source, enqueues syncs.
  ProPair.Adapters.Sync       Separate process: Hangfire server, daily sync, /sync/* URLs, dashboard /hangfire.
  ProPair.Web                 Blazor WASM (Pages/, Services/LocalPairing.cs = local-first pairing).
```

## New Recruit API (verified)

- `POST https://www.newrecruit.eu/api/<endpoint>`, headers `NR-Login` / `NR-Password`, JSON body.
- `tournaments` `{start, end, id_game_system, page}` → `{tournaments:[{_id,name,start,end,status}], total}`, 50 per page. Status 0 pending, 1 open, 2 ongoing, 3 closed. Returns overlapping events (leagues).
- `tournament` `{id}` → `{_id, name, showlists, type (1 = team), teams:[{name, players:[{name, lists:[text]}]}]}`. No ids for players/teams, no data. `showlists=false` → teams without players.
- `reports` `{id_tournament}` → structured lists (`id_book`, `report_list`), only after games have been played.
- System: only "The 9th Age 3rd Edition" = 736602462.
- Lists are text: header "Army", "Name - Army" or similar, partly French, point total, footer "Created with newrecruit.eu". Rarely other export formats.

## Sync rules (implemented)

- Daily 04:00 UTC and at process start outside Development; today to +12 months. Skips single tournaments, 2-player teams, closed/past, leagues (> 4 days).
- A player is whoever has a list; coaches, judges, NPCs are not imported (domain: `Lineups`).
- Team size = most common player count (3–8). Missing → "Dummy", surplus left out; UI shows "Incomplete roster".
- List hidden → last state stays, badge "No lists visible".
- List changed → new player id. Opponents: ratings/notes gone, `ListChangedAt` → info icon in the matrix. Own team:
  keeps everything, no message (`FormerIds`).
- Lists arrive cleaned (ACL `Adapters.NewRecruit/Acl/ArmyListTranslator`): units only, placeholder = no list.
- Army from the raw text: names + translations, otherwise typical units; empty → "unknown" ("?").
- Force update in the tournament (public, admin UI later). Backfill `POST /sync/backfill?from&to` for testing only.
- Army rules (design #72): `RulesSyncJob` in the same sync process, source github.com/vflam/t9a, matching in
  `ProPair.Domain/Rules/ListRules`. Locally the rules are only there after `POST /sync/rules`.

## Recommendations and practice (state 30.11.2026)

Why it changed: the user found the old recommendations "wrong" – Nash on the sum of ratings (a "+" makes up for a "-"),
assuming the opponent sees our matrix negated, and equal options shown as "★ 100 %".

- **Three strategies** in the pairing (switch above the picks, device remembers): *Play safe* (lexicographic maximin:
  fewest bad games the opponent can force), *Best average* (Nash on the sum), *Avoid minus* (Nash, "-" 1.5×, "0/-"
  1.25×, **default**). Code: `AdviceModes`, `GameTreeAdvisor`, README "Pairing recommendations".
- **Equal options** (< 0.1 apart) all get ★ and rank 1; tie-break after safety: the option that leaves fewer minus
  matchups (captain's rule "get rid of the '-', not the '0/-'"; real example Julian/Giulio is a test). Own players show
  percentages only where the equilibrium mixes; a lone 100 % is just ★.
- **Simulation** `tools/ProPair.Simulation` (console, not in the app): strategies against opponents who misjudge middle
  ratings. Result (2000 matrices): Best average most points, Avoid minus almost the same with ~30 % fewer "-" games,
  Play safe ~1 point less. Full tables in the tool's README. Caveat: scored as plain rating sum.
- **Practice pairing** (decision 62): profile → random matrix or a fully rated matrix of one's teams. Computer opponent
  misjudges middle ratings (30 %) and plays Best average. At the end: you vs perfect play (knowing him), loss per
  decision, their matrix, new game, replay with hints, stepping through every decision incl. the automatic last games.
  Server-side, stateless (seed + all picks), small game cache.

## Captain quiz (design #70, state 30.11.2026)

Option B below is built: the admin (Admin page → "Captain quiz") creates one link per person (`/quiz/{token}`), the person
answers 20 frozen situations without signing in, the admin sees progress (one stacked bar + "x / 20" per link) and exports
all answers as JSON (`GET /api/admin/quiz/export`, button "Export answers (JSON)"). Hand that file to Claude for the
analysis below (agreement rate per strategy is already in the file: `agreesPlaySafe` / `agreesBestAverage` / `agreesAvoidMinus`).
Situations: `src/ProPair.Domain/Pairing/Quiz/QuizSituations.cs` (generated once, frozen; generator:
`dotnet run -c Release --project tools/ProPair.Simulation -- quiz [seeds] [file]` – do not regenerate, existing answers would
no longer match). Composition: 8 defender / 8 attacker / 4 choice; rounds 6 / 10 / 4; 3 ties, 3 controls (all strategies
agree), 14 disagreements. Not checked locally: the admin page with a real admin sign-in (the identity provider blocks localhost;
checked with the admin check lifted temporarily) and the JSON download in a browser's save dialog (the endpoint was checked with curl).

## Next: how would experienced captains decide?

The user wants to show the app to friends who are strong at pairing and learn their "brain algorithm". What we know from
the user so far (hypotheses, not verified):

- They play safe only sometimes, mostly in rounds 1–2, then look at other things – not one linear rule.
- The penultimate round (6 left) is often called the most important: it decides which 4 v 4 remain and so the last games.
- Matrices of two teams mostly agree on clear games (+ / -) and differ in the middle (0/-, 0, 0/+).
- Of equal options, get rid of the worse minus (built in as tie-break).

**Options to collect their decisions** (not decided yet – ask the user):

| | What | Effort | Data |
|---|---|---|---|
| A | **Practice games of the pros**: they play the trainer (or real pairings); finished pairings are **already saved** (decision 64, `pairingRecords`: matrix snapshot, both sides' steps, user, hints shown). Missing: an analysis view/export, optionally a one-line "why" per decision, and telling them it is recorded | small – storage exists | many decisions, real opponent noise; reasons only if they write them |
| B | **Quiz mode**: fixed situations (matrix + state), "what would you pick and why?", answers stored, comparison view | medium – new page, scenario set, answer store | targeted (ties, penultimate round), with reasons; fewer decisions |
| C | **Offline**: 10–15 situations as screenshots/PDF, answers by chat or form, analysed by hand | none | slow, error-prone, few data |

Recommendation: start with **A** (storage exists, only analysis is missing), add **B** for situations A does not cover (e.g. the
Julian/Giulio tie, penultimate round). Privacy: records hold the user – tell the pros, and keep any export anonymous.

**What to do with the data:**
1. Agreement rate: how often each strategy's first option equals the pro's pick, per round and step type.
2. Fit a small, explainable model on option features (minus games left, worst case, Best average value, Avoid minus
   value, round, step) – a few weights instead of a neural net (too few examples for one). Becomes a fourth strategy
   ("Captain"), plugged in via `IPairingAdvisor` / `AdviceModes`.
3. Check it in `tools/ProPair.Simulation` against the other strategies (points and "-" games) and against perfect play
   in the trainer.

## Open points

- Reserve players: choose yourself who plays (currently the first lists count).
- The client `pro-pair` must be registered at the production identity provider (the test one has it).
- Refresh tokens (design #68) need the identity provider with `offline_access` for `pro-pair` and its grant store in Mongo: deploy it before this app.
- Practice matrices, later: check with real matrices whether teams rate their own side positive in sum, and how both
  teams' views of the same games differ; then calibrate the random matrices (decision 62) and the computer opponent
  (today he sees the negation with noise, so he rates himself as much worse as we rate ourselves better).
- Rules in the lists, later: bonuses of items used once or activated that the army books do not mark (design #75 leaves them out); clarify the licence of the rules texts (the repository has no licence file); ask the repository owner (`vflam`) to
  publish the French translation there instead of reading it from the website (design #73).
- Later, not urgent: tournament day with New Recruit round pairings (#34).
- Future: game systems (#36).
- Pro captains' decisions: option B (quiz) is built, send the links and analyse the export (see "Captain quiz"); option A (analysis of saved practice pairings) is still open.
- Practice: re-run the simulation with the tie-break; maybe the trainer's opponent strategy and noise as settings.
- Further open questions: design doc, section "Open questions".

## Pitfalls

- `wwwroot/index.html` loads `_framework/blazor.webassembly.js` without a fingerprint placeholder – otherwise the published PWA hangs on "Loading".
- Service worker only in the publish build.
- Hangfire.Mongo: `CheckQueuedJobsStrategy.TailNotificationsCollection` (standalone mongod without replica set). Newtonsoft.Json pinned to 13.0.4 (CVE).
- The Blazor component is called `NewRecruitStatus`, because `SyncStatus` enum already exists in Pairing.
- No users yet: the database (local and deployed) may be wiped at any time (decision 56).
- No test login locally: the test identity provider blocks localhost (CORS). To look at sign-in-only pages (profile,
  practice) the sign-in check was lifted locally for the check and put back before committing – never commit that.
- `tools/ProPair.Simulation` takes ~15 min for 2000 matrices × 3 noise levels; run it in the background.
