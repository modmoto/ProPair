# ProPair – Site concept (proposal)

Pages, navigation and flows for the whole site incl. landing page, user accounts and several game systems. Status: **proposal**, not decided. Decisions go to `design.md` once agreed.

## Problems today

- Entry is a global tournament list: search the tournament → pick "your" team → you land in a preparation. Every visit starts with searching.
- The edit link is the only key. Lost link = lost preparation. Anyone can open any team.
- "Who am I" has to be picked per team and device.
- No landing page: a new visitor sees a list of foreign tournaments without knowing what the tool does.
- Moving between opponents / matrix / pairing always goes back to the overview.
- Game system is hard-wired (header "T9A Pairing", list "from New Recruit (The 9th Age)").

## Core ideas

1. **Team first, not tournament first.** You belong to teams; your teams play tournaments. Searching is only needed once, when a tournament is added to a team – and often not even then (auto-suggest).
2. **The team carries the game system.** A team plays exactly one system (a club with 40k and T9A = two teams). Everything below the team (tournaments, armies, scale, pairing rules) is scoped automatically → no filter anywhere in the daily flow.
3. **"What's next" instead of lists.** The start page shows the next tournament and the next action (rate, pair).
4. **Short paths on the tournament day:** switch opponent and Matrix ↔ Pairing directly in the header, without going back.
5. **Links keep working without login** for reading (coaches, spectators). Editing needs a login.

## Model changes

| Term | Change |
|------|--------|
| User | New. Login via Discord / Google (wargaming community lives on Discord). Display name = author of ratings. |
| Team | Gets `GameSystemId`, members (User + role), its own name independent of NR. |
| Membership | User × Team, role `Captain` or `Member`. Captain: invite, scale, add tournaments, settings. Member: rate, notes, pairing. |
| Participant link | Preparation stays team × tournament; additionally the team member is linked to a roster player ("that's me"). Auto-match via NR player name, otherwise one tap. Replaces `WhoAmI` (decision 24). |
| Tournament | Global (synced from NR, all teams share it). Preparations are private per team. → answers the open question. |
| GameSystem | Already master data. Adds: NR filter for sync, pairing rule default, colour/icon. |

## Site map

```
Public
  /                         Landing (logged out) · Dashboard (logged in)
  /demo                     Demo matrix straight away, no import step
  /tournaments              Browse upcoming tournaments
  /tournaments/{slug}       Public tournament page (teams, armies, meta)
  /login                    Discord / Google
  /join/{code}              Team invite → login → member
  /view/{readToken}         Read-only preparation (no login)

Logged in
  /                         Dashboard
  /teams/new                Create team (name, system)
  /teams/{team}             Team: tournaments, members, settings
  /teams/{team}/{tour}                 Tournament overview (today: preparation)
  /teams/{team}/{tour}/{opp}           Matrix
  /teams/{team}/{tour}/{opp}/pairing   Pairing
  /teams/{team}/{tour}/{opp}/pairing/lists
  /me                       Profile
```

- Slugs instead of GUIDs/tokens (`/teams/germany/etc-2027/austria`). Team slug unique, tournament slug from name + year, opponent slug from participant name.
- No system in the URL: the team defines it. Only `/tournaments` spans several systems.
- Old token links (`/preparation/{token}`) redirect: edit token → `/join` flow, read token → `/view`.

## Navigation

- **Top bar** everywhere: back arrow + context title. Logo only on top level pages.
- **Bottom tab bar** (phone) only on top level pages: `Home · Tournaments · Teams · Me`. Hidden on matrix and pairing (height goes to the matrix).
- Desktop (≥ 768px): the tabs move into the top bar.
- Inside a tournament the header holds the **opponent switcher** (name is a dropdown) and a segmented control `Matrix | Pairing`.

## Pages

### Landing `/` (logged out)

Goal: understand in 10 s, try it in 30 s.

- Hero: one sentence ("Your team's pairing matrix – prepared together, played at the table on your phone"), phone screenshot of the matrix. CTAs: **Try the demo** (primary, no login) · Sign in.
- 3 steps with small pictures: Import from New Recruit → rate together → live pairing with recommendations.
- Feature blocks (short): works offline, recommendations can be switched off, list marks & notes, read-only link for coaches.
- Supported systems: T9A (live), others "coming" – greyed logos.
- Upcoming tournaments (3–5 cards) → `/tournaments`. Shows the data is live.
- FAQ: free? who sees our matrix? (only your team) · offline? · which systems?
- Footer: GitHub, contact, imprint.

```
┌──────────────────────────────────┐
│ ProPair                 Sign in  │
├──────────────────────────────────┤
│ Your team's pairing matrix.      │
│ Prepared together, played at     │
│ the table.                       │
│ [ Try the demo ]                 │
│  ┌────────────┐                  │
│  │ ▦▦▦▦ phone │                  │
│  └────────────┘                  │
│ ① Import  ② Rate  ③ Pair         │
│ …                                │
└──────────────────────────────────┘
```

### Dashboard `/` (logged in)

- **Next up** card: nearest tournament of all my teams – name, date (“in 12 days”), team, rating progress of the team **and mine** ("you: 18/64"). Button depends on the phase:
  - before: *Continue rating* → first opponent with my unrated cells
  - tournament day: *Pairing vs {opponent}* (if the next opponent is set)
- My tournaments: upcoming (with team + system badge), past collapsed.
- My teams (small list), "Create team".
- Empty state (new user): *Create a team* · *Got an invite link? Open it* · *Try the demo*.

