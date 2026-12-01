# Test results: access, claiming, invites, pairing

Run on 1 Dec 2026 against `test.propair.modmoto.dev` (build `7086139`), plan: [test-plan.md](test-plan.md).
All bugs (B1–B14) were fixed the same day, W1, W2 and U1–U13 are decided and done; commit and kind of check are in the
tables. Nothing of it is checked on the test stage yet.

## How it was tested

- Built-in browser at 375px, one identity at a time: anonymous, account A (identity role `admin-pro-pair`), account B.
- The second side (online pairing, second device, permission checks) was driven through the API with the test accounts
  or anonymously. The **host** side of the online pairing was therefore only played through the API.
- Network faults (offline, slow request) were simulated by replacing `fetch` in the page.
- Test tournaments imported through the API: `demo-trio-2026`, `demo-dtm-2026`, `demo-stm-2026`.

## Bugs

All reproduced on the test stage. "What happens" describes the state before the fix.

| # | Severity | Case | What happens | Where | Screenshot | Fixed in | Checked |
|---|----------|------|--------------|-------|------------|----------|---------|
| B1 | High | P10 | **Play safe shows a wrong worst case.** Three picks are ranked 1: one says "At least +1, 1× -, 1× 0/-", two say "At least 0, 1× -". All are worth the same, so the opponent can force the extra 0/- on those two too. The predicted path (matrix corners, "At least", worst case) is too optimistic. | `GameTreeAdvisor.MostLikelyPath` / `Outcome` take the opponent's columns from `PessimisticSolver.Solve`, which answer the solver's first best row, not the chosen one | [19](test-results/ux/19-play-safe-inconsistent-worst-case.jpg) | `f9862b9` | test |
| B2 | High | P8 | **Live pairing loses moves on a slow network.** First save delayed, second one faster: the server keeps the older list, the device says "Saved", after a reload the step is gone. | `LocalPairing.SyncAsync` sends saves in parallel | – | `cf2ca1e` | by hand: slow save simulated, also across a page change |
| B3 | High | I3 | **Rating disappears from the matrix.** Type a note in the cell flyout, then tap a rating: the cell stays empty although the server has the rating. | `Matrix.razor` `SaveCellNoteAsync` reloads before the queued rating is saved | [09](test-results/ux/09-rating-missing-after-note.jpg) | `6234ad9` | by hand: note, list note and mark followed at once by a rating |
| B4 | Medium | M4 | A removed member with unsent moves sees "Not saved yet – sent as soon as the network is back" for ever (403 every 10 s). Only a reload shows "No access". | `LocalPairing.SyncAsync` retries every `ApiException` | [13](test-results/ux/13-removed-member-not-saved-forever.jpg) | `cf2ca1e` | by hand: 403 simulated in the demo, one request, no retry |
| B5 | Medium | M2 | An admin can add somebody who already prepares another team there: two teams in one tournament. Decide: refuse or switch. | `SetMemberAccess` has no one-team check | – | `0b0443e`, `d4610f7` (also a second copy of the same team) | test |
| B6 | Medium | C7 | Four parallel "That's us" calls of one account created up to four copies (4 of 5 rounds gave several). Needs two devices or retries; the button guards a double tap. | `StartPreparation` checks, then saves | – | `0b0443e` | test (fails with 4 copies without the lock) |
| B7 | Medium | O9 | A member of the inviting team opening the own online link is offered "Join as {opponent}"; the tap ends in an error with a useless "Try again" and no way to the own side. | `Online.razor` only knows guest links, not memberships | [11](test-results/ux/11-own-team-offered-join-as-opponent.jpg) [12](test-results/ux/12-own-link-dead-end.jpg) | `f8387fe` | test (server); page by hand with a simulated member answer |
| B8 | Medium | C5 | "Already being prepared" names the creator who has left the copy: B was told "Ask Simon Test for the invite link" – B's own name. | `ListTeamClaims` uses `CreatedBy` | [18](test-results/ux/18-claim-hint-names-user-who-left.jpg) | `0b0443e` | test |
| B9 | Medium | S2 | After A signed out, a guest on the same browser is A's player, and B's **account** got that player stored without picking. | Device choice is taken over (`Preparation.razor` `LoadAsync`), not cleared on sign out | [08](test-results/ux/08-guest-inherits-previous-who-am-i.jpg) [10](test-results/ux/10-account-b-got-player-of-previous-user.jpg) | `0ade3f1` | by hand: a sign-in that is over; the Sign out button needs a login and was not tried |
| B10 | Medium | P10 | The green recommendation ring is invisible on "+" cells (same colour): of two recommended attackers only one looks marked. | `app.css`, class `rec` | [06](test-results/ux/06-recommendation-ring-invisible-on-plus.jpg) | `07f31ea` | by hand at 375px: every rating colour, path corner, opponent view |
| B11 | Low | P10 | Unrated cells count as 0 without any hint (the design says there is one). On an empty matrix every pick is ★ "100 %". | Pairing page | [17](test-results/ux/17-recommendations-on-empty-matrix.jpg) | `07f31ea` | by hand at 375px (German); the other languages were not looked at |
| B12 | Low | D2 | Demo: the result of an online pairing does not reach the invited demo team unless it came with that team's link or membership. | `GuestOnlinePairing.JoinAsync` ignores the open showcase | – | `f8387fe` | test |
| B13 | Low | X4 | HTTP 500 instead of 400: `pairing/moves` with `moves: null` or a move with `own: null`, practice with `picks: null`. | Endpoints, DTO mapping | – | `fde606e` | by hand with curl against the local API |
| B14 | Low | C8 | The API accepts "That's us" for a team without players (the button is off); pairing then fails with "needs at least 3 players". | `StartPreparation` | – | `0b0443e` | test |

