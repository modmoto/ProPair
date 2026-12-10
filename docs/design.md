# ProPair – Design

Pairing tool for tabletop team tournaments. Start: The 9th Age (T9A).

## Goal

- Maintain the pairing matrix: own players (rows) vs. opposing players/armies (columns).
- The team enters assessments together – via link, without login.
- During the live pairing: open the matrix, enter moves, get the best path suggested.

## Scope

**MVP**
- Import a tournament from New Recruit (teams, players, lists).
- Team format 3v3 to 8v8 (also 4v4, 6v6, 7v7). 2v2 is not supported.
- 16 T9A armies to choose from (per player / opponent).
- Matrix with a dropdown per cell, colour-coded.
- Share via link.
- PDF export for offline use.

**Later**
- Live sync for viewers (SignalR).
- Further game systems.

## UI principles

- **Mobile first.** The base CSS is the phone (≥ 360px), larger screens via `min-width` media queries.
- The 8×8 matrix fits a 360px phone without scrolling and the cells grow until it fills the width; own players as the fixed first column, opponents as the fixed header row, the army chip above the name.
- Touch targets ≥ 44px, inputs ≥ 16px (no iOS zoom), native dropdowns.
- No hover-only features: list via tap on the player, note and history via tap on the cell.
- **One** subtle motion everywhere (220 ms, fade in with a 4 px offset, fade out the reverse): matrix build-up, flip, every pairing step, new matchups, sheets. `prefers-reduced-motion` turns it off.

## Rating scale

Default: 5 levels. Each team has a default scale (levels, labels, colours, score). When a tournament preparation is created, the scale is copied and fixed for that tournament.

| Value | Colour | Score |
|-------|--------|-------|
| +     | green       | +2 |
| 0/+   | light green | +1 |
| 0     | yellow      | 0 |
| 0/-   | orange      | −1 |
| -     | red         | −2 |

Optionally extendable, e.g. `++` (dark green).

## T9A armies

Beast Herds, Daemon Legions, Dread Elves, Dwarven Holds, Empire of Sonnstahl, Highborn Elves, Infernal Dwarves, Kingdom of Equitaine, Ogre Khans, Orcs and Goblins, Saurian Ancients, Sylvan Elves, Undying Dynasties, Vampire Covenant, Vermin Swarm, Warriors of the Dark Gods.

Modelled as master data per game system, not hard-coded.

## Pairing flow (standard, ETC/WTC style)

One round:
1. Both teams secretly place a **defender**. Reveal.
2. Both teams secretly place **2 attackers** against the opposing defender. Reveal.
3. Each defender chooses one of the 2 attackers. → 2 games fixed.
4. The declined attacker goes back into the pool.

End (depending on the remaining players per team):
- **4 left:** defender + 2 attackers. The declined attackers play each other, the last two as well.
- **3 left:** defender + 2 attackers. The declined attackers play each other.

This gives:
- 8v8: round (8→6), round (6→4), final with 4 → 2+2+4 games.
- 7v7: round (7→5), round (5→3), final with 3 → 2+2+3 games.
- 6v6: round (6→4), final with 4 → 2+4 games.
- 5v5: round (5→3), final with 3 → 2+3 games.
- 4v4: final with 4 → 4 games.
- 3v3: final with 3 → 3 games.

Model the flow as a rule object (replaceable per tournament/system). Table and scenario choice happen on site, not in the app.

## Pairing assistant

Operation – everything happens in the matrix, no buttons per step (thumb-friendly on mobile):
1. **Defender:** tap our player on the left, then theirs on top → entered automatically. Defender row and column highlighted, the rest faded (colours stay slightly visible). Tapping a defender again = deselect.
2. **Attacker:** tap cells – in our defender's row their 2 attackers, in their defender's column our 2 attackers. The crossing of the two defenders is locked (hatched). After the 4th tap it is entered automatically: the cells not played fade and shrink slightly, the 4 attackers remain.
3. **Choice:** tap in the row who we take; in the column who they take → entered automatically.
→ Paired players fade out, the matrix gets smaller.
- **Undo** is fixed in the title bar next to the total score (the only spot that never moves): first unsaved taps, then the last step. No redo, no restart.
- Step changes are a smooth transition of the cells (same 220 ms motion); the matrix is only rebuilt on flip.

View:
- Default: only remaining players.
- Next to the title: total score of the fixed matchups (sum of scores, green/red) and x/8 paired.
- Below the matrix: fixed matchups as "Name UD [rating] VC Name" – rating centred between both sides; new matchups fade in.
- **Opponent view** (⇄ in the title bar): ratings mirrored (+ ↔ -, 0/+ ↔ 0/-), every cell outlined in red. Display only, not saved.
- Toggle in the empty top-left corner of the table (icon: four arrows pointing outward = full matrix, inward = remaining only). Taken players light grey, matchups outlined. Automatic after the pairing.
- Recommendations via the eye icon (default off): % marks next to names, ★ = best option, star badge on its cells, top 3 + most likely path.
- Demo tournaments: button "Fill demo values" in the header of the matrix page, an icon on phones (only for fake tournaments).

Solver (`PairingSolver`, domain service):
- Full game tree, memoised over bitmasks of the remaining players. 8v8 ≈ 0.2 s.
- Simultaneous steps assumed pessimistic: we choose, the opponent answers optimally (maximin).
- Per option: **worst case** (opponent optimal) and **⌀** (average over all opponent answers).
- Opponent view = negated own matrix. Unrated cells count as 0 (hint above the pairing matrix).
- Runs server-side; offline on the client possible later (domain has no dependencies).
- Later: mixed strategies (Nash per step) instead of pure maximin.

### Recommendations (levels 1 + 2 implemented, details in README)

Calculation:
- Roll up the game tree from the back: at the end every game from the matrix is known, before that each side picks its best. Opponent = same matrix, negated.
- Hidden steps as a mixed strategy (Nash per step, small LP): yields probabilities ("they play DL 45 % of the time") and thus the **most likely path** instead of just worst case.
- **Key players:** per player, how much worse the rest becomes if he is used up now → warning "no counter against SE afterwards (−3)".

Display (in the matrix, mobile):
- Defender: badge with expected final score at our name (★ = best), thin probability bar at the opponent's names.
- Attacker/choice: expected final score small in the selectable cells, best one with a star badge (90). ⚠ for key players.
- **Lists during the pairing:** toggle "Matrix | Lists" above the table. "Lists" shows the list of an active opponent (start: their defender); swipe left/right or use arrows/abbreviations to switch. Marks and notes from the matrix page are visible, also offline. Notes (line notes, list note, matchup notes "vs …") can be shown/hidden via the speech bubble at the top right, remembered per device; hiding also removes the mark colours. With the matrix expanded, already paired opponents are shown too: abbreviation greyed out, "(picked)" behind the army.
- **Attacker step:** as soon as their 2 attackers are tapped (and in the choice step), both lists stand side by side below the matrix.
- **Pre-calculation:** once when entering the pairing, only with a fully rated matrix (both modes, also with the eye switched off).
- Tapping a pick also selects it in the matrix (our side of the step); the other way round, the preview jumps to the matching pick.
- Tapping an option → **path preview**: likely matchups dashed in the matrix (numbered by round) + a timeline per round with the moves and the resulting matchups including their rating; step through rounds by swiping; final score with range (worst/best).
- "What if": press and hold an opponent's name = "assume they play that one" → recalculate.
- **Can be hidden:** the "Recommendations" switch (eye icon) next to the flip button. Default **off**, remembered per device – so that one is not unconsciously guided by numbers. Off = no numbers, no frames, no warnings.

Implementation in levels: (1) show existing maximin numbers, (2) path preview, (3) Nash probabilities, (4) key players + "what if".
Strategies (decision 15/15a): **Play safe** = lexicographic maximin (fewest forced minus games), ties by best average; **Best average** = Nash on the sum; **Avoid minus** = Nash with heavier minus.
Limit: only as good as the matrix.

`PairingSession` only stores the entered moves; the state is replayed via `PairingState` (undo = remove the last move).

## Learning from experienced captains

The user wants to show the app to friends who are strong at pairing and learn their "brain algorithm". What we know from
the user so far (hypotheses, not verified):

- They play safe only sometimes, mostly in rounds 1–2, then look at other things – not one linear rule.
- Round 3 (4 left) matters most: its decisions fix the last four games, two of which pair themselves (refused attackers,
  last two players).
- The defender and attacker decisions matter; which of the two opponent attackers to take much less.
- Matrices of two teams mostly agree on clear games (+ / -) and differ in the middle (0/-, 0, 0/+).
- Of equal options, get rid of the worse minus (built in as tie-break, 15b).

Two sources of their decisions:

- **Captain quiz** (70): fixed situations, targeted (defender and attackers per round, ties).
- **Practice pairings** (62): many decisions with a real opponent's noise; saved (64) and exported (83). Not built: a
  one-line "why" per decision. Records hold the user – tell the captains, and keep any export anonymous.

What to do with the data:

1. Agreement rate: how often each strategy's first option equals the captain's pick, per round and step type.
2. Fit a small, explainable model on option features (minus games left, worst case, Best average value, Avoid minus
   value, round, step) – a few weights instead of a neural net (too few examples for one). It becomes a fourth strategy
   ("Captain"), plugged in via `IPairingAdvisor` / `AdviceModes`.
3. Check it in `tools/ProPair.Simulation` against the other strategies (points and "-" games) and against perfect play
   in the trainer.

## PDF export

The PDF export icon on the overview page (every access, also guests) → flyout to pick the opposing teams (default: all with lists) → download. A4 portrait, built on the server. With **Only export summary** the file holds cover, contents and the overview (3.) of each picked team, but no list pages.

1. **Cover:** tournament, own team with armies, date.
2. **Contents:** every opponent with armies and rating progress, linked to the team.
3. **Per opponent, overview:** matrix + all their lists small underneath (8 lists = 4 × 2) on one page. If a list would drop below 4.75 pt: matrix on one page, lists on the next.
4. **Per opponent list, one page:** our ratings against it, the list in normal size with line marks, list note and matchup notes. Very long content is scaled down a little, beyond that it continues on a second page.

Links inside the PDF: contents → team, matrix column / small list → list page and back. No recommendations or pairing state in the PDF.

