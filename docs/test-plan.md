# Test plan: access, claiming, invites, pairing

Manual test round on the test stage (`test.propair.modmoto.dev`), compared with the automated tests.
Status: **run on 1 Dec 2026**, see [test-results.md](test-results.md).

## Setup

| Who | Meaning |
|-----|---------|
| **A**, **B** | Two signed-in test accounts |
| **X** | Anonymous browser (no account) |

- Tournaments: `demo-trio-2026` (3v3) and `demo-dtm-2026` (5v5), to be imported once (admins only), and the open
  demo ETC 2026 (8v8, everybody is admin).
- Three separate browser contexts at once (online pairing needs two live sides).
- Viewport 375px, spot checks on desktop.

Column **Auto** (today): ✅ domain or flow test · ◐ partly · ✗ none. There are no tests for the REST layer or the web
app, so ✅ means "the rule is tested", not "the screen is".

## S – Sign-in and session

| ID | Case | Expected | Auto |
|----|------|----------|------|
| S1 | A signs in, reloads, opens a new tab | Stays signed in, own teams on the start page | ✗ |
| S2 | A signs out, B signs in on the same browser | Nothing of A visible: teams, recently opened, cached pairing, online seat noted | ✗ |
| S3 | X on start page, search, visits a team as guest | "Recently opened" with sign-in hint | ✗ |
| S4 | X taps "Accept invite" | Sign-in, back, invite accepted without a second tap | ✗ |

## C – Claiming a team ("That's us")

| ID | Case | Expected | Auto |
|----|------|----------|------|
| C1 | X taps "That's us" | Sign-in first; the API refuses anonymous calls | ✗ |
| C2 | A claims team 1 | A is admin, "You are now …" once, no invite link yet | ✅ |
| C3 | A opens the tournament again | Straight into the own team | ✅ |
| C4 | A claims a second team (API) | Refused: one team per tournament | ✅ |
| C5 | B claims team 1: Cancel, then "Start my own" | Hint with name and time; own copy, sees nothing of A | ✅ |
| C6 | A claims a team in a second tournament | Works | ✗ |
| C7 | Two claims at the same moment (same account) | Only one copy | ✗ |
| C8 | Team without players | Button off; API behaviour to be checked | ✗ |
| C9 | A (alone) "Change team", claims another | Copy deleted, nothing stale on the device | ◐ |
| C10 | A with member B: delete (asks again) / sole admin tries to leave | B loses it / leaving refused | ✅ |

## I – Invite link, guests, joining

| ID | Case | Expected | Auto |
|----|------|----------|------|
| I1 | A creates the link, copies, changes validity | Link and end date shown | ✅ |
| I2 | X opens the link, "Continue as guest" | Inviter and team named; overview as guest; page again on next click | ◐ |
| I3 | Guest: who am I (incl. NPC / Coach), rating, note, list mark, PDF | Saved; A sees it with the guest's player name | ◐ |
| I4 | Guest tries pairing, online, practice | "Needs an account"; API 403 | ◐ |
| I5 | Guest and plain member try Share, delete, people search | No buttons; API 403 | ✅ |
| I6 | Guest accepts via the banner, signs in as B | Member; no `?k=` any more | ◐ |
| I7 | B signed in opens the link | Not joined by opening; no guest choice | ✅ |
| I8 | Member opens the link | Straight into the team | ◐ |
| I9 | A resets the link while X has a page open | Old link dead, X told so; members stay | ◐ |
| I10 | Expired or unknown link | "Does not work any more" (expiry: automated only) | ✅ |
| I11 | B (untouched own copy) accepts A's link | Own copy deleted silently | ✅ |
| I12 | B (own copy with ratings) accepts: Keep mine / Switch | Asked; both ways correct | ◐ |
| I13 | B is the only admin of a copy with others | Accept blocked with explanation | ✅ |
| I14 | After switching: B's device | No old link, overview or offline pairing | ✗ |

## M – Members

| ID | Case | Expected | Auto |
|----|------|----------|------|
| M1 | A searches B (3 letters), adds | B has the team without a link | ✅ |
| M2 | A adds B who already prepares another team there | To be decided: refuse or switch (one team per tournament) | ✗ |
| M3 | Make admin, remove admin, last admin | All admins equal, one stays | ✅ |
| M4 | A removes B while B has matrix / pairing open, also with unsent moves | B loses access cleanly | ◐ |
| M5 | B leaves; A removes with "reset link" | Gone; old link dead | ◐ |
| M6 | Profile: pin tournament, remove team | As described | ✅ |

## P – Live pairing