## To decide (decided)

| # | Case | Observation | Decision | Done in | Checked |
|---|------|-------------|----------|---------|---------|
| W1 | P9 | A second device of the same team never updates while open and shows "Saved"; its next move silently replaces the other's. `LocalPairing.RefreshAsync` is never called. | Whoever saves first wins; the other is asked: take the new state or overwrite (92) | `df42cac`, `8295dcf` | tests; by hand at 375px in the demo (English, German): refused, refused again, reload, offline, lost answer, both choices. Not tried: steps that no longer fit new lists, an online result taking over in the UI, offline reload (PWA) |
| W2 | O10 | Anyone with the online link can take the seat anonymously, also a guest of the host team on another browser (decision 87). | Stays as it is (87, 93) | – | – |

## UX findings (your call)

| # | Finding | Screenshot | Decision | Done in | Checked |
|---|---------|------------|----------|---------|---------|
| U1 | ★ / % badges cover our players' names in the pairing; in later rounds only "A", "La", "Ta" stay readable. | [01](test-results/ux/01-pairing-tips-cover-names.jpg) [03](test-results/ux/03-pairing-tip-hides-name-after-round-1.jpg) [05](test-results/ux/05-round-3-names-unreadable.jpg) | Top right, percentage only, small ★ where there is none (94) | `e7b2568` | by hand at 375px: demo 8v8 down to the last choice, Avoid minus and Play safe |
| U2 | Overview: all opponents locked until "Who are you?" is answered (also in the demo, just to look). | [02](test-results/ux/02-overview-locked-until-who-am-i.jpg) | Never locked; "Who are you?" also below the matrix (95) | `1d872e0` | by hand at 375px in the demo, not signed in; signed in not tried |
| U3 | Pairing has two tabs called "Matrix": Matrix · Pairing · Online and Matrix · Lists below. | [01](test-results/ux/01-pairing-tips-cover-names.jpg) | Stays as it is (102) | – | – |
| U4 | Once their attackers are known, two long lists push the recommendation far down. | [04](test-results/ux/04-attacker-lists-push-recommendation-down.jpg) | Stays as it is (102) | – | – |
| U5 | Online: the confirm bar does not name the current selection before the final "Confirm"; tournament and matchup are cut off. | [14](test-results/ux/14-confirm-bar-without-selection-title-truncated.jpg) | The confirm button names the selection (96); the cut-off title stays | `ad2077a` | by hand at 375px: defender, two attackers with a long name |
| U6 | Online without matrix: the bottom bar sits in mid screen when the content is short. | [20](test-results/ux/20-simple-view-bar-not-at-bottom.jpg) | On phones the bar sits at the bottom of the screen (97) | `0f76f21` | by hand at 375px with short and long content; desktop unchanged |
| U7 | A dead online link shows only the message, no button to go on. | [23](test-results/ux/23-dead-online-link-no-way-on.jpg) | Back to overview / To the start page (98) | `9c832e5` | by hand at 375px: link recreated while open, old link opened again, unknown code |
| U8 | Join page: "Join as …" and "Sign in" are equally prominent. | [22](test-results/ux/22-join-page-two-primary-buttons.jpg) | Sign in first (primary), Join as (secondary) (99) | `e9631b1` | by hand at 375px, not signed in; signed in not tried |
| U9 | "Change team" (deletes) is a swap icon, much like the opponent-view button of the pairing. | [10](test-results/ux/10-account-b-got-player-of-previous-user.jpg) | Tabler `door-exit` (100) | `a678384` | icon only looked at by putting its shapes into a demo page (the buttons need a sign-in) |
| U10 | Share sheet wording: "Who opens it joins the team" → "Whoever opens it …". | [21](test-results/ux/21-share-sheet-wording.jpg) | "Whoever opens it …"; the other languages said that already (101) | `626ab81` | text change, not looked at |
| U11 | Profile: "vs" of a practice matrix is on a line of its own. | [07](test-results/ux/07-profile-practice-vs-on-own-line.jpg) | One line (101) | `334ea00` | by hand at 375px, made-up profile data, sign-in check lifted locally |
| U12 | Practice: "‹ Profile" looks unlike the other back links. | [16](test-results/ux/16-practice-back-link-style.jpg) | Like the other back links (101) | `ec7c9f4` | by hand at 375px, signed out |
| U13 | Browser tab title is "Pairing – vs" on "No access". | – | "ProPair" while nothing is loaded or without access (101) | `122f7e0` | by hand: No access on matrix and pairing, loaded pages |