## Architecture

Hexagonal (ports & adapters). UI is replaceable, the API is the only interface.

```
src/
  ProPair.Domain              Entities, value objects, pairing rules, solver. No dependencies.
  ProPair.Application         Use cases, ports (IMatrixRepository, ...).
  ProPair.Adapters.Rest       ASP.NET Core Web API, hosts the WASM app.
  ProPair.Adapters.Sync       Separate process: Hangfire server, scheduled syncs, /sync/* URLs, dashboard /hangfire.
  ProPair.Adapters.Mongo      MongoDB implementation of the repository ports.
  ProPair.Adapters.NewRecruit Client for the New Recruit API.
  ProPair.Adapters.Pdf        PDF export (QuestPDF), implements `IPreparationPdfRenderer`.
  ProPair.Contracts           DTOs, shared between API and client.
  ProPair.Web                 Blazor WebAssembly (only via contracts + HTTP).
tests/
  ProPair.Domain.Tests
  ProPair.Application.Tests
```

- Stack: .NET 11, Blazor WebAssembly (hosted), MongoDB.
- Dependency direction: adapters → application → domain.
- The domain layer also runs in the browser (same assembly): pairing rules and recommendations work offline. The UI contains no logic of its own.

## Domain model (DDD)

Tactical DDD after Evans/Vernon:
- Small aggregates, references between aggregates only by id.
- Invariants are checked in the aggregate root, never in the use case.
- Value objects are immutable, equality by value.
- Changes raise domain events.
- One transaction changes exactly one aggregate.

### Ubiquitous language

| Term | Meaning |
|------|---------|
| GameSystem | Game system (T9A) with its armies. |
| Team | Our team, lasting across tournaments. |
| Tournament | A tournament: format, game system, participating teams. |
| Participant | A team within a tournament, with a roster. |
| Roster | Players of a participant (name, army, list). |
| Preparation | Preparation of our team for a tournament. Holds the scale and share links. |
| Matrix | Ratings of our roster against one opposing participant. |
| RatingScale | Rating levels (label, colour, score). |
| Rating | One level from the RatingScale in a cell. |
| PairingSession | A running pairing based on a matrix. |

### Aggregates

**GameSystem** (reference data)
- Id, name, armies.

**Team**
- Id, name, `DefaultRatingScale`.
- Default scale freely changeable; only affects future preparations.

**Tournament**
- Id, name, GameSystemId, `TeamSize` (3–8).
- Participants (entity): Id, name, roster.
- Rosters are brought to TeamSize during sync (`Lineups`: dummies / surplus).
- Source: New Recruit import (ExternalId = NR tournament id).

**Preparation** (team × tournament)
- Id, TeamId, TournamentId, OwnParticipantId.
- `RatingScale`: copy of the team's default scale at creation, immutable afterwards.
- `EditToken`, `ReadToken`.
- PlayerNotes: player → note on the list.
- ListMarks: (player, line) → colour + note. Line by index + text; after a re-import found again via the text.
- Invariant: exactly one preparation per team and tournament.

**Matrix** (preparation × opponent)
- Id, PreparationId, OpponentParticipantId.
- Cells: (OwnPlayerId, OpponentPlayerId) → rating; notes: cell → note.
- History: `RatingChanged` (cell, old, new, author, time), append-only.
- Invariant: a rating must be in the preparation's scale.
- Own aggregate, so that working on different opponents at the same time does not collide.

**PairingSession**
- Id, PreparationId, OpponentParticipantId, moves (defender, attacker, choice), revision.
- Invariants: moves follow the pairing flow; a device's list replaces them only if it was built on the current revision (92).
- A device keeps what it has not saved yet in a `PairingOutbox` (value kept in the browser, not an aggregate).

**OnlinePairing** (host preparation × invited team)
- Invite code, one guest seat (secret key; claimed by joining, see 87), revealed moves, each side's locked pick of the current step.
- Invariants: a locked pick cannot be changed; a step is revealed only when both sides are locked; picks follow the pairing flow.

**PairingRecord**
- Snapshot of a finished pairing (see decision 64). Never changed, only replaced under the same id.
- Invariant: the pairing is finished.

### Value objects

`RatingScale`, `RatingLevel`, `Rating`, `TeamSize`, `ArmyId`, `PlayerRef`, `CellKey`, `ShareToken`, `AuthorName`.

### Domain services

- `PairingSolver`: calculates the best path from matrix + pairing state. Stateless.

## Collaboration, notes & history

- One shared rating per cell, last change wins. Every change as `RatingChanged` (who, when, old → new).
- Author: the name is asked for on the first edit and stored in the browser.
- **Cell:** tap = bottom sheet with the rating (closes it), the note on the matchup (always open) and "Show history" (loads on demand). "Show history" is also below the list notes under the matrix (your own matchup). No history icon.
- **List:** tap on a player's name = panel: **list on top, notes below**.
- **Marks in the list:** tap a single line → 6 colours (red, orange, yellow, green, blue, pink; colour applies immediately, the field stays open until OK) + a short note shown on the same line ("Careful, can take flamethrower"). Colours have no fixed meaning – the team decides. Remove mark = ✕.
- A dot at the top right marks cells/players with a note.
- Matchup notes live in the `Matrix` aggregate, list notes in the `Preparation` (apply to all opponents of the tournament).
- Empty text deletes a note. Max. 2000 characters.

## Status POC

- Pages: tournament selection/import → choose team → overview (share, opponents, progress) → matrix.
- Matrix: dropdown per cell, colours from the scale, list via tap on the player.
- Saving with optimistic versioning (Mongo), retry in the use case, client writes sequentially.
- Tests: domain (matrix, tournament, preparation), application (flow with fake source, in-memory repos).

## Decisions

