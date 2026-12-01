# ProPair – Site concept

Pages, navigation and flows for the whole site incl. landing page, optional login and several game systems. Built as described, with the differences listed in `design.md` (decisions 40–54). Not built: several game systems (#36), the tournament-day features with New Recruit round pairings (#34). Dropped: e-mail invites (#39), notifications, personal stats.

**Access and sharing changed (decision 77):** account for "That's us", managing and pairing; one invite link per preparation; guests rate and export. Where this page speaks of edit and read links or of working without a login, decision 77 counts.

## Problems today

- No landing page: a new visitor sees a tournament list without knowing what the tool does.
- The edit link is the only key. Lost link = lost preparation.
- "Who am I" has to be picked per team and device.
- Returning users search their tournament again on every visit.
- Moving between opponents / matrix / pairing always goes back to the overview.
- Game system is hard-wired (header "T9A Pairing", list "from New Recruit (The 9th Age)").

## Core ideas

1. **Entry via tournaments.** The start page is a tournament search. Tournament page → "That's us" on a team → you are in.
2. **Start page grows with you.** Once you have teams, a to-do list sits above the search: what is still missing, one tap to the next action. One tournament can be pinned; default is the most urgent one.
3. **Login is optional.** Everything works without login (links as today). Login adds comfort, so people want it. Only admin needs a login.
4. **Access via link or login.** "That's us" always makes your own copy; to work in a team mate's copy you need its link or a login with access (decision 76).
5. **Game system is a property of the tournament,** not of the team or the user. Search has an optional system filter; everything personal (start page, to-dos) needs none.
6. **Short paths on the tournament day:** switch opponent and Matrix ↔ Pairing directly in the header.

## Login

- Existing identity provider (OIDC, already has Google, Discord, …). ProPair only stores the subject id and display name.
- **Without login:** search, tournament pages, "That's us", rating, pairing – everything as today via edit/read link. The device remembers recently opened preparations and "who am I".
- **With login, additionally:**
  - My teams in the profile, on every device.
  - To-do list and pinned tournament on the start page.
  - Linked once to your player → no "who am I" picking, real name as author.
- Admin (sync, dashboard): login + admin role only.
- Nudge without pressure: small hints where login would help ("Sign in to see your to-dos on every device"), never a wall.

## Model changes

| Term | Change |
|------|--------|
| User | New, optional. OIDC subject, display name. |
| My teams | User → list of (tournament, participant) the user claimed. Several users per team, no owner. |
| Player link | User ↔ roster player per preparation ("that's me"). Auto-match via NR player name, otherwise one tap. Replaces `WhoAmI` for logged-in users; without login `WhoAmI` stays. |
| Team | Stays the lasting team across tournaments (name match as today). Not bound to a game system. |
| Tournament | Global, carries `GameSystemId`. Preparations per team. |
| Pinned tournament | Per user, optional. |
| Share | Per preparation: **share links** (own token each, edit or read, who created it, revocable) and **members** (user + edit/read). Replaces the two fixed tokens. |

## Site map

```
/                                   Start: to-dos (if any) + tournament search
/tournaments/{tour}                 Tournament page: teams, armies → "That's us"
/tournaments/{tour}/{team}          Preparation overview (opponents, progress)
/tournaments/{tour}/{team}/{opp}             Matrix
/tournaments/{tour}/{team}/{opp}/pairing     Pairing
/tournaments/{tour}/{team}/{opp}/pairing/lists
/demo                               Demo tournament, pick any team (not linked, only via known link)
/me                                 Profile: my teams, player links, logout
/login                              → identity provider
/admin                              Sync, dashboard (login + role)
```

- Speaking URLs without ids: `/tournaments/etc-2027/germany/austria/pairing`. Slugs: tournament = name + year (suffix on collision), team and opponent unique within the tournament. Renamed → old slug redirects.
- **Access:** start, tournament page and `/demo` are public. Preparation, matrix, pairing and lists need **either** a token in the query (`?k=7kx2m9qpwd`) **or** a login that is a member of this preparation.
- Token: 10 chars, lower case Crockford base32 (no i/l/o/u) = 50 bits. Separate edit and read tokens of the same form.
- Without login: the device remembers the token per preparation; internal links keep `?k=` so a copied address works. Share = a share link with `?k=`.
- With login: opening a link with `?k=` while signed in makes you a member (edit or read, as the token). Members open the plain URL, on every device.
- No access: page "You need the team's link or a sign-in with access" + sign in button.
- No game system in the URL.

## Navigation

- **Top bar:** back arrow + context title; logo + login/avatar on the start page.
- No bottom tab bar: few destinations (start, profile), the start page is the hub.
- Inside a tournament the header holds the **opponent switcher** (name is a dropdown) and a segmented control `Matrix | Pairing`.

## Pages

### Start `/`

Top to bottom; blocks only appear when they have content.

1. **Pinned / next tournament** (if you have teams). Default: the most urgent one (soonest with open to-dos). Pin icon to fix another one.
   - Name, date ("in 12 days"), team, progress of the team and mine.
   - Button for the next action: *Continue rating → Austria* · tournament day: *Pairing vs Austria* – *future PBI*, needs NR round pairings. Until then on the tournament day: *Open tournament* → pick the opponent there.
2. **To-dos** across all my teams, sorted by urgency:
   - "ETC: 3 opponents not rated by you"
   - "Swiss Masters: new list for Poland – check rating"
   - "GT Bremen: lists not visible yet" (info, no action)
   - "Pick who you are" (without player link)
3. **Tournament search**: search field, system filter as chips (optional, remembered per device; default = systems of my teams, or all), upcoming soonest first, past collapsed.
4. Without teams (first visit): short hero above the search – one sentence what ProPair does, 3 steps (import → rate together → pair live). Disappears once you have a team.
5. Without login + with teams on this device: "Recently opened" instead of to-dos, plus hint *Sign in to see your to-dos everywhere*.

```
┌──────────────────────────────────┐
│ ProPair                    (S)   │
├──────────────────────────────────┤
│ 📌 ETC 2027 · in 12 days         │
│ Germany · Team ▓▓▓▓▓░ 71 %       │
│           You  ▓▓░░░░ 18/64      │
│ [ Continue rating → Austria ]    │
├──────────────────────────────────┤
│ To do                            │
│ • ETC: 3 opponents unrated       │
│ • Swiss M.: new list Poland      │
├──────────────────────────────────┤
│ 🔍 Search tournament             │
│ (T9A) (40k) (all)                │
│ Swiss Masters  Mar 3   T9A  12T  │
│ GT Bremen      Apr 12  40k   8T  │
└──────────────────────────────────┘
```

First visit:

```
┌──────────────────────────────────┐
│ ProPair                 Sign in  │
├──────────────────────────────────┤
│ Your team's pairing matrix –     │
│ prepared together, played at     │
│ the table.                       │
├──────────────────────────────────┤
│ 🔍 Find your tournament          │
│ (T9A) (40k) (all)                │
│ …                                │
├──────────────────────────────────┤
│ ① Import ② Rate ③ Pair · FAQ     │
└──────────────────────────────────┘
```

### Tournament page `/tournaments/{tour}`

- Header: name, date, place, system badge, `8 v 8`, NR sync status.
- **Search field** above the teams (filters as you type, team and player names) – no long scrolling on the phone.
- Teams with armies and roster warnings (as today's team choice).
- Per team: **That's us** → your own copy, you get the edit link (and membership when signed in). Somebody already at it → hint with name and last activity, "ask for the team link" or **Start my own**. Teams I have access to on top, button *Open*. One team per tournament (decision 76).
- Army distribution of the tournament (meta overview) – useful for everyone.

### Preparation overview `/tournaments/{tour}/{team}`

Today's preparation page, plus (actions in the ☰ menu and progress bars: design.md, decision 82):

- **Tournament day (future PBI):** opponent of the current round (from the NR round pairings) pinned on top → Pairing / Matrix, with a button *Update from New Recruit*. Not built for now; in the mockup the button is only a code comment.
- No manual "set next opponent": if the sync has no pairing yet, you simply tap the opponent in the list.
- Opponents: **search field** on top (always), then not finished (by me) first, progress team + mine.
- "Our team": roster, me highlighted, change link.
- **Share** button (every member with edit rights) opens a sheet with two tabs, **People** first and preselected:
  - **People:** search users registered on ProPair by display name (min. 3 characters, shows name + avatar only, never e-mail) → pick *Edit* or *Read* → they see the preparation on their start page.
  - **Link:** pick *Edit* or *Read* → a new token just for this link → copy / system share sheet. Optional label ("Team chat", "Coach").
- Below: **Who has access** – members (with level) and active links (label, level, created by). Remove a member / revoke a link = its token stops working at once.
- The original creator cannot be removed by others; nobody can remove themselves as the last edit member.

### Matrix / Pairing

Content as today. Header:

```
┌──────────────────────────────────┐
│ ←  Austria ▾        [Matrix|Pair]│
├──────────────────────────────────┤
│        matrix 8×8                │
```

- `Austria ▾` opens the opponent list of this tournament (with progress) → switch without going back.
- Segmented control stays on the same opponent.

### Profile `/me`

- Display name, my teams (tournament + team, remove), player links, logout.

### Demo `/demo`

- Leads to the demo tournament ETC 2026; each team has one preparation shared by all visitors, everybody is admin (matrix, pairing, sharing, PDF export), reset weekly or on demand (design.md, decision 84). Banner: "Demo – search your tournament to start".
- Not linked from any page; only reachable if you know the link.

## Flows

**First visit:** start → search tournament → tournament page → *That's us* → (optional login) → pick who I am → rate. Share the edit link in the team chat.

**Team mate via link:** edit link → preparation → pick who I am (auto with login) → rate. With login the team lands in the profile.

**Team mate without link:** search tournament → *That's us* → "already being prepared, ask for the team link" → gets the link in the team chat (or starts their own copy).

**Returning user:** start → pinned/next tournament → next action. No search.

**Tournament day:** start → tournament → tap Spain → Pairing. Future PBI: NR pairs the round → sync picks it up (more often on tournament days, or via *Update from New Recruit*) → start → *Pairing vs Spain*. Offline as today (PWA).

## Several game systems

- System is a property of the tournament (and its armies, team size range, pairing rules, default scale).
- Search: optional chips; default = systems of my teams, otherwise all. No filter anywhere else.
- Badge (T9A, 40k, …) on tournament cards and in the to-do list.
- Header tag "T9A Pairing" goes away.

## Open questions

- Does the NR API deliver round pairings for team tournaments? (needed for the pinned opponent)
- Sync interval on tournament days (e.g. every 5 min from start to end date).
