# ProPair

Pairing matrix for tabletop team tournaments (The 9th Age, Warhammer 40,000). Design: [docs/design.md](docs/design.md). User guide: [docs/user-guide.md](docs/user-guide.md).

## Key features

- **Pairing matrix** for 3v3 to 8v8, with the T9A armies or 40k factions
- **Rating in one tap:** tap a cell, pick a value, the team rates together through a link
- **Single matrix** for single tournaments
- **New Recruit import:** tournaments, teams and lists, synced daily
- **Lists and army rules:** tap units and special rules
- **Team collaboration:** invite link, guests can rate without a login
- **PDF export** of the matrix, lists and comparisons ([example](docs/examples/example-team.pdf))
- **Pairing recommendations** in three modes, with the most likely path
- **Compare matchups** and save the results at the opponent's unit
- **Online pairing** over a link
- **Practice pairing** against the computer
- **Mobile first and offline first:** works on a phone, pairs without network, installable as an app

<p align="center">
  <img src="docs/images/matrix.png" alt="Matrix on a phone" width="200">
  <img src="docs/images/pairing.png" alt="Pairing with recommendations" width="200">
  <img src="docs/images/compare.png" alt="Opponent list in compare mode" width="200">
</p>

## Run locally

Requirements: .NET 11 SDK, MongoDB.

```bash
mongod --dbpath .data/mongo --fork --logpath .data/mongod.log
```

```bash
dotnet run --project src/ProPair.Adapters.Rest --launch-profile http
```

App: http://localhost:5054

In Rider: use the shared run configs from `.run/`. They need Chrome, because Rider rejects the system default browser for Blazor.

Sync process (New Recruit → Mongo, Hangfire):

```bash
dotnet user-secrets set "NewRecruit:Login" "<login>" --id propair
```

```bash
dotnet user-secrets set "NewRecruit:Password" "<password>" --id propair
```

```bash
dotnet run --project src/ProPair.Adapters.Sync --launch-profile http
```

Sync: http://localhost:5090 (dashboard `/hangfire`, local only). On servers: env vars `NewRecruit__Login` / `NewRecruit__Password`.

```bash
dotnet test
```

## Release (Azure DevOps)

One Docker image (`Dockerfile`) for the app (port 80) and the sync process. The sync only listens inside the container (`SYNC_URLS`, default `http://127.0.0.1:5090`).

Build locally:

```bash
docker build -t propair .
```

Set up in Azure DevOps (New pipeline → GitHub → ProPair → "Existing Azure Pipelines YAML file"):

`/azure-pipelines.yml` builds and tests (`build/build-stage.yml`), pushes `modmoto/pro-pair` to Docker Hub and deploys every `main` build via SSH (`deploy/deploy-stage.yml`, `docker-compose.yml`, network `caddy`): first to Test, then to Prod after the approval on the environment `pro-pair-prod`.

Non-secret settings per stage are in `deploy/test.env` and `deploy/prod.env`. Secret variables come from the variable groups `pro-pair-test` and `pro-pair-prod`: `DB_SECRET`, `NEW_RECRUIT_PASSWORD`.
Service connections: `official-docker-modmoto`, `HetziPrivate`.

MongoDB runs as part of the compose file (`mongo-db-pro-pair-prod`, no open port). `DB_SECRET` (letters and digits only) becomes the password of `admin` on the first deployment; changing it later only works in the database itself.

Domain and backup live in the repo `modmoto/host-bootstrap` (`caddy/Caddyfile`, `db-backups/README.md`).

Every start of the container syncs the upcoming tournaments once, then daily at 04:00 UTC – a new or wiped database fills itself.

Sync immediately (on the server):

```bash
docker exec pro-pair-prod bash -c 'exec 3<>/dev/tcp/127.0.0.1/5090; printf "POST /sync/upcoming HTTP/1.1\r\nHost: localhost\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" >&3; head -1 <&3'
```