## Result per case

✅ passed · ❌ failed (bug) · ◐ only partly tried · – not run

| Block | ✅ | ❌ | ◐ | – |
|-------|----|----|----|---|
| S | S3, S4 | S2 (B9) | S1: reload, no new tab | |
| C | C1–C4, C6, C9, C10 | C5 (B8; the copies are separate), C7 (B6), C8 (B14) | | |
| I | I2, I4–I8, I11–I14 | I3 (B3; rating, note, mark, PDF are saved) | I1: "Copy link" not tried · I9: API only, no open guest page · I10: API only | |
| M | M1, M3 | M2 (B5), M4 (B4) | M5: "remove and reset link" not tried · M6: pin by API, no removal in the profile | |
| P | P2–P6, P11 | P8 (B2), P10 (B1, B10, B11) | P1: live run in the UI only 8v8 (3v3 not played to the end) · P7: offline play and sync fine, offline reload (PWA) not tried · P9: see W1 | |
| O | O2, O4–O8, O11–O13, O15–O24, O27–O29 | O9 (B7) | O1, O3, O25, O26: API only, host share flyout not opened · O10: see W2 · O18: 5v5 and 8v8, no 3v3 | O14 |
| D, Q, X | X1–X3 | D2 (B12), X4 (B13; all rule violations refused) | D1: share not opened · Q1: full runs by API, result screen not opened | D3 (reset demo: needs your OK) |

## Automated tests

369 tests pass (before: 355). Added for cases that worked:

| Test | Case |
|------|------|
| `A_new_link_lets_another_guest_continue_where_it_stopped` | O25 |
| `A_member_of_the_invited_team_connects_its_preparation_by_signing_in_even_after_the_end` | O12, O20 |
| `The_result_replaces_a_running_live_pairing` | O21 |
| `Deleting_the_host_preparation_ends_the_pairing_for_the_guest` | O28 |
| `A_guest_cannot_change_the_pairing_in_any_way` | I4 |
| `A_removed_member_cannot_save_moves_any_more` | M4 (server side) |
| `An_illegal_move_list_is_refused_as_a_whole` | X4 |
| `The_list_sent_last_replaces_what_another_device_entered` | P9 |
| `Resetting_the_link_keeps_those_who_joined_with_the_old_one` | I9 |
| `A_team_in_another_tournament_does_not_stand_in_the_way` | C6 |
| `Full_pairing_pairs_everyone_once` (now 3–8 players), `Session_undo_goes_back_step_by_step_from_the_end_to_the_start` | P1, P4 |

With the fixes 385 tests pass. Added for the bugs:

| Test | Bug |
|------|-----|
| `Play_safe_path_ends_at_the_worst_case_of_its_option`, `Play_safe_paths_of_random_matrices_end_at_the_worst_case` | B1 |
| `Somebody_who_already_prepares_in_the_tournament_is_not_added`, `Whoever_is_in_already_can_be_made_admin_also_with_a_second_team` | B5 |
| `The_same_thats_us_sent_several_times_at_once_makes_one_copy` | B6 |
| `The_invite_tells_a_member_of_the_inviting_team_that_it_is_their_own` | B7 |
| `Claims_name_somebody_who_is_still_in_the_copy` | B8 |
| `In_the_demo_the_result_reaches_the_invited_team_without_link_or_account` | B12 |
| `A_team_without_players_cannot_be_prepared` | B14 |

B1 was reproduced in the domain: 5v5, rows `[+2 +2 0 -2 -1] [-2 0 -1 0 -2]
[+2 0 -2 -1 -1] [0 0 0 0 0] [+2 +2 +2 +2 +2]`, Play safe, first defender: three picks have a path worth −64
(weighted) although the pick is worth −73.

With W1 398 tests pass. `The_list_sent_last_replaces_what_another_device_entered` became
`Whoever_saves_first_wins_and_the_other_gets_the_stored_pairing`; further new tests in `PairingFlowTests`,
`OnlinePairingFlowTests` and `PairingOutboxTests`.

Gaps that need new test infrastructure:

- **REST layer** (status codes, B13, what a response reveals such as the hidden pick, `X-Seat`): no tests.
- **Web logic** (`LocalPairing` B2/B4/W1 – the outbox rules themselves are tested in the domain –, `OnlineSession`, page
  logic B3/B7/B9 and U1–U13): no tests.
- **Concurrency** (B6, O17): the in-memory repositories do not check versions.

## Left on the test stage

The three imported demo tournaments, preparations, ratings and pairings of both test accounts, and changes in some demo
teams (reset on Monday). A database reset on `/admin` removes everything.