```
┌──────────────────────────────────┐
│ Home                             │
├──────────────────────────────────┤
│ NEXT UP · in 12 days             │
│ ETC 2027 · Team Germany   T9A    │
│ Team ▓▓▓▓▓▓░░ 71 %               │
│ You  ▓▓▓░░░░░ 18/64              │
│ [ Continue rating → Austria ]    │
├──────────────────────────────────┤
│ My tournaments                   │
│ Swiss Masters   Mar 3   T9A  40% │
│ GT Bremen       Apr 12  40k   0% │
├──────────────────────────────────┤
│ Home  Tournaments  Teams  Me     │
└──────────────────────────────────┘
```

### Team `/teams/{team}`

- Header: name, system badge, members count.
- Tabs: **Tournaments** · **Members** · **Settings** (captain).
- Tournaments: upcoming/past. "Add tournament": a sheet with
  - **Suggestions**: NR tournaments of the team's system where a participant matches the team name or members' player names ("Found you in 2 tournaments").
  - Search below, already scoped to the system.
  - Pick which participant is us (pre-selected when matched).
- Members: list with role and linked NR name; invite link (copy / share sheet), revoke.
- Settings: default rating scale, rename, leave/delete team.

### Tournament overview `/teams/{team}/{tour}`

Replaces today's preparation page.

- Header: tournament name, date, place, `8 v 8`, NR sync status.
- **Next opponent** pinned on top (captain sets it on the tournament day; later from NR round pairings) → direct buttons Matrix / Pairing.
- Opponents: cards with armies and progress (team + mine). Sorting: not finished first, then alphabetical. Search field from 10 opponents.
- Section "Our team": roster with armies, me highlighted, "That's not me" to change the link.
- Share: read-only link (coaches, spectators). The edit link goes away – members are invited to the team.

```
┌──────────────────────────────────┐
│ ← Team Germany                   │
│ ETC 2027 · Jul 20–23 · 8v8       │
├──────────────────────────────────┤
│ NEXT · Round 3                   │
│ Austria  UD VC DL SE …           │
│ [ Matrix ]  [ Pairing ]          │
├──────────────────────────────────┤
│ Opponents          🔍            │
│ Poland   ▓▓▓▓░░  you 4/8         │
│ Spain    ▓▓░░░░  you 0/8         │
│ Italy    ▓▓▓▓▓▓  done ✓          │
├──────────────────────────────────┤
│ Our team · Share read-only link  │
└──────────────────────────────────┘
```

### Matrix / Pairing

Content as today (`design.md`). Only the frame changes:

```
┌──────────────────────────────────┐
│ ←  Austria ▾        [Matrix|Pair]│
├──────────────────────────────────┤
│        matrix 8×8                │
```

- `Austria ▾` opens the opponent list of this tournament (with progress) → switch without going back.
- Segmented control switches matrix ↔ pairing; it stays on the same opponent.
- Back arrow → tournament overview.

### Browse `/tournaments`

- Upcoming tournaments, soonest first, search on top.
- Grouped by system. Logged in: the systems of my teams come first and are expanded, others collapsed – no filter dialog. Logged out: all systems.
- Card: name, date, place, format, number of teams, "your team plays" badge.

### Public tournament page `/tournaments/{slug}`

- Teams with rosters and armies (as today on the team choice page).
- Army distribution of the tournament (meta overview) – useful without login.
- CTA logged in: *Prepare with {team}* (only teams of the same system), otherwise *Sign in to prepare*.

### Profile `/me`

- Display name (author name), linked NR player name(s), login providers, logout, delete account.
- Settings per device (recommendations, notes visible) stay in the browser.

### Demo `/demo`

- Opens a demo matrix straight away (local, no account, nothing saved). Banner: "Demo – sign in to prepare your own team".

## Flows

**New user (captain)**
Landing → Demo (optional) → Sign in → Create team (name, system) → Add tournament (suggestion) → pick participant → share invite link in the team chat → rate.

**Team member**
Invite link in chat → sign in → member → lands on the team's next tournament → "That's me" confirmed (auto-matched) → continue rating.

**Tournament day**
Open app → Dashboard *Pairing vs Austria* → pairing. Or: tournament overview → next opponent. Offline as today (PWA).

**Coach / spectator**
Read-only link → `/view/{token}` → overview and matrices without login.

## Several game systems

- System = attribute of the team. Daily flow never asks for it.
- Visible as a small badge (colour + abbreviation: T9A, 40k, AoS) on tournament and team cards – only where teams of different systems appear together (dashboard, browse).
- Per system as master data: armies, NR sync filter, team size range, default pairing rules, default scale.
- Landing and browse are the only places that list all systems.
- Header tag "T9A Pairing" goes away; ProPair is system-neutral.

## Migration from today

1. Login + teams with members; preparations get assigned to their team.
2. Edit token links → "Claim this team" (first one becomes captain), afterwards join flow. Read token stays as `/view`.
3. `WhoAmI` → link user ↔ roster player.
4. New URLs with redirects from the old ones.
5. Landing + dashboard; global tournament list moves to `/tournaments`.

## Open questions

- Login providers: Discord + Google enough? Email magic link?
- Can a user be member of several teams of the same system (national team + club)? → yes, the dashboard shows all.
- Who may pin the next opponent – captain only or every member?
- NR round pairings available on the tournament day? Then the next opponent sets itself.
- Teams not on NR (private training, leagues): manual tournament?