Reset to a clean state (e.g. after the stored format changed): `/admin` → **Reset database** (the only way: the job dashboard cannot start or requeue it). It deletes everything stored (all users' data, also saved pairings and quiz answers) except the job storage, then syncs again. Cannot be undone.

## PDF export

`GET /api/preparations/{tournament}/{team}/export.pdf?k={token}` (optional `&opponent={id}`, repeatable, and `&summary=true` without the list pages) – in the app: overview page → PDF export icon. Rendered by `ProPair.Adapters.Pdf` with [QuestPDF](https://www.questpdf.com/license) (Community licence).

## New Recruit sync

- Separate process `ProPair.Adapters.Sync` with Hangfire (jobs in Mongo, prefix `hangfire`). The API only enqueues.
- Daily at 04:00 UTC: team and single tournaments "The 9th Age 3rd Edition" (system 736602462) and "Warhammer 40,000 11th Edition" (827374861) from today to +12 months.
- Skipped: 2-player teams, closed/past tournaments, leagues (> 4 days).
- Only players with a list are imported: coaches, judges and NPCs are not imported.
- Team size 3–8 (most common player count). Missing players/lists → "Dummy"; surplus lists stay out; the UI shows "Incomplete roster".
- Lists hidden: badge "No lists visible", the last known state stays.
- List changed: the player gets a new id. Opposing teams: ratings/notes against them start over, info icon in the matrix and a to-do. The player's own team keeps everything, without a message.
- Lists are cleaned during sync (anti-corruption layer in the New Recruit adapter): header lines, point totals, footers and duplicate lists are dropped; placeholders without units do not count as a list.
- Army: detected from the list text (names + translations FR/DE/ES/IT/PL, otherwise typical units). Not recognised → "?".
- Runs at 04:00 UTC and once when the process starts outside Development (a deployment).
- "Update from New Recruit" in a tournament and `/admin` (admins only).
- MMR (design #121): the tournament ranking comes from the New Recruit website without login, daily 04:00 UTC (job `sync-mmr`, collection `playerMmr`), matched by player name. Local or manual: `POST http://localhost:5090/sync/mmr`.
- The same process runs the weekly reset of the demo tournament (`reset-demo`, design #84).
- Manual: `POST /sync/upcoming`, `POST /sync/tournaments/{nrId}`, `POST /sync/backfill?from=…&to=…` (also past tournaments, for testing only).
- NR logs every call: requests one after another, 400 ms pause, one worker.

### New Recruit API (verified)

- `POST https://www.newrecruit.eu/api/<endpoint>`, headers `NR-Login` / `NR-Password`, JSON body.
- `tournaments` `{start, end, id_game_system, page}` → `{tournaments:[{_id,name,start,end,status}], total}`, 50 per
  page. Status 0 pending, 1 open, 2 ongoing, 3 closed. Returns overlapping events (leagues).
- `tournament` `{id}` → `{_id, name, showlists, type (1 = team, 0 = single), teams:[{name, players:[{name, lists:[text]}]}]}`. No ids
  for players or teams, no structured list data. Single: one entry per player, named like the player. `showlists=false` → teams without players.
- `reports` `{id_tournament}` → structured lists (`id_book`, `report_list`), only after games have been played (not
  used by the app).
- Game systems: "The 9th Age 3rd Edition" = 736602462, "Warhammer 40,000 11th Edition" = 827374861 (`NewRecruitSystems`).
- Lists are text: a header "Army", "Name - Army" or similar, partly French, a point total, the footer "Created with
  newrecruit.eu". Rarely other export formats.

## Army rules

- Units, upgrades and special rules in a list can be tapped (design #72).
- Source: the public repository [vflam/t9a](https://github.com/vflam/t9a) New Recruit builds its lists from (no login; settings `Rules:Repository`, `Rules:Branch`).
- The sync process copies them into Mongo (collection `rules`): daily 04:00 UTC and once when it starts outside Development, downloaded only when the repository changed. Local or manual: `POST http://localhost:5090/sync/rules`.
- After changing the translation (`RulesTranslator`) raise its `Version`, otherwise the stored rules stay. After changing the shape of `ArmyRules` also raise `ArmyRules.CurrentFormat`, and `ListRulesStore.Shape` when the answer to the app changes.
- French lists (design #73): French names come from the New Recruit website without login (`Rules:FrenchBookId`, collection `foreignNames`), same job times. An internal interface: if it breaks, the last copy stays and English lists are not affected.

## Sign-in (optional)

OpenID Connect with an existing identity provider; the app is a public client (`pro-pair`, code flow with PKCE), no secret anywhere.

| Setting (env: `Auth__…`) | Default |
|---|---|
| `Auth:Authority` | `https://identity.modmoto.dev`; in Development `https://test.identity.modmoto.dev` |
| `Auth:ClientId` | `pro-pair` |
| `Auth:Audience` | `pro-pair-api` |

On a server the release sets `IDENTITY_BASE_URI` for `docker-compose.yml`, a host without `https://`: test uses `test.identity.modmoto.dev`, without it the production provider applies.

A device stays signed in with a refresh token (`offline_access`), kept in the browser until sign out.

The provider needs the client with the scopes `openid profile email roles pro-pair-api offline_access` (refresh tokens allowed and stored in its database; deploy it before the app, otherwise sign-in fails) and the redirect URIs `{app}/authentication/login-callback` and `{app}/authentication/logout-callback` (local: `http://localhost:5054`). Admins carry the role `admin` and get `/admin` (sync, job dashboard). Starting a team, managing it and every kind of pairing need a sign-in; rating, notes and the PDF work for guests with the team's invite link.

## Status (POC)

- Tournaments from New Recruit (sync) plus 4 demo tournaments (`FakeTournamentSource`). Demo tournaments are not offered in the UI; import one with `POST /api/tournaments/import` `{"externalId": "demo-etc-2026"}`.
- `/demo-single`: the same for singles with the ESC 2026 (real lists and New Recruit names), one shared preparation per player.
- `/demo`: the tournament ETC 2026 (real teams and lists, players by nickname, invented ratings) with one shared preparation per team; everybody is admin there, no account needed (design #84, not linked anywhere). It is reset every week (night to Monday, 04:00 German time, job `reset-demo`) or with **Reset demo** in a demo preparation.
- Flow: choose tournament → "That's us" on the own team → opponent → rate the matrix. Matrix and pairing switch the opponent in the header.
- One team per tournament and account: the tournament then opens it directly. The **Change team** icon on the overview page gets out again.
- Start page: tournament search; signed in the next tournament with progress and the to-dos over all teams, otherwise the preparations visited as a guest.
- URLs: `/tournaments/{tournament}/{team}/{opponent}[/pairing[/lists]]`; members open them as they are, guests with `?k={token}`.
- Access (design #77): whoever starts a team is its admin; admins manage people and the one invite link `/invite/{token}` (generate, reset, optional end). The link page offers "Accept invite" (sign in, become a member) or "Continue as guest".
- Guests: rating, notes, list marks, PDF. Pairing and managing are refused by the server (a guest may still read a pairing: the invited side of an online pairing shows its board).
- A database from before design #77 has to be wiped (members and links are stored differently).

## Pairing recommendations: the algorithm

![Pairing algorithm](docs/pairing-algorithm.svg)

**What it does:** For the current pairing step it calculates which choice gains us the most if the opponent plays just as well. Assumption: the opponent rates every game exactly the opposite of our matrix (+2 for us = −2 for them). Unrated cells count as 0.

**How:**
1. **Game tree:** All lines to the end (defender → attackers → choice → next round). At the end of every branch the final score is known: the sum of the matrix values.
2. **Every hidden step is a small game:** rows = our options, columns = the opponent's options, cell = value of everything that follows (recursively). Sizes: defenders 8×8, attacker pairs up to 21×21, choice 2×2.
3. **Solution per step: Nash equilibrium** (mixed strategies, via simplex). Both sides choose in secret, so neither can react to the other. The equilibrium is the mix where no one improves by deviating. Result: a fair expected value and a probability for each option.
4. **Memoisation:** States at the start of a round are cached by the remaining players (bitmasks). 8v8 with 3 predicted paths: about 0.7 s.
5. **Ranking of the options:** options less than 0.1 apart count as **equally good** (all get the ★ and rank 1). Among them: the safer one first (worst case), then (*Play safe* only) the better *Best average* value, then the one that **leaves us fewer minus matchups** – the captain's rule "defend with the player who has the '-' rather than the one with the '0/-'" (remaining own × opponent players, one "-" weighs more than any number of "0/-"; where it is open who leaves, the average), then probability. Our own players show no percentages: an equilibrium often picks one of several equal options with "100 %", which looked like a clear winner.
6. **Most likely path:** From an option on, it follows the most likely moves of both sides step by step until the end. Result: dashed cells in the matrix plus a timeline.

**Example (picture on the right):** If Ben defends, we are at least 0 safe. If Anna defends, +2 is possible, but also −2. The best mix is 80 % Ben, 20 % Anna, fair expected +0.4. A purely pessimistic approach (the opponent sees our move) would only reach 0.

**Replaceable:**
- `IPairingAdvisor`: the whole algorithm. The app only knows this interface, per mode via `IPairingAdvisorProvider`.
- `GameTreeAdvisor(IMatrixGameSolver)`: the game tree. The solver decides how a single step is solved:
  - `EquilibriumSolver`: Nash, the default.
  - `PessimisticSolver`: maximin, the opponent sees our move (safe lower bound). Used by *Play safe*.
- Registered in `ProPair.Application/DependencyInjection.cs`.

**Modes** (switchable in the recommendation panel, remembered per device):

| Mode | What counts | Technical |
|------|-------------|-----------|
| Play safe | as few bad games as the opponent can force; no plus makes up for a minus | maximin (`PessimisticSolver`) with lexicographic weights (`AdviceModes.Lexicographic`), ties by the best-average value |
| Best average | highest fair expected value, plus and minus weighted equally | Nash, linear scoring |
| Avoid minus (default) | avoiding bad matchups comes before winning good ones | Nash, "-" counts 1.5×, "0/-" 1.25× (`AdviceModes.MinusFactor`) |

**Play safe** thinks like an experienced captain: "what is the worst the opponent can force on us?" A defender with a single minus is safe, because we refuse that attacker; one with two minuses is not. Every step is solved as if the opponent answers our move (guaranteed, no guessing), and results are compared lexicographically: fewer "-" first, then fewer "0/-", then points. The weights make that exact: each minus level weighs more than all milder results of a whole pairing (8v8, default scale: "0/-" = −17, "-" = −153). Equally safe options are ordered by their *Best average* value (`GameTreeAdvisor(…, tieBreak)`, less than 0.1 apart counts as equal), shown as Ø, then by what they leave us (see ranking). The panel shows "At least x" and the minus games still to come in the worst case, no percentages.

*Avoid minus* is graded and deliberately moderate: every minus point adds a 0.25 surcharge. A "-" (−2) then costs as much as "+" and "0/+" together bring, a half minus gets half the surcharge. The weighting only feeds into the decision (`GameTreeAdvisor(solver, weight)`). Everything shown (total score, matchups, final scores, probabilities) is real points.

**Values per recommendation:** large the **total score** (most likely value + how likely exactly this value is), small **this round** (the same for the current round). Calculated exactly: from the option on, both sides follow their strategies (mixed, each option with its probability). All paths are walked through and the probabilities per result are summed, without simulation.

**In the UI:** The eye icon switches recommendations on; by default they are off. Calculation only happens while they are on. The likely path appears in the matrix as a corner at the top right of the cell: black = next round, black/light grey split = the one after, light grey = third. The "Round 1/2/3" labels in the timeline carry the same corner.

## Practice pairing

Profile → "Practice pairing": a random 8v8 matrix or any fully rated matrix of your teams. You pair against a computer
opponent (`PracticeGame`, domain) who rates the matrix a little differently (`PracticeMatrix.AsSeenByOpponent`: middle
levels misjudged by one with 30 %) and plays *Best average* on his view. At the end: your result vs **perfect play** – the
best result possible against exactly this opponent, found by searching all our moves while his answers follow his
strategy (memoised; about 1 s for 8v8) – and the loss of every decision. Afterwards every decision can be stepped through, next to what the app's three
strategies recommend there (they only know our matrix, perfect play knows the opponent's), and the same pairing can be
replayed with those hints. The server plays it: the client sends the seed
and all picks so far (`POST /api/me/practice/random`, `POST /api/preparations/{tour}/{team}/matrices/{opp}/practice`).

## Captain quiz

To learn how strong captains pair: Admin page → "Captain quiz" makes one link per person (`/quiz/{token}`, no sign-in). The
person answers 18 frozen situations (`QuizSituations`: 8v8 dummy matrices, earlier moves visible; round 1, 2 and 3, in each
3 × own defender and 3 × own attackers) on the practice board – no hints, no feedback – and can continue later from the same link. The admin sees the
progress per link and exports all answers as JSON (`GET /api/admin/quiz/export`), which includes what the three strategies
would pick in each situation. Links and answers live in the collection `quizInvites`; the quiz is not part of the normal workflow.

## Online pairing

Two teams pair over the network, each side picks for itself. The view "Online" of a matchup (next to Matrix and
Pairing, `…/{opponent}/online`) gives the link `/online/{code}` for the other team. They claim it with "Join as …";
from then on it only works on that browser or account, and the inviting team sees who claimed it. Pick, then
"Confirm"; a step is revealed once both have confirmed. With its own matrix at hand (team link or login on the device) a team gets the usual
board with lists and recommendations, otherwise only both teams' players and their lists, and the offer to sign in. The
rules live in the aggregate `OnlinePairing`; the app polls every 1.5 s, so it needs the network.

- Inviting team: `POST|GET /api/preparations/{tour}/{team}/matrices/{opp}/online`, `…/online/lock|reset-seat`.
- Invited team: `GET /api/online/{code}`, `POST …/join`, `GET …/state` and `POST …/lock` with the header `X-Seat`.

## Saved pairings

Every finished pairing is kept in the collection `pairingRecords` (`PairingRecord`): the steps of both teams, their
matrices at that time and whether recommendations were shown. `IsPractice` tells practice from real pairings:

```js
db.pairingRecords.find({ IsPractice: false })
```

Admin page → "Export practice pairings (JSON)" (`GET /api/admin/practice/export`) gives all finished practice pairings
without any names: both views of the matrix, every decision with what the computer picked and what the three strategies
would have picked, and whether hints were shown. Captains are only numbered.

## Offline: local-first pairing

Internet connections at tournaments are often gone. Pairing must therefore never depend on the network:

- **Logic only in the domain:** Pairing rules (`PairingState`) and the recommendation algorithm (`IPairingAdvisor`) exist once in the domain project. Server and browser load the same assembly; the UI only calls them.
- **Clicks are local:** Every step is executed immediately on the device with the domain rules (`LocalPairing`). No click waits for the network.
- **Saving in the background:** The moves sit in a queue in the browser (localStorage, `PairingOutbox`) and are sent as a complete list to `PUT …/pairing/moves` as soon as the network is back (retry every 10 s, given up when the server refuses access). The server replays them with the domain rules. Only one save of a matchup is ever under way.
- **Whoever saves first wins:** Every stored pairing has a revision, which grows with each change of its moves (a finished online pairing taking over counts too). A save says which revision it builds on (`basedOn`); a save built on an older one changes nothing and is answered with `409` and the stored pairing (`PairingSession.TryReplaceMoves`). The app then says that the pairing was changed meanwhile, shows from which step the two differ and asks: **Take new state** (unsaved steps are dropped) or **Overwrite with mine** (sent again on top of the state shown; if it changed again, it asks again). Nothing is overwritten without that choice, and pairing clicks stay local. The page does not reload now and then: another device's change shows up with the next save. The same holds for steps entered offline and for unsaved steps found when the page is opened again (the outbox keeps its revision).
- **No false alarms:** A device's own saves build on each other. A save whose answer got lost is sent again as it was before anything newer; a list the server holds already counts as saved.
- **Everything pre-calculated:** When opening, the round values of every mode are loaded. Recommendations are remembered per mode and state; after the shown mode, the device calculates the others in the background. Switching modes and undo are therefore instant.
- **Recommendations offline:** The expensive part (value of every round start, at 8v8 at most 5,685 numbers) is calculated once in the backend when opening (`GET …/pairing/values?mode=`) and cached in the browser. Afterwards the device only recalculates the current step, without network.
- **Opened without network:** The last saved state from the device is used.
- Status shown below the title: "Saved" / "Not saved yet – sent as soon as the network is back" / "Offline" / "The pairing was changed meanwhile".

- **PWA:** A service worker caches the app files (only in the published build; in development mode it deliberately caches nothing). After the first visit the app also starts without network, including reloads, and loads the last saved pairing state from the device. It can be installed on the phone via "Add to Home Screen" like an app.
- **Updates:** The app looks for a new version on every opening, when it comes back to the foreground and every 5 minutes (`wwwroot/js/update.js`). A new version that is ready before the first tap is activated right away (one reload). Later a banner "A new version is available" appears; the user reloads there, otherwise the next page change inside the app does it, after running saves are done (not between the pairing board and its lists, nor during a sign-in). A forced reload (Ctrl+Shift+R) also activates a waiting version. Offline the current version keeps running.

Test offline:

```bash
dotnet publish src/ProPair.Adapters.Rest -c Release -o /tmp/propair
```

```bash
dotnet /tmp/propair/ProPair.Adapters.Rest.dll --contentRoot /tmp/propair --urls http://localhost:5080
```

Open the page once, stop the server, reload.
