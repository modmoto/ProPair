# ProPair – User Guide

ProPair helps a team prepare for a team tournament of The 9th Age: it keeps the pairing matrix (your players against the opposing players), suggests the best pairing step by step and runs the live pairing on phones, offline if needed.

- [Getting started](#getting-started)
- [Tournaments and teams](#tournaments-and-teams)
- [Rating the matrix](#rating-the-matrix)
- [Lists and army rules](#lists-and-army-rules)
- [Compare matchups](#compare-matchups)
- [Team collaboration](#team-collaboration)
- [Pairing and recommendations](#pairing-and-recommendations)
- [Online pairing](#online-pairing)
- [Single tournaments](#single-tournaments)
- [Practice pairing](#practice-pairing)
- [PDF export](#pdf-export)
- [Offline use and installing the app](#offline-use-and-installing-the-app)

## Getting started

Open the start page and search for your tournament by name. The tournaments come from New Recruit and are synced every day. You can also try the demo without an account: `/demo` (team tournament, ETC 2026) and `/demo-single` (single tournament, ESC 2026). Everyone who tries the demo sees the same data, and it is reset every week.

![Tournament overview with the team list](images/tournaments.png)

## Tournaments and teams

The tournament page lists every team with its armies. Tap **Create pairing matrix** on your own team. Your team then opens with its players as rows; the opposing players are the columns of each opponent matrix.

Tournaments are imported from New Recruit with their lists. The army of each list is detected from the list text. A list that cannot be recognised shows "?", and a team with missing players shows "Incomplete roster" until the lists are available.

## Rating the matrix

Open a team and pick an opponent. The matrix shows your players (rows) against the opposing players (columns).

- **Tap a cell** to open the rating sheet. Pick one of five values: `+`, `0/+`, `0`, `0/-`, `-`. Pick who you are first, then the rating is saved. Use the trash icon to remove a rating.
- **Colours** show the rating at a glance: green for `+`, red for `-`, yellow for `0`.
- **Notes** can be added to a matchup in the same sheet, and the history of a cell is shown below.
- **Who are you?** appears when nobody has been picked yet. Pick your player on the team overview. Guests have to pick before they can rate; signed-in members can rate right away.

The matrix fits a 360 px phone without scrolling. Cells grow to fill the width.

![Matrix of Germany against Austria on a phone](images/matrix.png)

![Rating sheet of one cell](images/rate-cell.png)

## Lists and army rules

Below the matrix, swipe left and right (or use the arrows) to go through the lists of the opponents. Each list shows its units and characters with points.

- **Tap a line** to mark it with one of six colours and add a short note. The colours have no fixed meaning; your team decides what they stand for.
- **Tap a unit or a special rule** to open its entry from the army book. Rules come from the public repository [vflam/t9a](https://github.com/vflam/t9a).
- The **Lists** tab during a pairing shows the same lists, including the marks and notes from the matrix.

## Compare matchups

**Compare** compares a fight between your units and an opposing unit, one round of close combat (see [Melee comparison](#compare-matchups) in the design doc for the rules used).

1. Open an opponent's list and tap **Compare** at the top right.
2. Tick the units and characters that fight on their side.
3. Tap **Choose my side** and tick your own units. If no player is picked as "me", the app asks whose list fights for you.
4. The result sheet shows who charges, the expected wounds per attack step, the Combat Score, and the chance that the loser breaks.

The example below: a Chosen Lord and 29 Chaos Barbarians against a Duke on a Hippogriff and 6 Knights of the Realm. The **Result spread** shows the chances per margin. To the right of 0 is the chance to win by that many wounds or more (here 73% to win by 1 or more, 61% by 2 or more, 50% by 3 or more). To the left is the chance to lose by that many or more. The legend gives the total for loss, draw and win (here 18%, 9%, 73%).

Results are approximations based on expected values, not dice rolls. Scores less than 0.5 apart are a draw without a break test.

![Opponent list in compare mode](images/compare.png)

![Result of a comparison, saved](images/compare-result.png)

**Save a comparison:** tap the save icon in the header of the result sheet, next to the title. It turns into a check mark when saved. Saving needs a player picked under "Who are you?" (or a sign-in). It is stored at the opponent's unit, for one situation: we charge, they charge, or the second round after either. Saved comparisons show on the opponent's list, in the lists during a pairing, and in the PDF. The colour shows the outcome from your side: red when you lose, green when the opponent is wiped out, otherwise the break chance of the loser. Tap a saved comparison to open the calculation again; **✕** removes it.

## Team collaboration

Whoever starts a team is its admin. The admin manages the people of the team and creates one invite link.

- **Invite link:** the admin shares the link. The recipient signs in, accepts the invite and becomes a member with access to the team.
- **Guests:** anyone with the link can rate, write notes, mark lists and export the PDF without signing in. Pairing and managing the team need a sign-in with access.
- **Two devices, one pairing:** the first save wins. If someone else changed the pairing in the meantime, the app shows where the two differ and asks whether to take the new state or overwrite it with yours. Nothing is overwritten silently.

Sharing and roles are set on the team overview.

## Pairing and recommendations

The pairing screen runs the live pairing for the current round. Tap the defender or attacker you pick, then confirm. The moves are applied immediately on your device; the network is only needed to save them.

The **eye icon** switches recommendations on. They are off by default and only calculated while they are on. For each option the app shows a total score (the most likely value and how likely exactly this value is) and a value for the current round. A star marks the best option. The most likely path from an option on is shown as a corner in the matrix cells, with the timeline below.

Three modes can be switched in the recommendation panel (remembered per device):

| Mode | What counts |
|------|-------------|
| **Play safe** | As few bad matchups as the opponent can force. No plus makes up for a minus. Shows "At least x" and the minus games still to come in the worst case. |
| **Best average** | The highest fair expected value; plus and minus count the same. |
| **Avoid minus** (default) | Bad matchups count more than good ones are worth. |

The recommendations are a tool for the captain, not a decision: they assume the opponent plays just as well, and they are only as good as the ratings in the matrix. Unrated matchups count as 0; the pairing screen says how many there are.

![Pairing with recommendations](images/pairing.png)

## Online pairing

Two teams can pair over the network, each side picking for itself.

1. Open the **Online** tab of a matchup and tap **Share**. The link goes to the other team.
2. The other team opens the link and claims it with **Join as …**. From then on it works on that browser or account only.
3. Both teams pick and confirm. A step is revealed once both have confirmed.

Each side sees its own matrix and recommendations if it has access to its matrix; otherwise it sees both teams' players and lists and the offer to sign in. Online pairing needs the network.

![Online pairing waiting for the opponent](images/online.png)

## Single tournaments

Single tournaments have no pairing. One player prepares against all opposing lists: rating, notes and list marks, without a pairing step.

Pick your name in the list of players and tap **Create pairing matrix**. The opponents are listed with a progress bar ("30 / 41 rated"); tap one to rate it. Arrows and swiping lead to the next opponent in the list.

![Single tournament: opponent list with progress](images/single.png)

## Practice pairing

Practice pairing lets you play a pairing against a computer opponent with a random 8v8 matrix, or with any fully rated matrix of your teams. The computer rates the matrix a little differently from you and plays its own best average.

At the end you see your result against perfect play: the best result possible against exactly this opponent. Every decision can be stepped through, next to what the three modes would have recommended there. The same pairing can be replayed with those hints. Practice pairing needs a sign-in; it is reached from the profile.

## PDF export

On the team overview, tap the PDF icon. The export contains the matrix, the lists with their marks and notes, and the saved comparisons. It is meant for offline use and for printing, and it works for guests with the team's link. You can choose which opponents to include before downloading.

Example: [example-team.pdf](examples/example-team.pdf) (demo team Germany, ETC 2026, only the opponent Ukraine, invented ratings, one saved comparison).

## Offline use and installing the app

ProPair is built for the tournament hall, where the network often fails.

- **Pairing works offline.** The domain rules run in your browser, so every click is local. Moves are saved in the background and sent as soon as the network is back. The status below the title shows "Saved", "Not saved yet" or "Offline".
- **Installable:** on a phone, use "Add to Home Screen" in the browser menu. The app then starts from the device without the network and loads the last saved pairing.
- **Updates:** the app checks for a new version when opened, when it comes back to the foreground and every five minutes. A banner tells you when a new version is ready.