| ID | Case | Expected | Auto |
|----|------|----------|------|
| P1 | Full 3v3 and 5v5 | Steps enter themselves; matchups and score right | ✅ |
| P2 | Full 8v8 (demo) incl. final round with 4 | Refused and last two paired | ✅ |
| P3 | Forbidden taps (crossing cell, defender as attacker, dimmed) | Nothing happens | ◐ |
| P4 | Undo: unsaved tap, each step back to the start, after the end | One step each | ◐ |
| P5 | Tap a saved defender in the attacker step | Defender step reopens, other pick kept | ✗ |
| P6 | Reload, close and reopen mid pairing | Same state | ✗ |
| P7 | Offline: play, undo, reload (PWA), back online | "Not saved yet" → "Saved", server matches | ✗ |
| P8 | Fast taps on a slow network | Server ends with the last state | ✗ |
| P9 | A and B of one team pair on two devices | The first save wins; the other device is asked (take the new state or overwrite) | ◐ |
| P10 | Matrix complete / incomplete; eye, 3 modes, lists, opponent view, full matrix, switch opponent | Correct and fast, mode remembered | ◐ |
| P11 | Change ratings, reopen pairing | Recommendations follow the new matrix | ✗ |

## O – Online pairing (host = team 1, guest = team 2)

| ID | Case | Expected | Auto |
|----|------|----------|------|
| O1 | A opens "Online", leaves and returns; share flyout | Same link; "Waiting" | ✅ |
| O2 | X opens the link | "Join as …"; opening claims nothing | ✅ |
| O3 | X joins | Host sees "Joined", "Link claimed (not signed in)" | ✅ |
| O4 | B joins signed in | Host sees B's name | ✅ |
| O5 | Third browser opens a claimed link | Refused, "ask for a new link" | ✅ |
| O6 | B on a second browser | Gets in | ✅ |
| O7 | Claim anonymously, then sign in | Name appears; account works elsewhere | ✅ |
| O8 | Sign out (or switch account) on the claimed browser | Seat stays with the browser | ✗ |
| O9 | A, and a second member of the host team, open the own link | "Your own link", no join offer | ◐ |
| O10 | Host-team guest (invite link) opens the online link | Cannot take the seat | ✗ |
| O11 | Guest without own matrix | Players only, lists, sign-in offer; no ratings in any response | ✗ |
| O12 | Guest as member of team 2 | Board with ratings and recommendations | ◐ |
| O13 | Guest signs in from the simple view | Same page, own board | ✗ |
| O14 | Guest holding team 2's invite link | Board; result reaches that copy | ✅ |
| O15 | Select, change, Confirm | Opponent's pick in no response before both confirmed | ◐ |
| O16 | Change after confirm; confirm sent twice | Refused / harmless | ✅ |
| O17 | Both confirm at the same moment | Step revealed once | ✗ |
| O18 | Full 3v3, 5v5, 8v8 | Both sides see the same games, final board | ✅ |
| O19 | Afterwards each team opens "Pairing" | Result there, mirrored correctly | ✅ |
| O20 | Guest signs in only after the end | Result still arrives | ✗ |
| O21 | A live pairing was already running | Replaced by the online result | ✗ |
| O22 | One side closes the page, comes back | "Lost" after 8 s, then "Joined" | ◐ |
| O23 | Reload both sides mid step | Confirmed pick still locked | ✗ |
| O24 | Confirm while offline | "Not sent", retry works | ✗ |
| O25 | "Recreate link" mid pairing | Old guest out, steps stay, new guest continues | ◐ |
| O26 | Recreate while a guest sits on the join page | Clear message | ✗ |
| O27 | Both teams create their own link for the same matchup | The joined one wins on the joining device | ✗ |
| O28 | Host deletes the preparation mid pairing | Guest told so | ✗ |
| O29 | Switch opponent on the online view | Right pairing per opponent | ✗ |

## D – Demo, practice, API

| ID | Case | Expected | Auto |
|----|------|----------|------|
| D1 | X in the demo: pick team, rate, pair, share | Everything works without account | ◐ |
| D2 | Online pairing between two demo teams, both anonymous | Works, result in both teams | ✗ |
| D3 | Reset demo | Fresh state, same addresses | ✅ |
| Q1 | Practice: random and own matrix, result, replay with hints | Completes; anonymous refused | ✅ |
| X1 | Protected calls without token | 401 / 403 | ✗ |
| X2 | Another team's address with my link token | 403 | ✅ |
| X3 | Online calls with missing or wrong `X-Seat` | 403 | ✅ |
| X4 | Illegal moves, wrong run or step, unknown mode | 400, nothing changed | ◐ |

Not manual: roster change by a re-import (the demo source is fixed) – automated tests only.

## Suspicions from reading the code (to verify, not confirmed)

| Case | Suspicion |
|------|-----------|
| M2 | Adding a person ignores "one team per tournament". |
| C7 | The one-team rule is check-then-save: parallel claims may both pass. |
| C8 | The server does not seem to refuse a team without players. |
| P8 | Overlapping saves may arrive out of order and leave an older list on the server. |
| P9 | `LocalPairing.RefreshAsync` is never called: a second device only updates on reload. |
| O9 | A signed-in host member may see "Join as …" and only then an error. |
| O10 | The own-link protection knows memberships and this device's links, not a guest on another browser. |

## After the run

1. Results (pass / fail / blocked) and the bug list in `docs/test-results.md`.
2. Missing automated tests: add those that pass. Cases that expose a bug are listed and get their test with the fix.
3. Likely gaps: REST layer (status codes, what responses reveal), web logic (`OnlineSession`, `LocalPairing`),
   concurrency.
4. Bugs are reviewed together and fixed in a separate session.