| # | Topic | Decision |
|---|-------|----------|
| 1 | Scale | Default on the team (5 levels: +, 0/+, 0, 0/-, -). Copy per tournament, fixed there. |
| 2 | Multiple editors | One rating per cell, history with author. |
| 3 | Share link | Two tokens: edit and read-only. |
| 4 | .NET | .NET 11. |
| 5 | Opponent view | Negated own matrix. |
| 6 | Live sync | Not in the MVP. SignalR later as a nice-to-have. |
| 7 | Matrices | One matrix per opposing team per tournament. |
| 8 | Modelling | DDD, aggregates as above. |
| 9 | New Recruit | Import in the MVP, initially fake source. |
| 10 | UI | Mobile first. |
| 11 | Pairing | Selection by tap in the matrix (names = defender, cells = attacker/choice). Remaining matrix, flip to full matrix (taken = grey). Recommendations off for now. |
| 12 | Notes/history | Long-press/right-click sheet per cell, list note via tap on a player. |
| 13 | Recommendations | Can be hidden, default off (no psychological influence). |
| 15 | Recommendation modes | Three strategies, picked in the pairing (device remembers): **Play safe**, **Best average** (Nash, before "Optimal"), **Avoid minus** ("-" 1.5×, "0/-" 1.25×, default). Default chosen by simulation (`tools/ProPair.Simulation`, 2000 random matrices, opponent misjudging middle ratings): avoid minus keeps almost all points of best average with about 30 % fewer "-" games; play safe costs about 1 point per pairing. Weighting only for the decision, everything shown is real points. Best average / avoid minus per pick: total score + this round, each with most likely value and its probability. Path: corner in the cell (black / black-light grey split / light grey per round), same corner on the "Round N" labels. |
| 15a | Play safe | Why: the Nash recommendations felt wrong – they maximise the sum (a "+" makes up for a "-"), assume the opponent knows our matrix, and equally good options are ordered by tie-breakers. Captains pair differently: "what can the opponent force on us?" (a defender with one minus is safe – we refuse that attacker). So: worst case per step (maximin, the opponent answers our move), compared lexicographically: fewer "-" first, then fewer "0/-", then points – no plus makes up for a minus. Equally safe options: the better best-average value wins (shown as Ø). Display: "At least x", the minus games the opponent can force ("Worst case 1× - 3× 0/-" / "No minus possible"), no percentages, only ★ at the best option. Next: check against example decisions of experienced captains. |
| 15b | Equal options | Options less than 0.1 apart are equally good: all get the ★ and rank 1, with a hint above the picks; our own players show no percentages any more (an equilibrium shows "100 %" at one of several equal options – it looked like a clear winner, e.g. Julian over Giulio although both were equally good). Tie-break among them, after safety: the option that leaves us fewer minus matchups (a "-" weighs more than any number of "0/-") – the captain's rule "get rid of the '-', not the '0/-'". Applies to every strategy; in *Play safe* the better *Best average* value counts first (in bands of 0.1), the rule decides between options that are equal there too. Simulation (1 Dec 2026, same matrices with and without it): *Best average* and *Avoid minus* change by less than 0.1 points, *Play safe* scored 0.06–0.14 less with practically as many "-" games while the rule ranked before its *Best average* value. With the value first (adopted) it scores 0.13–0.19 more than with the rule first, again with as many "-" games (`tools/ProPair.Simulation`). Display changed by 94. |
| 16 | Offline | Local-first pairing: domain assembly also in the browser, moves local + queue, sync via complete move list, recommendations with round values pre-calculated by the backend. PWA: app starts without network after the first visit. Who wins between two devices: 92. |
| 14 | List marks | 6 colours + line note, list on top, notes below. |
| 17 | NR sync | Separate process (`Adapters.Sync`, Hangfire, Mongo storage), daily, today to +12 months. Only T9A 3rd Edition, only team tournaments, no leagues, nothing closed/past. API only enqueues "Update" (`ISyncQueue`). |
| 18 | List change | New list = new player id. **Opponent:** ratings/notes against them start over, `ListChangedAt` → info icon and to-do. **Own team:** nothing happens and nothing is shown – ratings, notes, list marks, pairing and "who am I" follow the player to the new id (`FormerIds`); the team decides itself what to change. Hidden lists: last state stays, badge "No lists visible". |
| 19 | Team size | 3–8, most common player count of teams with 3 or more (tie: the larger). Army from the list text (NR does not deliver JSON before the tournament). |
| 20 | Non-players | A player is whoever has a list. Coaches, judges, NPCs are not imported; teams without players and with fewer members than the team size are dropped. |
| 21 | Incomplete rosters | Missing players/lists → "Dummy". Surplus lists stay out (the first ones count). Warning "Incomplete roster" in the tournament list, team choice, overview and matrix. |
| 22 | List format | Anti-corruption layer in the New Recruit adapter (`ArmyListTranslator`): header lines, point totals, footers and duplicate lists removed; placeholders ("kadrowicz") are not a list; unknown formats only lose total and footer. Army is detected from the raw text beforehand. List comparison counts only the units. |
| 23 | Release | One Docker image for app and sync (two processes, if one ends the container restarts). Sync URLs only reachable inside the container (no login). Azure DevOps like FadingFlame: build → Docker Hub, release via SSH + docker-compose behind Caddy. Own MongoDB in the compose file (no open port, own network), secrets only in Azure DevOps. |
| 24 | Who am I (without login) | In the edit link you pick via flyout which player of your own team you are (stored per team in the browser, changeable any time). Without a selection no opponent matrix. The player name is the author of all changes; the free name field goes away. Later replaced by login. Changed by 77. |
| 25 | Matrix view | Own row highlighted. Tap a cell → flyout with ratings instead of a native select. Below the matrix a carousel (swipe/arrows) through the opponent lists: header with army and name, below it your own rating (+ delete), then the list with marks and notes. Team mates open their list with a close button, afterwards the carousel again. No automatic scrolling. |
| 26 | URLs | Speaking resources, one page per view: `/` tournaments · `/tournaments/{id}` choose team · `/preparation/{token}` overview · `…/opponent/{id}` matrix · `…/opponent/{id}/pairing` pairing matrix · `…/pairing/lists` lists. The API keeps its paths. |
| 27 | Recommendations | On by default in the pairing; the device remembers if you show/hide them. |
| 28 | Entry | Start page = tournament search with optional game system filter. Tournament page → "That's us" on a team. Once you have teams, the start page shows a to-do list and a pinned tournament (default: the most urgent one) above the search. |
| 29 | Login | Optional, via the existing identity provider (OIDC: Google, Discord, …). Without login everything works via links as today; login adds my teams on every device, to-dos, pinned tournament, player link instead of "who am I". Admin needs login. |
| 30 | Claiming a team | ~~Open for everyone → replaced by 38: "That's us" only starts a preparation if the team has none; otherwise link or login needed.~~ → replaced by 76. |
| 31 | Game systems | The game system belongs to the tournament, not to the team or the user. Only the tournament search filters by system. |
| 32 | Tournaments | Global (synced from NR, shared by all teams); preparations are per team. |
| 33 | PDF export | Server side with QuestPDF (Community licence: free below USD 1M yearly revenue). Layout see "PDF export". Needs network to create; the file is then offline. |
| 34 | Tournament day | Tap the opponent in the list, no manual "set next opponent". The opponent of the current round from the New Recruit round pairings is not planned (dropped 01.12.2026). Search field on the team list of the tournament page and on the opponent list. |
| 35 | Login (build) | Part of the next build step, via the existing identity provider; profile page with my teams and sign out. |
| 36 | Game systems (later) | Only T9A for now. The UI keeps room for a system filter, the registry per system comes later. |
| 37 | Demo | `/demo` opens a demo matrix straight away, but is not linked anywhere – only reachable if you know the link. |
| 38 | URLs & access | Speaking URLs without ids: `/tournaments/{tour}/{team}/{opp}[/pairing[/lists]]`, e.g. `/tournaments/etc-2027/germany/austria`. Pages with read/write rights need **either** `?k={token}` **or** a login that is member of the preparation. Token: 10 chars Crockford base32 (50 bits), separate edit and read tokens. Opening a `?k=` link while signed in makes you a member. Without access: hint + sign in. Replaces the page URLs of decision 26. Changed by 77. |
| 39 | Sharing | Share button on the preparation, two ways (default tab: people): **link** (a new token per link, edit or read, optional label, revocable) or **people** (search users registered on ProPair by display name, add them with edit or read). List "who has access" with remove/revoke. No e-mail invites (dropped). Replaces the two fixed tokens of decision 3. Changed by 77. |
| 40 | Matchup header | Matrix and pairing replace the brand bar: back to the overview, opponent name as a switcher (bottom sheet with progress, keeps the view, last answer cached for offline), segmented control Matrix \| Pairing. The view switch inside the pairing is called **Matrix \| Lists** (same word as the rating matrix tab; the pairing board is the matrix of the current matchup). |
| 41 | Progress & order | "You x/8" = rated cells in my row ("who am I"), "Done ✓" when complete; without "who am I" the team progress. Opponents not done come first, otherwise tournament order. Search on opponents and teams also finds player names. |
| 42 | Demo (build, replaced by 55) | `/demo` is built on the fly from the fake source (`GET /api/demo/matrix`), changes stay in the browser's memory; matrix only, no pairing. The "Try a demo" section left the start page; demo tournaments are imported through the API (development). |
| 43 | Slugs (build) | Tournament slug = name + year (year not repeated), collision "-2", "-3". A renamed tournament redirects from the old slug, which stays reserved. Team slugs are unique within the tournament; teams are matched by name in the sync, so a renamed team is a new team (nothing to redirect). |
| 44 | Access (build) | API per preparation: `/api/preparations/{tour}/{team}/…?k={token}`. Missing or wrong token and "not started yet" give the same 403. The device remembers the token per preparation, adds `?k=` to the address and never replaces an edit token by a read one; the offline pairing copy is stored per page, not per token. Changed by 77. |
| 45 | "That's us" (build) | ~~Refused once the team has a preparation; the tournament page shows **Open** on top for teams this device has a link for. The service worker needs no route list (every navigation gets the app), checked offline with the publish build.~~ → replaced by 76. |
| 46 | Login settings | Public client `pro-pair` (code + PKCE) at the identity provider; scopes `openid profile email roles pro-pair-api`. The server hands the settings to the app (`/api/auth-config`, kept on the device). `Auth:Authority`: production by default, test in Development, other deployments set `Auth__Authority`. The API accepts JWTs (`at+jwt`, audience `pro-pair-api`). Display name = `given_name` (`name` holds the e-mail address there); no e-mail address is stored. |
| 47 | Members (build) | Memberships are stored on the **preparation**, not on the user (its invariants: the creator is not removed by others, the last member with edit rights stays). The user holds display name, player links and pinned tournament. "That's us" signed in = creator. A `?k=` link opened signed in joins with the link's rights, never lowering them. Removing a team in the profile also forgets the token on that device. Changed by 76. Changed by 77. |
| 48 | Who am I (signed in) | Stored per preparation by player name (survives a changed list); without a link the unambiguous name match, otherwise the device's choice. The display name signs every change, so rating needs no picked player. Changed by 77. |
| 49 | Admin (build) | Role `admin`: sync and job dashboard on `/admin`, "Update from New Recruit" (button only shown to admins), demo import outside Development. `/hangfire` opens through a one-hour cookie an admin gets on `/admin`. The sync process stays reachable inside the container only. |
| 50 | Sign-in and offline | Anonymous visitors never wait for the identity provider. When a signed-in user's token cannot be had, calls with `?k=` go out without it, others count as "no network" (the offline pairing keeps working). Members without a token download the PDF through the app. |
| 51 | Share links (build) | A preparation starts with one edit link; more are made on demand (label up to 40 characters, at most 30). Revoking stops the token at once; members who came in through it stay. Refused: revoking the link you are using (unless you are a member with edit rights) and the last way to edit. Changed by 77. |
| 52 | Share sheet (build) | For edit rights, also without sign-in (links and "Who has access"); adding people needs a sign-in, the default tab People says so. Read-only access no longer sees any link. People search: 3+ letters of the display name, names only, the avatar is the initial. Changed by 77. |
| 53 | Start page (build) | Signed in: the pinned tournament, otherwise the soonest one with something to do, otherwise the soonest upcoming one; while it runs the next step is "Open tournament". Pin on the card and in the profile. Without sign-in: up to 5 recently opened preparations of the device with a sign-in hint. First visit: short explanation and "How it works", no demo link. No system filter or badge yet (#36), the "T9A Pairing" header tag is gone. |
| 54 | To-dos (build) | `GET /api/me/start`, soonest tournament first: pick who you are · new list of an opponent (until rated) · opponents not rated by you (placeholders not counted) · lists not visible yet (information). Nothing for finished tournaments and read-only access. Changed by 77. |
| 55 | Demo (changed) | `/demo` opens the preparation of a dummy tournament, so everything can be tried including the PDF export. Replaces 42 and "straight to a matrix" in 37 (still not linked anywhere). One stored preparation shared by all visitors, created on the first call (`POST /api/demo`), pre-rated with a note and a list mark; changes stay. It joins nobody's teams and is not listed under "Recently opened"; the first player is preselected. |
| 56 | Data until there are users | No users yet: the database may be wiped at any time, no backups or new migrations needed. The sync process runs the upcoming sync when it starts (not in Development), so a deployment always has data; the demo recreates itself on the next visit of `/demo`. Still true now that pairings are collected (64): the saved pairings may be lost for the time being. |
| 57 | No compatibility yet | Removed: adding slugs to stored tournaments, converting the two fixed tokens into share links, redirecting `/preparation/{token}` links. A database from before the share links has to be wiped. |
| 58 | Job storage start | Job storage that is not set up as the library expects (old, unknown or half-written, e.g. after the database was wiped under a running app) is dropped (only `hangfire.*`) and set up anew instead of migrated; no backup collections. It holds only the sync queue, which every start fills again. Before, the container crashed at every start. |
| 59 | One team per tournament | A team one can edit is one's own. With exactly one, the tournament page opens it straight away (the overview then leads back to the tournament list); with any, "That's us" is not offered. Signed in, the server refuses a second one too. Teams one can only read do not count. Changes 45. Changed by 76 and 89. |
| 60 | Leaving a team | "Leave team" on the overview. As long as nobody else is a member, someone with edit rights can **delete the preparation** ("That's us" taken back): ratings, notes, links and pairings go, the team can be picked again. **Leave** keeps the preparation (signed in: removes the membership, not for the last editor; without sign-in: the device forgets the link). The demo offers neither. Changed by 76. Changed by 77. |
| 61 | No link when signed in | "That's us" signed in makes the creator a member and creates **no link**; links are made on demand under Share, adding a user adds only the user. Without sign-in the one edit link stays. Changes 51. Changed by 77. |
| 62 | Practice pairing | Only from the profile (sign-in needed): "Generate random practice matrix" as the first row, below it every fully rated matrix of my teams (soonest tournament first, 3 shown, "Show all") – two taps from anywhere. Trainer page `/practice` or `/practice/{tour}/{team}/{opp}`: same board, no recommendations; the opponent pairs with *Best average* on his own view of the matrix (every middle cell misjudged by one level with 30 %, + and - seen alike). Our matrix is the truth. Random matrices lean slightly our way, as teams tend to see their own matrix (+ 13 %, 0/+ 25 %, 0 32 %, 0/- 20 %, - 10 %: about +7 over 8×8, roughly three of four above zero; an assumption, see "Open points"). Result only at the end: you vs **perfect play** = the most the pairing could bring against this opponent, knowing how he answers (exact search, about 1 s on the server); every decision with its loss and the better move; "Show their matrix" marks the cells he saw differently. Afterwards: **New game** (new seed), **Replay with hints** (same matrix and opponent, with what *Play safe*, *Best average* and *Avoid minus* recommend at every step – they only know our matrix) and stepping through every decision (tap it in the result, ‹ ›): the board as it was, you, them, perfect (knowing him) and the three strategies. The games that pair themselves at the end (refused attackers, the last two) are a step of their own: in play the remaining 2×2 stay in the matrix with those games marked until one is tapped; when stepping through, "Last games" is the last step. Runs on the server, stateless (seed + all picks in every call); needs the network. Changed by 77. |
| 63 | App updates | A new version is activated right away if it is ready before the first tap, otherwise offered in a banner (never reload under the user's hands, nor during a sign-in). Checked on opening, on return to the foreground and every 5 minutes. Changed by 81. |
| 64 | Saving pairings | To collect data on how people decide. Only **finished** pairings are saved, practice and real ones, flagged `IsPractice` (collection `pairingRecords`, aggregate `PairingRecord`): kind (random practice, matrix practice, live, online), time, per team its players, matrix at that time, user and whether recommendations were shown, and every step of both sides. Needed because the live pairing is overwritten by undo and restart and the matrix can change later. A live pairing corrected with undo stays one record; taken back completely or with another first step it is a new one. The `/demo` preparation is left out. |
| 65 | Online pairing | Two teams pair against each other over the network, each side picks only for itself. **Create online pairing link** on the pairing (edit rights; one per matchup, asked again it is the same). The link `/online/{code}` opens the invited team's side. The link alone never opens that team's matrix (the inviting team knows the link): the matrix board (lists, notes, recommendations) only on a device that has access anyway (team link or login), otherwise a simple view with sign-in hint – both teams' players with army and the fixed matchups, no ratings, lists via an icon at the name. From one's own UI: **Join with a link** on the pairing, later **Open online pairing**. Every step (defender, two attackers, choice): select, then **Confirm** (lock icon) at the bottom – final, no undo. Revealed once both sides have confirmed; before that the server never sends a pick to the other side. The first to join takes the seat (the inviting team cannot take it with its own link); the host can **Start over** (same link) or make a **New link** (frees the seat, the old link dies). The finished pairing becomes the pairing of both teams – the invited team's only if its preparation is connected with edit rights – and is saved once (64). A re-imported roster starts it over. Needs the network, the app polls every 1.5 s (SignalR later); the offline pairing stays as it is. Changed by 77 and 78. The button names the selection (96). |
| 66 | Opponent status | At the top of the online pairing, two people plugged into each other. **Waiting** (grey, "Waiting for opponent…"): own person and a disconnected cable, the second person is gone but its space stays. **Joined** (green, "Opponent joined the pairing"): cable connected, the second person fades in. **Lost** (red, "Opponent connection lost", 8 s without a sign of life): like waiting. Tabler icons `user`, `plug-connected`, `plug-connected-x`. Who was there when is kept in memory (`IOnlinePresence`), not in the aggregate. |
| 67 | Army icons | Every army type can carry an icon (`Army.Icon`, `{game system}/{file}`), shown with the short name in the app and the PDF; without one only the short name. Black symbols on transparent ground (inverted on dark backgrounds), each in two sizes with the same name: 96 px for the app (`src/ProPair.Web/wwwroot/img/armies/{game system}/`), 256 px for print, embedded in the PDF (`src/ProPair.Adapters.Pdf/armies/{game system}/`). Another system (40k …): declare its armies with an icon and add both files, a test checks that they exist. The 9th Age: the black logos of the forum download [High Quality Army Logos](https://community.the-ninth-age.com/filebase/file/1278-high-quality-army-logos/) 1.0.3 (1000 px), scaled to a square ground (gray + alpha; app files about 140 KB together, print files about 600 KB), the small ones served by the app so they work offline – 9th Age artwork, see their [legal notice](https://the-ninth-age.com/footer-annex/article/legal-notice) (CC BY-ND 4.0). Armies are still looked up in The 9th Age only (`DtoMapping`, PDF `Book`). The icons stay where they are, in our repository (decided 01.12.2026). |
| 68 | Staying signed in | The app asks for `offline_access`. The refresh token is reused (as at Fading Flame), valid 400 days from the last use and at most 10 years, one new one per sign-in; the identity provider keeps it in its database. The device keeps it in `localStorage` (`wwwroot/js/auth.js` completes the settings of the Blazor login library, which only knows `sessionStorage`). It is dropped only when the provider rejects it (`invalid_grant`) or on sign out, which revokes it; no network keeps the sign-in. The library's session monitor is off. Changes 46. |
| 69 | Matrix page, slimmed | Only what is needed to rate: no demo banner, no "who am I" picker (picked on the team overview; it only appears when a matrix link is opened without a choice), no title line with the count, no legend or hint. One flyout per cell instead of quick rating plus long-press sheet. Changes 12, 25. Place of the picker changed by 95. |
| 70 | Captain quiz | To learn how strong captains decide (see "Learning from experienced captains"): **18 frozen situations** (`QuizSituations`, generated by `tools/ProPair.Simulation -- quiz`, not regenerated once people answer) – each one decision of our team in an 8v8 pairing on a dummy matrix (default scale): matrix as a 64-digit string, invented players, the moves both sides made before (both sides played a random strategy per step, the opponent on the negated matrix) and the step to decide. Frozen with each situation: the first option of Play safe, Best average and Avoid minus, and all equally safe options of Play safe (`Tied` = more than one), because Safe is too slow to compute on request and must stay comparable when the algorithms change (one exception: on 1 Dec 2026 the Play safe pick of situation 2 was updated to the new ranking of 15b). Composition, asked in this order: round 1, 2 and 3 (eight, six, four players left), in each 3 defender and then 3 attacker decisions; the choice of the opponent attacker is not asked. 3 ties (Play safe tied), 3 controls (all strategies agree), 12 where the strategies disagree. Players are addressed by position (0-7); a pick is the defender or the two attackers. The set has a number (`QuizSituations.Set`): answers given to an earlier set do not count, the link stays. **`QuizInvite`** (own collection `quizInvites`): one per person, nickname given by the admin, token like share links (10 chars Crockford base32), answers per situation (replaced when answered again; the pick must be a legal option). Admin (Admin page, policy `admin`): create link, list with progress and one stacked bar (finished / started / nothing yet), delete (with confirmation), export all answers as JSON (`GET /api/admin/quiz/export`: situations incl. matrix, prior moves, strategy picks, tie flag, and every answer with the names and whether it equals each strategy's pick) – to hand to Claude for the analysis. The person opens `/quiz/{token}` (no sign-in, no name input; `GET /api/quiz/{token}`, `PUT /api/quiz/{token}/answers/{index}`), reads that these are separate examples, each with its own matrix and teams, and sees the practice board headed "Round 1 · Example 1 of 6" with one progress bar per round, no hints or feedback, continues at the first open situation on the next visit, can step back to change an answer. Not part of the normal workflow: no "why" questions, no PDFs. Builds on 15, 62, 64. |
| 71 | Admin pages | The identity provider gives ProPair admins the role `admin-pro-pair` (claim "role"); the server policy (`Auth.Admin`) and the app check that same role, defined once in `ProPair.Contracts.Roles.Admin`. Admins see a section **Admin** in the profile below "My teams": **Captain quiz** (`/admin/quiz`: links, progress, delete, export) and **Admin** (`/admin`: New Recruit sync, job dashboard). |
| 72 | Rules in the lists | Units, upgrades and special rules in an army list can be tapped. **Source:** the public data repository New Recruit builds its T9A armies from ([vflam/t9a](https://github.com/vflam/t9a), BattleScribe JSON: one file per army plus game system, common items, spells); no New Recruit login. **Sync:** a job in the sync process like the tournaments (daily 04:00 UTC, once after a deployment, `POST /sync/rules`); it downloads only when the repository changed, translates the files into our own compact form (anti-corruption layer in the New Recruit adapter, texts as plain runs, never HTML) and stores one document per army (collection `rules`). The app only asks our database; a failed sync keeps the last state. **Matching:** when a list is shown, each line is split into unit and options and looked up in that army (the unit's own entries first), so rule updates apply without a new tournament sync. Unknown words stay plain text. **UI:** every recognised upgrade has its own tap target and opens a small flyout with its text; tapping the unit name opens its profile (characteristics, special rules, mounts) with the upgrades of that line listed again, each tappable; special rules and rules named inside a text open in the same flyout (back button). Tapping beside a word still marks the line. **API:** `POST /api/rules/lists` (army id and text per list) answers with the tappable parts of each line and every card reachable from them, compressed. **Offline:** matrix and pairing load the rules of the whole matchup, the device keeps them (Cache API) and asks for them again once per visit. Tried on 1,948 imported lists: 99 % of the unit lines and 96 % of the upgrades found, most of the rest names of magic paths, which have no text. **Limits:** always the current rules version, English texts (profile: 75). Licence: the repository has no licence file; the texts are used as described here (decided 01.12.2026). |
| 73 | French lists | A few lists are written in French. New Recruit's French translation (`translations_fr.json`, English → French) is not in the public data repository; the sync process reads it once a day, without login, through the interface of the New Recruit website (`books_get_book_row`) – an internal interface that may change without notice; a failure keeps the last copy and English lists never depend on it. Used only to **recognise** names: a list with several names known only in French is read as French (French meaning first – the French "Lance" is the Spear), accents and plurals do not matter. The texts shown stay English (the translation covers only about half of them). Job `sync-rule-names` next to `sync-rules` (also `POST /sync/rules`), only names are stored (collection `foreignNames`); two different names that only the translation knows make a list French. On the 10 French lists of 1,948: units found 52 % → 87 %, upgrades 43 % → 91 %. |
| 74 | Languages | The texts of the app in English, German, French, Italian, Spanish and Polish. One RESX file per Razor page or component (`Pages/Home.resx`, `Pages/Home.de.resx`, …; the neutral file holds the English text). The texts are used through generated members, never string keys: `Texts.Home.SignInToSeeYourToDosOn`, placeholders as methods (`Texts.Home.X(a, b)`); the members in `Texts/<Page>.cs` read the RESX with `nameof`, so a missing translation shows English. The language is chosen in the top bar and kept per device; without a choice the browser's language is used. Not translated: army and list texts, rules data, brand names, and exception or server messages (`e.Message`). Number and date formats stay German (`Format`). |
| 75 | Unit profile | As in New Recruit: blocks **Global** (Cha and Mob in inches – "Adv" and "Mar" in the data –, Dis, Rsr, Hgt), **Defensive** (HP, Def, Res, Arm, Aeg), **Offensive** (one row per attacking part; rider first, then the parts of its mount, e.g. platform crew and chassis – no mount headings; the names of a chosen mount's rows are blue and open the mount). Rules are a line of links, not buttons, from 760 px width in a column on the right ("Model rules" beside Global; weapons, attributes and properties beside each attacking row), below on phones; model rules are sorted by name: **dark** what the unit always has, **blue** what its upgrades bring (including a chosen mount). A value shows the printed number and behind it, in **green** brackets (wrapping only if there is no room), what it becomes with equipment, upgrades, mount and conditional bonuses: the mount's global and defensive values replace the rider's except where it says "C", mounts can raise the rider's armour, items counted by number add up, attack and defence end at 10. The changes come from the army books' modifiers (`affects`), not from reading texts. Bonuses the army books mark as conditional (charge – also of the lance –, duel, shield …) are part of that one value, as in New Recruit; the text of the weapon or rule says when they apply. A weapon or rule written at certain attacks counts for those rows only, as the data says (New Recruit also adds the sloop's lance to its chassis). **Not calculated:** unmarked bonuses of items used once or activated, and conditions on the rest of the army. With several close combat weapons to choose from, only a weapon named in the list counts. **Texts:** a ranged weapon is shown as a table (Aim, Range, Shots, Str, AP – as the unit takes it, e.g. its own aim) with the attack attributes below; every rule written in bold and every special rule a model, weapon or item can have is tappable wherever a text of a rule, weapon, spell or item names it (words the rulebook merely explains, e.g. "Dice", are not). |
| 76 | Copies per team | **Every team stays free.** "That's us" always makes **one's own copy** (preparation) with the team's lists; a team can have any number of copies, they see nothing of each other, nobody is locked out. A link says which copy is meant; signed in without a link the membership counts. **Hint before another copy:** if somebody is already at it, "That's us" first shows "Germany is already being prepared", name and last activity (nothing else), "Ask … for the team link" and **Start my own**; copies without a rating are mentioned for 24 hours only. **One team per tournament:** after "That's us" a one-time "You are now Germany. Wrong team?"; the way out is **⋯ → Change team** next to Share (no permanent link). Who started a copy may **delete** it as long as nobody else is a member (or only leave); who came by link only **leaves**. Opening a second team's edit link: an untouched own copy is deleted without a question, otherwise **Switch / Keep mine** (saying whether theirs is deleted or just left). The last member with edit rights may leave while an edit link remains. `/demo` keeps its one preparation. Not built: removing untouched copies, asking to join. Replaces 45 and the rule of 30 and 38 that a team is prepared once; changes 47 and 60. Changed by 77. |
| 76 | Demo tournament ETC 2026 | The demo is **ETC 2026**: the 26 national teams with the 208 lists they played, so there is much to click through. Taken once from New Recruit, cleaned as in a sync and shipped with the app (`Adapters.NewRecruit/Fake/etc-2026.json`), so it needs no New Recruit login. **No real names:** players appear under a nickname – the one they use in New Recruit, otherwise an invented one. Ratings, notes and marks are invented and say nothing about the players; `/demo` is the view of Germany. Replaces the invented teams of `demo-etc-2026`; the smaller demo tournaments stay invented. The demo tournament got a new id, so a stored old demo is left behind and the new one is created on the next visit. Changes 55. |
| 77 | Access: admins, one invite link, guests | **Account needed** for "That's us", managing people and links, and every pairing (practice, live, as host of an online pairing). **Admins:** whoever starts a copy is its admin and can make members admins; only admins create or reset the link, invite, remove and delete. All admins are equal (they may remove or demote each other, the starter included); at least one stays. Admins may delete the copy even with other members, after a confirmation that says how many lose it. **One invite link per preparation,** no read/edit distinction any more: it exists only once an admin generates it, can be reset (the old one dies at once) and can be given an expiry (default: none). Removing a member says that the link still lets them back in and offers a reset. **Opening the link:** "… invited you to team …" with **Accept invite** (sign in, become a member) or, small below, **Continue as guest**; guests see this page on every click on the link. Members go straight to the team, signed in there is no guest choice. Accepting is the only way in by link (no joining as a side effect any more); the rules of 76 for an own copy apply at that moment. **Guests** rate, write notes and list marks and download the PDF; no pairing, no managing (enforced by the server). Who signs in later on the start page is offered the invites the device knows. **Who am I:** everybody picks, including **NPC / Coach (non-playing)**; guests in the browser, members on the server (48). **Unchanged:** `/demo` incl. its pairing without account; the invited side of an online pairing needs no account (stays that way, decided 01.12.2026). Replaces 39, 51, 52 and 61 as far as links and rights are concerned; changes 24, 38, 44, 47, 48, 54, 60, 62, 65 and 76. **Build:** the link page is `/invite/{token}`; "Continue as guest" leads to the usual pages with `?k=`. A guest may still read a pairing and its recommendations (the invited side of an online pairing shows its board, 65), every entry is refused. Members keep no token on the device. Switching teams is decided when accepting, by the server. A database from before has to be wiped (56). |
| 78 | Online pairing as a view | A matchup has three views: **Matrix · Pairing · Online** (on phones on a line of their own, so the opponent's name keeps its space). **Online** opens the online pairing with the other team and creates it on the first visit; on a device that joined that team's pairing through their link, it goes there instead. The entry section under the pairing is gone, with it **Join with a link**: whoever gets a link just opens it. Without the own matrix, the invited side offers **Sign in** at the top (once finished: below the matchups) and comes back to the same page with the own board. The invite box has only **Copy link** and **Recreate link** (the old link dies, the seat is free, revealed steps stay). **Start over** and **Share** are gone; a pairing only starts over when a re-import changes a roster. A finished pairing keeps its board: with a matrix the whole matrix opens again with the games marked and the matchups below; without one both teams' players stay on top, all greyed out (their lists still open there), with the matchups below. Matchup rows have fixed army columns, so they line up. Changes 65 and 77. |
| 80 | Reset database | For a clean state without a login to the server, needed whenever the stored format changes (56). Started only on **Admin** (`/admin`, button **Reset database**, then a warning with a second button **Yes, definitely reset** placed below, so a double tap deletes nothing; `POST /api/admin/reset-database`, admins). The job dashboard lists no recurring job for it, and **Requeue** on an earlier run deletes that run instead, so nothing resets without the warning. The sync process drops every collection – all users' data, also pairing records and quiz links with their answers, and whatever earlier versions left – except the job storage (`hangfire.*`, where the running job lives, 58), sets up the indexes and queues the army rules, French names and upcoming tournaments, in Development too. No automatic retry, so a failed reset cannot wipe later entries. `/demo` recreates itself (55). Available in every stage, production included. |
| 81 | App updates on page change | A waiting version no longer depends on the banner: the next page change inside the app (link, navigation in code, back and forward – not a redirect, nor board ↔ lists of the pairing) reloads into it, as soon as no saving request is running (given up after 5 s, then the next page change). A page loaded past the service worker (Ctrl+Shift+R) activates the waiting version too, so other tabs and the next visit do not stay on the old one. Changes 63. |
| 82 | Preparation overview menu | One **menu button** (☰) top right holds the actions of the preparation: **Who am I** (shows the current choice, opens the list of players to tap), **Share** (admins only; the sheet of 77), **PDF export** (disabled until opponent lists are known) and, set apart, **Change team** / **Leave team** (not in the demo). Gone from the page: the Share button, the access row with its counts, the "I am" selector and the "Offline" section; the yellow "Who are you?" prompt stays as long as nothing is picked. Above the opponents two **progress bars** over all opponents with what is left to rate: **You** (my rows; hidden without a player) and **Team** (the whole team). Changes 24, 41, 47 and 77. Changed by 85. Changed by 95. |
| 83 | Export of practice pairings | To analyse how people decide (64), like the quiz export (70): **Admin** (`/admin`) → **Export practice pairings (JSON)** (`GET /api/admin/practice/export`, admins) downloads every finished practice pairing, oldest first. **No names:** neither people nor teams or players; the same person has the same captain number, players are positions with their army. Per pairing: random or matrix practice, time, scale, the person's matrix and the computer's view of it, every game and the score, whether hints were shown, and every decision with both sides' picks, what *Play safe*, *Best average* and *Avoid minus* would have picked on the person's matrix, the tied options of Play safe and whether the person agreed with each first option. The strategies are computed when exporting (60 pairings: about 4 s on a desktop PC), so they are those of the current version. Real pairings (live, online) are not included. |
| 84 | Open demo tournament | In the demo tournament **everybody can do everything**, without account or link. `/demo` leads to the **tournament page** (nobody starts as Germany); **That's us** on any team opens that team's one **shared preparation**, created and pre-rated on the first visit (`POST /api/demo/teams/{participantId}`). Everybody who opens it is **admin** (also Share, link and people; a reset or expired link locks nobody out). No player is preselected. Seeded ratings and notes are signed **Demo-User**. **Reset:** every opened team gets a fresh preparation (ratings, notes, marks, pairings and members gone, same address) – every week in the night to Monday, 04:00 Europe/Berlin (Hangfire `reset-demo` in the sync process), and any time with **Reset demo** next to the menu of a demo preparation, after a confirmation that mentions the weekly reset (`POST /api/demo/reset`, open to everybody). Unchanged: one preparation per team (no own copies), nothing is listed under "Recently opened" or joins anybody's teams by visiting, demo pairings are not recorded, the preparation cannot be deleted or left. Changes 55, 76, 77 and 82. |
| 85 | Preparation actions as icon bar | No menu any more: the actions of a preparation are a **row of buttons** top right, from left to right: **Reset demo** in the demo tournament or **Change team** / **Leave team** elsewhere; the chosen player (**user icon, name, faction chip**; opens the list of players); **PDF export** (document with download arrow, disabled until opponent lists are known); **Share** (admins only). Icons only besides the player, with the name as tooltip and accessible label. As long as nobody is chosen there is no player button: the yellow **Who are you?** prompt on the page asks (no dialog opens by itself). On a narrow screen the row gets its own line. The tournament page drops "Which is your team?"; its search field says **Search team or player**. Changes 82 and 84. Changed by 95. Icon changed by 100. |
| 86 | Online invite and top bar | The invite link of an online pairing is a flyout (copy, recreate) opened by a **Share** button (icon and label) at the right end of the connection bar (status), not a box in the page. The matchup pages (matrix, pairing, online) keep the top bar with brand, language and account; the matchbar sits below it (changes 40). The pairing's title bar shows tournament and matchup again, on two lines left of its buttons (above Matrix | Lists). |
| 87 | Claiming an online invite | Opening `/online/{code}` no longer takes the guest seat: the page names both teams and the invited team claims the link with **Join as {team}**, told that it is then bound to this browser (signed in: to the account), with the offer to sign in first. A link claimed by somebody else says so and asks for a new one. Back on the same browser, or signed in as whoever claimed it, it opens straight away. The inviting team's link flyout then says **Link claimed by {name}** (without sign-in: "not signed in") above the address; otherwise it stays as it is, **Recreate link** still asks first, because it removes the invited team from the seat. No sign-in is required to join: it would not stop anybody taking the seat with a second account, and whoever is locked out notices at once. Changes 65, 78 and 86. Buttons changed by 99. |
| 88 | Service worker only for app files | The worker answers only GET requests for the app's own files; API calls, the job dashboard and other hosts (sign-in) bypass it. A browser does not let a waiting version take over while the active worker is still answering a request, so one slow or hanging call made **Reload** do nothing. Takes effect with the update after the one that delivers it. |
| 89 | One team per tournament, also when adding | An admin cannot add somebody who already prepares in the same tournament – another team or another copy of the same one: the server refuses with a message the share sheet shows. Nobody is removed or switched for them, no extra search – the people sort it out. The invite link keeps "Switch / Keep mine" (76). Changing the rights of somebody already in works as before; the demo is exempt. This check and "That's us" run one at a time per user (held in memory, the app runs as one instance), so the same call sent several times makes one copy. A team without players cannot be started. Changes 59 and 77. |
| 90 | Recommended cells | A small ★ badge bottom right (dark green circle, 16 px, white star) instead of the green ring, which disappeared on "+" cells and in the opponent view. The predicted-path corner stays top right; on phones the rating label of such a cell moves up left. |
| 91 | Fixes of the manual test round | Predicted path: the opponent answers the move actually shown, so *Play safe* shows the guaranteed worst case of every pick. Live pairing: never more than one save of a matchup under way, so lists arrive in order; when the server refuses access it stops retrying and shows "No access" (or "Pairing needs an account"), the unsent moves stay on the device. Matrix: loaded again only once no change is waiting. Pairing says how many unrated matchups count as 0. "Already being prepared" names somebody who is still in the copy, an admin first. A member of the inviting team opening the online link is sent to their own side. In the demo the invited team's preparation is connected to the online pairing (opened if nobody was there yet) and gets the result. Sign out forgets the device's "who am I" choices; a guest who picks afterwards and accepts an invite keeps that choice. Missing or null fields of a request are a bad request. Changes 16, 48, 65, 76 and 84. |
| 92 | Two devices in one live pairing | **Whoever saves first wins**, nothing is overwritten silently any more. A stored pairing (`PairingSession`) has a **revision** that grows with every change of its moves: a save, a single step, undo, restart, a roster change that starts it over, a finished online pairing taking it over. A new list of one of our own players does not count; moves still carrying the old id follow the player. The device sends its whole list with the revision it built on; an older one is refused (409 with the stored pairing) unless the stored list is exactly the one sent. The device (`PairingOutbox`, domain) sends one save at a time, each on the revision the last one led to, and repeats a save without an answer as it was before anything newer – so a lost answer is no conflict. After a refusal it sends nothing and the pairing page shows a sheet that cannot be dismissed: both states from the first step in which they differ, **Take new state** (drops the unsaved steps) or **Overwrite with mine** (not offered if the steps do not fit new lists); refused again, it asks again. Offline steps and unsaved ones found on the next visit go the same way. No periodic reloading: a change shows up on saving. The server tries a save once more if another one got in between at the very same moment. Pairing clicks stay local and work offline. Online pairing (65) is unaffected. Changes 16 and 91. |
| 93 | Anonymous online seat | Stays as decided in 87: anybody with the link may claim the seat without signing in, also a guest of the host team on another browser. |
| 94 | Tips on our players | In the pairing board the tip of our own players sits **top right** of the row header, like the percentage on the opponent headers: it may cover the army chip, never the player name (bottom right it hid the names). It shows **only the percentage**; a small ★ only where there is none (*Play safe*, or the best option of a strategy that does not mix). The star badge on recommended cells (90) stays. Changes 15, 15a and 15b. |
| 95 | Who are you, no lock | Opponents on the overview are **never locked**, also without a choice. The **Who are you?** prompt stays on the overview and also appears on the matrix page, below the matrix where one swipes through the opponent lists – for guests and signed-in members alike. Once somebody chose (a player or NPC / Coach) it is gone on all pages; changing stays with the player button in the overview's icon bar. Guests still have to choose before they can rate, signed-in members can rate without. Changes 69, 82 and 85. |
| 96 | Online confirm button | Once the selection is complete the button reads **Confirm** and then every picked player with army icon and name (both attackers), so the last tap before it becomes final shows what it sends; long names go onto a second line. |
| 97 | Online bottom bar | On phones the bar of an online pairing sits at the bottom of the screen also when the content is short, without covering any; on desktop it stays below the content. |
| 98 | Dead online link | A link that was reset, deleted or never existed shows a button besides the message: **Back to overview** when this device has had the own team's side of that pairing, otherwise **To the start page**. No "Try again" there, it would not help. |
| 99 | Join page buttons | Not signed in, **Sign in first** is the primary button over the full width and **Join as {team}** the secondary one below; after signing in one is back on the page and taps **Join as**. Signed in there is only **Join as** (primary). Changes 87. |
| 100 | Leaving icon | **Change team** and **Leave team** share the Tabler icon `door-exit`; the swap arrows looked like the opponent view of the pairing. |
| 101 | Small wording and layout fixes | Share sheet: "**Whoever** opens it joins the team" (the other languages said that already). Profile: "vs {team}" of a practice matrix stays on one line. Practice: the back link looks like the other back links. Browser tab: matrix, pairing and overview are just "ProPair" while nothing is loaded or without access. |
| 102 | Pairing tabs and long lists | Stay as they are: the two controls called "Matrix" in the pairing (U3 of the manual test round) and the attacker lists pushing the recommendation down (U4). |
| 103 | List analysis (PRO idea) | Hybrid, analysis in [list-analysis.md](list-analysis.md): a **deterministic rules engine** in the domain (browser, offline, every reason traceable to numbers), one implementation per game system; **no trained model first** (no results data synced, T9A volume too small, player skill dominates); statistics later only to calibrate weights; an **LLM only narrates** computed findings (on demand, cached), never judges. MVP: T9A, no LLM, list red flags + profile + "Compare units" sheet. Suggested ratings never written into a cell, off by default (13). Results are available from NR (`reports`, verified) but carry no rules version: version derived from the game date vs the `vflam/t9a` tags; a substantially changed unit loses its older results, the engine always uses current numbers. Not built yet; no PRO concept in the code yet. |
| 104 | List analysis: two layers | Layer 1 = normal matchup calculation (rules engine), layer 2 = meta/experience from results (which lists won or lost); computed and stored **separately**. UI switch "Include meta analysis" (off by default) shows layer 2. Both **precomputed**: look up the stored result per (list pair, rules version, layer), compute and store only if missing; the UI never calculates on click. Warm-up of common matchups at the start of a patch is only an idea: do it (or compute asynchronously, results arriving in the UI one by one) once a new patch makes the UI slow or the server struggles. Details in [list-analysis.md](list-analysis.md). |
| 105 | List analysis: scope decisions | Legal questions (CC BY-ND, NR consent) are settled: use everything. **No PRO gating**: the feature is for everyone (no `IEntitlements`). The rules engine must handle unit-profile special rules and attack attributes (Hatred, Fury, Lethal Strike, Poison, Hard Target, Aegis, ...) and wound-roll caps ("can only be wounded on 4+") via a hand-coded **effect table keyed by rule name** (the data has stats as numbers but rules only as prose). "Compare units" takes **several units and heroes per side** (attached or joined heroes give bonuses). Details in [list-analysis.md](list-analysis.md). |
| 106 | List analysis: melee only, first | First version covers **close combat only** (no shooting, no magic phase; focused-shooting damage over 1–2 rounds is a later stage). Compare units simulates one Round of Combat between two groups (units + heroes): Agility order (charge +1), expected wounds per step with casualties removed between steps, ranks, static and casualty-based Combat Score, chance that the loser breaks. Items, mounts and options are in from the start. The **effect table lives in the code** (versioned file embedded in the domain, rolls out with every deploy to all stages, runs in the browser, reviewed in git, tested); the DB only holds the synced rules (prose + hash) and stored results. A hash mismatch marks an effect stale. UI: only in the army list (Compare button top right, checkboxes, then "Choose my side", result in a sheet); "Wounds" not "HP"; frontage is an input with the full rank (by Height) as default, characters displace models by base size (matching/mismatching bases). Details in [list-analysis.md](list-analysis.md). |
| 107 | Melee comparison built | In the rating (Matrix), on the opponent's list only, not in the pairing view: **Compare** (top right of the list) → tick units and characters → **Choose my side** (my own list; who to take is only asked if no player is picked as "me"; tick) → sheet "Melee, one Round of Combat" with who charges (we / they / 2nd round: starts with the survivors of a first round fought with the charge picked before, which stays marked with a dashed border, the loser taken to hold; no charge, no Impact Hits, no Devastating Charge, no First Strike), width per unit (a button "width × ranks" opens a grid of squares in the shape of the base, a tap sets the width and shows ranks and attacks; default a full rank by Height; units with the rule Lance Formation: 3 wide; then three files are a Proper Rank, the Rank Bonus is at most +1 and every part of a model gets two extra ranks), the attacks per Agility Step with the numbers, Combat Score, Break Test chance, and what is not considered. Supporting ranks make at most the Restricted Attacks of a model, taken from its parts that hurt the enemy most. The Combat Score is shown in the terms of the rules (Static / Casualty-based Combat Score); a unit's name opens its profile. The final score stands on top (casualties with decimals), details can be unfolded; no list of unmodelled rules and assumptions in the UI. A Shield gives +1 Arm unless a Two-Handed weapon is used, and Parry with a Hand Weapon. The Break Test is a coloured card above the score table: chance from our view ("we hold" if we lost, "they break" if they lost), modifier and Discipline, and the rules that count (highest Discipline in the unit, Commanding Presence, Steady/Steadfast with the ranks at the end of the round, Bodyguard, Stubborn, Courageous/Battle Fever/Beacon of Courage, Unstable); units of one side count as in range of each other. Losses are not rounded for the attacks (17.6 attacks are possible; a model with several Health Points fights until its last one is gone), Proper Ranks count the rounded number. Only models touching the enemy fight (across its front plus one at each corner). Spear: 1 more AP against Mount/Centauroid; Great Weapon stays at Agility 0 (with Elven Finesse: −1 instead); Lance Formation extra ranks per model with the rule; worked examples in [melee-examples.md](melee-examples.md). Scores less than 0.5 apart are a draw without a Break Test. A Battle Standard Bearer (also Bannerman, Anurarch Destined) gives +1 on its own line of the Static Combat Score. Characters in a unit are assumed to survive: all enemy attacks go into the rank and file; only characters without a unit take damage. Calculated in the browser by `Domain/Melee`, no new server call except that the rules API sends `UnitFacts` (character, model count, base) per list line (rules `Format`/translator `Version` and `ListRulesStore.Shape` raised). No flank/rear; Press of Ranks not modelled (removed next patch). No PRO check (105). Not yet: stored results, meta layer, suggestions (104, 106). |
| 108 | Melee: Crush Attack, buffs in the unit, gaps from real lists | A part that can make a **Crush Attack** (also by Giant Slayer) does so by default: one attack of Strength and AP 10 with Multiple Wounds (D3) in place of its attacks in the front; supporting ranks attack normally. A checkbox at its line in the Agility step switches it off, and the line shows what the other way would cause. **Grind Attack** is calculated. Characters, banners and unit rules **give to others in the unit** from a table in the code (`JoinedEffects`); models with "Attached" join a unit like characters. Rules restricted to a target (Height, Characters, Fly) count only against it, others with a condition not at all. Real examples: [melee-examples-armies.md](melee-examples-armies.md). |
| 109 | Melee: own items, weapon choice, rules of the 2nd round | **Own items** give their model its rules from a second table (`OwnEffects`). A part that may fight with **several weapons** takes the one that takes the most from this enemy (offence only); a Weapon Master chooses anew each round, others keep the first choice. **Spiked Shield** hits back (read as: Armour Save die of 4+ that passes, also after a reroll; only for attacks, not Impact, Stomp or Grind; with the bearer's Str and AP without its weapon, so no weapon enchantment, see 113). **Unholy Appetite** gives Hatred in the next round if its attacks took on average at least half a Health Point. "First Strike (…)" in a list line counts in the first round only. |
| 110 | Melee: Dying Blow, Rage, Afflict | **Dying Blow** casualties are removed only after Agility Step 0. **Rage** adds an attack per Health Point the wounded model has lost. **Afflict** works on all enemy units of the comparison (all taken to be in contact), as long as its bearer lives at the start of the round. Frenzy, Scent of Blood and Banner of Courage have no effect on a Round of Combat (pursuit, charge range, Panic). |
| 111 | Melee: picking the weapon | The default is the weapon whose part takes the most Health Points when the whole round is calculated with it, so strike order counts (replaces the choice by offence only in 109). Where there is a choice, the line of the part has **one button per weapon**, each with the Health Points the part would take and its side would lose (so the Shield of a Hand Weapon shows). Sylvan Blades are Two-Handed like Paired Weapons. A Weapon Master's pick counts for the shown round, others keep one weapon for both. |
| 112 | Melee: review against the rule texts (2026-12) | Checked against the T9A rule texts (vflam/t9a). Fixed: the **Aegis column of the profile** counts (Daemons, KoE, ...); **Armour** at most 6; to-hit modifiers with a limit (Distracting) come after those without, "hits at least on 3+" (Heart-Ripper) last; **Impact Hits and Stomp Attack** use the part's Str and AP without weapons; **Hand-and-a-Half** gives Parry with a Shield; Spiked Shield also after rerolled saves; **Sloth** improves the Aegis only against attacks without Armour Save; Life is Cheap at most Discipline 10; **Bodyguard (X)** and **Commanding Presence (X)** only for the characters or units the bracket names; the Static Combat Score (standards, Battle Standard, Knight Banneret, Banner of Shamut) counts from the round start, so a bearer killed in the round still counts; Tomb Harbinger takes Undying Will; Hypnotic Pendant gives its wearer Parry; Mask of Mindless Violence, Heart-Ripper and Horn of Bragh give all their rules. An option written without its value in a list line ("Devastating Charge") takes the value of the army book; a rule that needs a value and has none is listed as not calculated. Press of Ranks stays out (removed next patch). |
| 113 | Melee: hits caused by rules, answers to the review | Every hit a rule causes in return stands on **its own line in the Agility Step** where it happens ("Opponent: Warrior Knights · Spiked Shield"), so it is visibly calculated, and its losses count like others (also for the other side's score when a unit hits itself): Spiked Shield (bearer's Str and AP without weapon), Sacred Aquila (to-hit 1s of bearer and rank and file hit their own unit, Str 3, AP 0), Diseased and Burning Armour (to-hit 1s against the model hit the attacker), Mirror Scales (the attack with a to-hit 1 hits the attacker), Acid Blood (per Health Point lost after a failed Regeneration Save, Toxic), Fire Rats / Furs on Fire! (per model removed), Rune of Retribution (per Aegis Save of Shield Wall). Nobility gives Aegis (5+, against no Armour Save). Generosity gives Bastard Swords only to rank and file without mount (Knights Forlorn), not to knights on horses. Confirmed as they are: characters in a unit never take hits; less than 0.5 apart is a draw; a Crush Attack has Str 10 also for a part with Toxic Attacks. |
| 114 | Melee: result spread | Below the score a chart shows how likely each difference of the Combat Score is, 11 bars around the most likely one (±5). The **height** is the chance of exactly that result; the **number above** adds up outwards from the peak: the peak and the bars right of it "this result or better", the bars left of it "or worse". Below it Loss / Draw / Win. A tap on a bar says it in words. Always shown, not collapsible. Calculated by rolling the Round of Combat 2000 times with dice (`MeleeSimulation.Spread`, fixed seed, casualties leave per Agility Step as in the average calculation),. Simplified: one die per attack with the chance of the whole chain; the number of hits returned by rules follows the average. Score, Break Test and the weapon picked by default stay based on averages. |
| 115 | Melee: spread calculated on the server and stored | The browser took about 18 s for 2000 rolls, so `POST /api/melee/spread` (open like the list rules) calculates them, about 1 s, and keeps them in the collection `meleeSpreads`. The request is the combat itself (domain type `MeleeCombat`: both sides with units, width, charge, round, Crush Attack, picked weapons); the key is a hash of it plus the build of the domain assembly, so changed lists, rules or engine never hit an old result (old entries stay). The device keeps answers; **without a server** the browser rolls 500 itself. Requests with absurd sizes or dice are refused. The score table (Static and Casualty-based Combat Score) stands above the chart; score and Break Test are still calculated in the browser. |
| 116 | Melee: formation field | A side has **one unit** plus Characters and models standing alone. Characters join the unit and take no damage there; models with *Solitary* or *Towering Presence* (the latter an assumption) stand beside it. A grid button opens a field with the opponent on top: tapping a free square widens a unit, tapping one of its models narrows it, units and heroes are dragged in 5 mm steps. **Contact follows the positions**, corners count: a model that could strike a lone model or rank and file strikes rank and file; only touching the lone model it strikes that; between equal targets the attacks are split as evenly as possible. Without dragging, the narrower side is placed so that most models touch. Maximisation rules are not enforced. Replaces the width picker and the "frontage + 2" estimate. The field ends one square left and right of what stands on it and shows at most 5 ranks, more are only counted. Every unit and Character of both sides carries its own letter, named in a legend above and below the field; whom a model strikes is not shown |
| 117 | Name on New Recruit | Profile: a field **Your name on New Recruit**. It finds the own row in every team (instead of the account name) and has to match the roster name completely; left empty, the account name counts as before (48, including the first-name match). A choice made within a preparation still wins. It changes nothing else: ratings and team mates keep showing the account name. |
| 118 | Single tournaments | Preparation also for single events: one player prepares against all opposing lists (rating, note, list marks), without any pairing. |
| 119 | Melee: several parts in one row | The army books write identical parts of one model as one row with the number in the name ("Wretched One (2)", "Crew (3)"). Each of them makes its own attacks, Crush Attacks and Grind Attacks, and together they use the model's Supporting Attacks. Impact Hits and Stomp Attack stay once per model (rule text). |
| 119 | Singles demo | `/demo-single` works like `/demo`: the tournament ESC 2026 (42 lists as played) under the players' New Recruit names, every player's shared preparation partly rated, reset every Monday together with the team demo. Not linked anywhere. |
| 120 | Singles: opponent page | Arrows beside the rating and swiping lead to the previous/next opponent with a list, in the order of the overview as it was when the visit began. The own list opens with **List** next to Compare. |
| 121 | MMR | New Recruit's **tournament** MMR, shown as "(1699 MMR)" behind the opponent's name above their list, nowhere else. Tournaments and reports do not carry it, so the sync process copies the whole public ranking once a night. Matched by name; unknown names and names used by several accounts show nothing. |
| 122 | Sharing says it edits | Single preparations can be shared like team ones. The share sheet states that everyone invited can edit and calls the link **Edit link**; sheet and invite page leave out "team" for singles. |
| 123 | Found by the New Recruit name | Picking a player ("Who are you?", or creating a singles preparation) stores that name in the profile; "I don't play" and the demos do not. Team tournament without a team of one's own: the team with the name is on top and highlighted, only it offers **Create pairing matrix** (replaces "That's us"/"That's me"), or **Join** if somebody already prepares it (then the usual "ask for the link / Start my own"); **Not you? Show all teams** brings the others back. Nothing is created without a tap. Singles: the preparation is created and opened right away; deleting or leaving it ("Wrong player?") forgets the name, so it does not come back. Only a full match counts. |
| 124 | Saved comparisons | A save icon in the comparison keeps the result at the opponent's unit (their first non-character line, else their first character), one entry per case: we charge, they charge, and the 2nd round after either; the same units and case saved again replace it. Told from the unit it stands at ("If charged by 12× Knights: loses 12–8"), with wounds on both sides, the break chance of whoever lost (theirs or ours; a draw says there is no test) and Steady/Steadfast. Colour from our side: red when we lose, yellow on a draw or while they are Steady/Steadfast; otherwise their break chance, green above 75 %, red below 25 %, yellow between; green when they are wiped out. Tapping opens the calculation again as it was set up (recalculated with today's rules); ✕ removes it. Also in the lists during the pairing and, as the short line, in the PDF. An entry whose lines are gone from either list is not shown. |
| 125 | Reading a saved comparison | Replaces the wording of 124: **Loses/Wins by** the difference (the only bold words) with the scores, then the situation; below, the break chance with the rules of that test, then the wounds as broken hearts, dealt **vs** taken. Everywhere **ours : theirs**, ours blue, theirs red. In the 2nd round the wounds read first + second round. Two lines where there is room, wrapping on phones; one font size. A rule opens its card from the army book; Steady, Steadfast, Solid and Battle Fever, which have none, get a short text of ours. The comparison: each unit reads models before → wounds taken (broken heart) → models left, each attack line shows its wounds with the heart on the left and ends in it (black and grey there, the row already carries the side's colour) instead of the word "unsaved" (which stays only where Multiple Wounds make the two numbers differ); attacks without a hit roll (Impact Hits, Stomps, Spiked Shield and the like) start with **Auto hits** instead of attacks and hits; the own selection stays behind the result: **‹** or a tap beside it goes back there, **✕** leaves the comparison for the opponent's list (**To the list** does the same from the selection), and the leading score has no grey box. |
| 126 | Prediction accuracy: result level | A played game's own tournament points (of 20) are put into the rating scale: default scale ≥14 +, ≥12 0/+, ≥9 0, ≥7 0/−, else −; other scales get equal bands. Until the NR report shape is verified the VP share stands in for the 20 points (see Open points). |
| 127 | Prediction accuracy: metric | Per game accuracy = 1 − \|predicted − actual\| / score range; shown 0–100. Also exact %, within-one %, bias (4 × mean error, positive = optimist) and a baseline (always saying the neutral level) so "better than saying 0" is visible. Ranking needs 5 games, fewer are faded. |
| 128 | Prediction accuracy: attribution | A game counts for the author of the rating standing at the end of the game's UTC day, so corrections after the game do not count. Authors are matched to profiles by display name. Games nobody rated are shown as a count, not scored. |
| 129 | Global accuracy rating | (100·Σaccuracy + 10·70) / (n + 10): pulled to 70 while games are few, so a singles player with 3 games per tournament accumulates. Confidence Provisional / Growing / Established by game count. Shown on the profile with per tournament bars (T team, S singles). |
| 130 | Results source | Results are fetched from New Recruit by a daily job (05:00, `sync-results`; also `POST /sync/results[/{externalId}]`), refetched daily for 7 days after the end, up to 90 days back, demos skipped. Stored in `GameResults`. Route `/accuracy/{tour}/{team}` (tabs Ranking / Cloud / Games, author filter via `?author=`), API `GET api/preparations/{t}/{team}/accuracy` and `GET api/me/accuracy`. |
| 131 | Practice levels and sizes | The random practice matrix (62) has a **size** (3, 5 or 8 players per team) and a **level** (easy, medium, hard), chosen independently on the practice page; every change starts a new game. The level sets the shares of the five ratings (`PracticeMatrix`): easy + 25 / 0/+ 30 / 0 25 / 0/- 13 / - 7 %, medium (as before) 13 / 25 / 32 / 20 / 10 %, hard 10 / 18 / 24 / 25 / 23 %. Every level keeps green, middle and bad matchups, and never more than half bad (hard: 48 %), as a matrix that is mostly red is unrealistic and hard to pair. Matrices of the user's teams are unchanged. The size and level are sent with the request (`Players`, `Level`) and are not recorded with the pairing. |
| 132 | Warhammer 40k | Second game system, **from New Recruit only** (11th Edition = 827374861; 10th ignored). 28 factions, no icons. Sync, MMR (daily, one ranking per system) and army detection per game system; the tournament keeps its system (36). Army from the list header, else typical units (checked on 2,000 real lists); 40k lists are not cut like T9A lists. Opponent header shows the **Force Disposition** if the list names one. **Rating scale stays the T9A one** (team scales later). T9A only for now: army rules, melee comparison (button hidden), result import for the prediction accuracy. Start page: filter by game system. No manual list entry. Practice and quiz stay T9A. |
| 133 | Saved comparison wording | The saved comparison names the opponent in the outcome and the break: "Opponent loses by 2.6", "Opponent wins by 2.6", "Opponent breaks 84%"; "We break …" when we lose. The break chance of every loser unit is kept with the entry ("Knights 72%, Duke 42%" when there are two or more tested units), so the app and the PDF show the same numbers. The total stays the chance that at least one unit breaks. Entries saved before this carry no unit numbers and show the total only. |

## Open points

- Prediction accuracy: **verify the New Recruit `reports` fields** (`explore-call <folder> reports '{"id_tournament":"…"}'`) and fix `ReportsTranslator` (shape assumed, untested).
- Prediction accuracy: use the 20 tournament points instead of the VP share once the report has them.
- Prediction accuracy: ask New Recruit for consent to bulk-fetch results.
- Prediction accuracy: demo results for `/demo`; crediting all contributors of a rating instead of the last author; matching authors by id instead of display name.

- Check the fixes and decisions of the manual test round on the test stage: [test-results.md](test-results.md)
  (plan: [test-plan.md](test-plan.md)).
- The back link of the captain quiz admin page ("‹ Profile") still looks unlike the other back links.
- French rules names (73): ask the owner of the rules repository (`vflam`) to publish the French translation there
  instead of reading it from the New Recruit website. The user checks the translation first.
- Later: further game systems (36), live sync with SignalR.

### Single tournaments (118)

- Profile, "switch team" on the invite page and the sign-in hints still say "team".

### List analysis

- Decide the questions in [list-analysis.md](list-analysis.md#open-questions-for-the-product-owner) (first promise, PRO split, results data from New Recruit, opt-in use of team matrices, LLM provider, second game system, rule review per patch).
- Results import from NR `reports` (needs NR's consent); what is a "substantial" unit change; what is NR system id 6.
- Legal: T9A is CC BY-ND 4.0 – ask whether LLM-paraphrased rule text shown to users counts as an adaptation.
- PRO gating of browser code is soft; only server work (narration) can be locked.

### Warhammer 40k

- New Recruit has next to no 40k team events (Dec 2026: one real one, "Serment 2026"). Most are on Best Coast Pairings (BCP, used by the WTC), others on Tabletop Herald, TourneyKeeper, T3.
- BCP [terms](https://www.bestcoastpairings.com/eula) forbid robots and copying without written permission: ask before any import; no public API found.
- The [WTC 2026 event pack](https://wtc-belgium.com/wp-content/uploads/2026/06/2026-WTC40K-11th-edition-Event-Pack-v1.1.pdf) (p. 18, "AI assisted pairings") forbids algorithms/apps using AI methods that propose pairing strategies; open whether our solver counts (ask the WTC, else an off switch per tournament).
- Later: army rules and melee comparison per game system (last), battle points (0-20) scale with round win thresholds (teams set their own scale), names per platform once there is a second source, faction icons.

### After data collection

The user collects the data and then hands it over.

- Captain quiz: analyse the export (70).
- Practice pairings: analyse the export (83).
- Practice levels (131): adjust what counts as good, middling and bad in the shares of easy / medium / hard once real
  matrices are checked.
- Practice matrices: check with real matrices whether teams rate their own side positive in sum, and how both teams'
  views of the same games differ; then calibrate the random matrices (62) and the computer opponent (today he sees the
  negation with noise, so he rates himself as much worse as we rate ourselves better).
- Melee: rules of ETC lists that are not calculated yet are listed under "Not calculated" at each model; the most
  frequent in melee are Daeb Warfare, Brood Rivalry (+1 attack while another friendly unit fights) and Ashes to Ashes.


## Open questions

- Idea "Safeguard": opponent sees our move, maximise worst case (`PessimisticSolver`). Dropped for now – too pessimistic for hidden moves.
