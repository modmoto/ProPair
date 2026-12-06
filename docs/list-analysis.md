# List analysis (PRO feature) – feasibility and recommendation

Status: research, nothing decided. Date: 6 Dec 2026. Claims marked **(unverified)** could not be checked.

Idea: given our list and (optionally) the opponent's list, ProPair says how good the matchup is and **why**
("your 2 cannons can kill his unprotected dragon hero", "his hero has Aegis and Fly and can hide from the cannons"),
flags red flags in lists, compares units/blocks, and feeds this into the matrix and the pairing. Later beyond T9A.

## Summary and recommendation

1. **Yes, but not as one algorithm.** The useful part ("with reasons") is a **deterministic analysis engine** over the
   structured rules data ProPair already has (decision 72/75: list text → matched units, upgrades, computed profiles).
   It computes *facts* (expected kills, who can hurt whom, ranges, speeds, defensive layers) and *findings* (threats,
   answers, red flags). That is explainable by construction, cheap, runs in the browser and offline.
2. **No trained custom model first.** NR does deliver results (verified, see "Data"), but ProPair does not import them
   yet, they carry no rules version, and T9A is a small community. A list → result model needs thousands to tens of thousands of games, is
   dominated by player skill, dice and missions, and explains nothing. Use statistics later only for **calibration**
   (army-vs-army priors, weights of findings), not as the main engine.
3. **LLM only as narrator, not as judge.** An LLM that reasons about T9A rules on its own will hallucinate (niche game,
   models mix it up with Warhammer Fantasy). An LLM that turns *computed findings* into a readable paragraph is safe,
   cheap and optional. Templates can do the same at first.
4. **Best source of labels we already own: the teams' matrices.** Every rated cell is a captain's judgement of a
   list-vs-list matchup. Agreement between the engine's suggestion and team ratings is the cheapest quality metric –
   subject to consent (ratings are private strategy).
5. **Recommended path:** hybrid, built in this order: (1) list lint / red flags, (2) unit-vs-unit math, (3) matchup
   summary with suggested rating, (4) calibration with data, (5) LLM narration, (6) further game systems.

## What ProPair already has (relevant)

| Asset | Where | Use for list analysis |
|---|---|---|
| Army rules as structured data, synced daily from `vflam/t9a` (BattleScribe JSON) | `Domain/Rules/ArmyRules.cs`, collection `rules` | Units, options, profiles, special rules per army |
| List → units/upgrades matching (99 % units, 96 % upgrades on 1,948 lists) | `Domain/Rules/ListRules.cs` | Turns list text into structured units |
| Computed unit profile incl. mount, equipment, conditional bonuses | `Domain/Rules/UnitProfile.cs` (decision 75) | Input stats for damage math |
| Not modelled: unit size / model count semantics, points per unit, army-wide conditions, special rule *effects* (only texts) | – | Must be added |
| Domain runs in the browser, offline, cached rules per matchup | decision 16, 72 | Engine can run locally like the solver |
| Matrices with 5-level ratings + history; `PairingRecord` snapshots | `Matrix`, `Pairing/Records` | Labels / validation data |
| No results data (wins, scores) | NR adapter syncs upcoming tournaments only; `reports` delivers results but is unused | Needs a new sync |
| No PRO / subscription concept | – | Needs a product decision |

## Data

- **New Recruit:** `tournament` gives teams, players and list *text*; `reports` gives structured lists after games
  (README, verified). **Per-game results are available (verified Dec 2026):** `reports {id_tournament}` returns one
  record per game, for team and single events. Checked on 3 closed events (WTC Open 2026: 200 games; Infernal Zoo XIV:
  55; a single event: 5). Per game: both players, both lists as text (`exported_list`, always present), `id_book`
  (army), structured `report_list` (units/options/refs; present in 176 of 200 and 23 of 55 games), score per player
  (VP, BPObj, Turns, sometimes Obj/Sec; no win flag, derive it), round (sometimes missing = -1), mission setup
  (map, deployment, objectives), `first_turn`, per-player Elo, `date`, `id_match`, `ignore_stats`. Responses are big
  (up to ~3 MB per event). **No team ids:** teams are rebuilt by joining `alias` to the player names of `tournament`
  (all 80 players of the WTC event matched). Decision 34 dropped round pairings, so a results import is new work. The API is used with credentials and logs every call; using it for bulk historical data needs NR's
  consent (**ask them**). Internal interfaces (like decision 73) can break without notice.
- **What results contain:** see above. Nothing about what happened in the game (no casualties, no phases).
- **Rules version:** the reports carry **no patch/version field**. `id_season` was 2 everywhere (an NR season, not a
  patch). `id_game_system` differed (736602462 = 3rd Edition in the WTC event, 6 in the two others; meaning not
  checked, ProPair only syncs 736602462). The version can only be **derived from `date`** against the release dates
  of the rules repository `vflam/t9a` (30 tags, newest 32 on 2026-11-18; tags 28–32 lie 1–30 days apart, so they look
  like data builds, not big patches). Approximation: lists may be written before a patch.
- **Patch delta:** diff two tags per unit/option/rule (stats, points, special rules) to see what changed. Rule for
  results: a unit with a **substantial** change (stats, points, rules that change math) loses its older results;
  smaller changes down-weight them by age. The **rules engine is never affected**: it computes from the current
  numbers (wounds, defence, counters, ...). History only calibrates. Define "substantial" per field (open question).
- **Volume:** ETC 2026 = 208 lists, ~ 7 rounds × 104 games ≈ 700 games **(estimate)**. All T9A team events on NR per
  year: likely a few thousand games **(unverified)**. For comparison, 40k analytics sites work with tens of thousands of
  games per quarter.
- **What that supports:**
  - Army vs army (16 armies, 136 pairs): ±10 pp at 95 % needs ~100 games per pair ≈ 13,600 games. Not reachable for
    T9A in one rules version; only pooled army strength (Bradley-Terry with player strength) is.
  - Unit-level features (hundreds of units/options, interactions): with ~1,000s of noisy games only a heavily
    regularised model with a handful of aggregate features (e.g. "shooting output", "number of fliers") is estimable.
    Unit-vs-unit interactions are not.
  - Patches shrink this further: results before a substantial change of a unit are dropped for it, so use results
    on army/list level, not per unit.
  - Noise: player skill (largest factor, explicitly ignored at first – which makes it worse, since strong players pick
    strong lists), dice, mission/deployment, terrain, balance patches resetting the data.
- **Captain matrices (ours):** every cell = expert label on a concrete list pair. A team of 8 rating 25 opponents gives
  1,600 labels per tournament; noisy and biased (teams rate themselves positive, see "Open points" in design.md), but
  far denser than results and exactly the question asked. Needs consent and anonymisation (like decision 83).

## Options compared

| | (a) Rules engine (deterministic) | (b) Statistical model on results | (c) LLM with rules (RAG/prompt) | (d) Hybrid: (a) + calibration from (b) + LLM narration |
|---|---|---|---|---|
| Feasibility | High for unit-vs-unit math (shooting, melee, magic damage). Low for whole games (movement, terrain, magic phase, missions). | Low for T9A unit level; medium for army strength priors. | Easy to build, hard to make correct. | High, incremental. |
| Data needed | Rules data (have it) + hand-coded effects of special rules | Thousands+ of games with lists and results (don't have) | Rules text + list | (a) now; (b) when data exists |
| "With reasons" | Yes, every finding is traceable to numbers | No (coefficients, at best "armies with X win 3 % more") | Yes, but reasons may be invented | Yes, from (a) |
| Correctness risk | Bugs and missing rules; testable | Spurious correlations, skill confound | Hallucination of rules and numbers (high for a niche game) | Low; LLM only rephrases verified facts |
| Cost / latency | ~0; ms in browser | Training offline; inference ~0 | ~0.1–4 cents per matchup **(see costs)**, seconds | ~0 without LLM; LLM optional |
| Local-first / offline | Yes, in the domain assembly | Yes, if coefficients ship as reference data | No (server + network), unless pre-generated and cached | Yes for (a)/(b); LLM text pre-generated when lists arrive |
| Rule/balance patches | Rules data follows automatically; hand-coded rule effects need review per patch | Retrain; old data partly invalid | Re-index rules; model knowledge stays stale | Same as (a) |
| Other games (40k …) | One rules kernel per system (40k math is simpler and well known; BSData has the data) | Works better for 40k (much more data) | Same prompt approach | Port per system, statistics more useful for 40k |
| Legal | T9A content CC BY-ND 4.0 (legal notice); `vflam/t9a` without licence (accepted in decision 72); computing from rules is fine, *publishing adapted rule text* is not covered by ND | NR results: ToS / consent needed | Sending rules text to an LLM provider = reproduction, likely fine (not shared); GW IP for 40k stricter | As (a); LLM only gets our findings |

Notes on (a):
- T9A melee/shooting math is mechanical: to-hit (Off vs Def / Aim), to-wound (Str vs Res), armour (AP vs Arm), Aegis,
  Health Points, Multiple Wounds, rerolls, attack count from ranks and frontage, combat score (wounds, ranks, standard,
  charge, flank) and break test vs Discipline. Exact probabilities by convolution or a quick Monte Carlo (10k runs in ms)
  are feasible in C# in the browser.
- Cost driver: special rules are text today. Each universal rule that changes math (Lightning Reflexes, Divine Attacks,
  Battle Focus, Poison, Fearless, Fly, Ambush, Towering Presence, …) must be coded once; army-specific rules on demand.
  Estimate: 60–120 universal rules cover most damage **(estimate)**. Unknown rules must be shown as "not considered",
  never silently ignored.
- Out of reach deterministically: movement and terrain play, magic phase choices, scenario and secondary objectives,
  hidden information. These stay "factors to check", not numbers.

Notes on (c):
- Without grounding an LLM will mix T9A 3rd edition with Warhammer Fantasy 8th or older T9A versions. RAG on rules text
  helps for lookups, not for arithmetic over many rules.
- Fine-tuning: no training data of "matchup → expert explanation" exists; not worth it.
- Good uses: rephrase findings, answer "why" follow-ups constrained to the findings, summarise a list for the captain,
  draft a matchup note the team can edit. LLM-as-judge on rules is a **review tool for us** (spot missing rules in the
  engine), not a product feature.

## Recommended architecture

Hexagonal, as the rest of ProPair:

```
Domain/ListAnalysis/               no dependencies, runs in the browser
  ArmyList (value object)          units with size, options, profile, points – built from AnnotatedList
  Combat/                          ICombatMath: to-hit, to-wound, saves, combat score, break (per game system)
  RuleEffects/                     coded effects of special rules, keyed by rule card; unknown = flagged
  Findings/                        Finding(kind, severity, subject units, numbers, evidence)
  ListLint                         red flags of one list
  MatchupAnalysis                  findings for list A vs list B + suggested rating with confidence
  IGameSystemAnalysis              one implementation per system (T9A first)
Application/
  AnalyseMatchup, AnalyseList      use cases; PRO check here (policy), not in the UI
  Ports: IFindingsNarrator         LLM adapter (optional), IAnalysisCalibration (weights from data)
Adapters/
  Narration.Claude                 server only; output cached per (list ids, findings hash, language)
  Sync: results import             later, if NR allows it
```

- **Offline:** engine and findings in the domain, rules already cached per matchup (decision 72). Narration text is
  generated on the server when lists become known (sync) or on first open, stored, and cached on the device like the
  rules. Without network: findings with template text, no narration.
- **PRO gating:** an application policy (`IEntitlements`) checked in the use case and in the API; the UI only hides.
  Domain code shipped to the browser is not secret – gating protects server work (narration, calibration data), not
  the math. Accept that, or keep the engine server-side for PRO and lose offline (not recommended).
- **Pairing/rating integration:**
  - Matrix: per cell a **suggested rating** with 2–3 top reasons, never written into the cell; one tap accepts it
    (author "ProPair", history as usual). Default off, like recommendations (decision 13 – no unconscious guidance).
  - Solver: unrated cells count as 0 today; option "use suggestions for unrated cells" with a visible hint.
  - Lists view in the pairing: findings per opponent list (threats to us, answers we have).
  - List marks (decision 14): findings can point at list lines ("this line kills your dragon").
  - Ratings stay human. The engine never changes the matrix by itself.

## Update Dec 2026: scope decisions and what the rules data offers

- **Settled by the owner:** legal questions (CC BY-ND, NR consent) are clear, use everything. **No PRO gating** – the
  feature is built for everyone; drop `IEntitlements`, PRO policy and the PRO open questions.
- **Compare units** takes **several units and heroes per side**: a hero joined to a unit changes the numbers (bonus
  rules, auras, own attacks), so each side is a group (units + heroes), not one unit.
- **What `vflam/t9a` (BattleScribe catalogues, JSON) gives (checked):**
  - Stats as numbers per model part: Adv, Mar, Dis, HP, Def, Res, Arm, Aeg, Att, Off, Str, AP, Agi, base, size.
    Enough for the core math (hit, wound, saves, combat score).
  - **Attack attributes** as named profiles with prose (42: Fury, Hatred, Lethal Strike, Poison Attacks, Divine
    Attacks, Multiple Wounds, Flaming Attacks, Magical Attacks, Impact Hits, ...) and **rules** (~360 shared + more per
    army, ~700 names in unit profiles, with parameters like `Hard Target (1)`, `Aegis (5+)`, `Regeneration (5+)`).
  - **Only prose, no machine-readable effects.** `modifiers` in the files (3,251) are list-building logic (option
    changes), not game effects. Hero auras (e.g. Commanding Presence: "set Discipline of units within 12\"") and
    "can only be wounded on X" style rules are text, as are item and spell effects.
- **So the formalisation is hand-coded, once per rule name:** `RuleEffects` = table `rule name (+ parameter) → effect`
  on defined hooks (to-hit mod, to-wound mod/cap, auto-wound on a 6, extra hits on a 6, AP set, save blocked,
  extra save, Discipline set/mod, ...). Each entry stores a **hash of the rule text** it was written for, so a patch
  that changes the prose marks the entry stale (no silent wrong math). Order by frequency: ~60 core rules and attack
  attributes cover most units; the long tail (unique items, named characters) is **flagged "not considered"**, never
  guessed. An LLM may *draft* the effect entries from the prose for review, never compute at runtime.
- **First step is a spike:** take 3 armies, list which rules of their units are in the effect table, and report the
  share of units that are fully computable.

### Spike result (Dec 2026, 3 armies)

- **Scope:** base profiles of units and characters in Dwarven Holds (22 entries), Beast Herds (24) and Undying Dynasties
  (24): which rule names occur, how many entries a "top N rules" effect table would cover fully. Not yet checked:
  options, items, spells, mounts as separate entries.
- **Result:** 51 / 58 / 62 distinct rule names per army. The 60 most frequent rules (across the army) cover 22/22,
  24/24 and 22/24 entries fully; top 40: 17/22, 17/24, 13/24; top 20: about one third. So **a table of ~60–80 rules
  gets nearly all base units**; the long tail is unique rules (e.g. Petrifying Gaze, Death is Only the Beginning).
- **Most frequent:** Fearless, Unstable, Light Troops, Strider, Undead, Swiftstride, Devastating Charge, Solitary,
  Primal Instinct, Shield, Disciplined, Aegis, Unruly, Stomp Attack, Impact Hits, Lethal Strike. Many of these (Fearless,
  Light Troops, Swiftstride, Strider, Solitary) are **not combat math** and only need a "known, no effect" entry.
- **Gap:** weapon rules such as Great Weapon, Paired Weapons, Lance, Halberd, Bow have **no shared definition** in the
  catalogues' rule profiles (they come with items/weapon entries); they must be coded by name too.
- **Conclusion:** the approach is feasible; the work is a few dozen math-relevant entries plus weapon rules, then
  options/items/spells as the long tail. Next: step 1 (`ArmyList`) and the effect table with the first ~40 rules.

### Scope update and spike part 2: items, mounts, options (Dec 2026)

- **Owner decision:** items, mounts and options are **in scope from the start** (items matter most, mounts bring many
  attacks). **Magic-phase spells are out for now.**
- **Mounts:** 203 mount entries across the armies, with **structured profiles** (Offensive, Defensive, Global, Size) –
  the same numbers as units, so mounts are cheap to include; their rules go through the same effect table.
- **Items:** 238 enchants and artefacts in the army catalogues (76 artefacts, 66 weapon, 44 armour, 52 banner
  enchants), plus the common items file. Effects are **prose with a regular grammar** ("+1 Armour", "Aegis (3+,
  against Flaming Attacks)", "+1 Att, always at least Str 5 and AP 2").
  A first heuristic finds ~30 % (72 of 238) built only from stat modifiers and known rule names – these can be
  **parsed automatically** by a small grammar (stat modifier, grants rule with parameter). The rest (conditions,
  "always", "one use only", rerolls, replacements like "Armour is always 3") is **hand-coded**, with the text hash as
  stale guard. Many banners (movement, panic) have no matchup effect and only need a "known, no effect" entry.
- **Options:** the list text names the chosen options (decision 72/75 already matches them to the catalogue); their
  profile and rule changes use the same two mechanisms (structured stats, rule effects).
- **Plan impact:** step 2 (combat math) stays; the effect table gets three sources – unit/mount rules (by name), item
  prose (grammar + hand-coded exceptions), weapon rules (by name). Coverage per army is reported by a test so that
  "not considered" stays visible.

### UI and formation rules (owner decisions, Dec 2026)

- **Entry only in the list** (the army list shown in the pairing while advising, not on the matrix cell): a **Compare**
  button top right of the list turns on checkboxes per line; pick units and heroes of this list, then **Choose my
  side** (same on our own list). The result opens in a sheet. Health is called **Wounds** (not "HP").
- **Frontage ("Width") is an input, default = a full rank.** Required width for a Proper Rank by unit Height (rules
  text "Model Height"): Height 0–2: 5 models, Height 3–4: 3 models, Height 5: 1 model. The unit's Height is that of
  the largest group of models with the same Height; on a tie the smallest. Ranks = models / width (full ranks only).
  Rules that depend on ranks: Rank bonus (max +4), Steady, Solid (4/4/3/2/2/2 ranks for Height 0–5), Steadfast,
  Surrounded, Press of Ranks, Fight in Extra Rank, Lance Formation. Wider than the default can be chosen.
- **Characters displace models (detail mode):** an Attachable Model joins the front rank.
  - **Matching Base** (same size as the rank-and-file base, or a multiple of it): placed inside the formation, displaces
    the models it covers, counts as occupying all ranks its base covers for Proper Ranks.
  - **Mismatching Base:** placed beside the unit in the front rank, at most one per side, **not** counted for ranks.
  - A model cannot join a unit narrower than its base. When all rank-and-file models are dead, the characters form a
    smaller combined unit.
  - Needs the base size per model (Size profile in the data, e.g. 20×20, 25×50) and the base of the unit's models.

### Built (Dec 2026): first version of the melee comparison

- **Scope as decided later:** no flank or rear (only who charges: +1 Agility and +1 Combat Score), no shooting, no
  magic. **Press of Ranks is not modelled** (removed from the rules next patch). Items, mounts and options come with
  the unit profile (`UnitProfile`, decisions 72/75), so their stat changes count; their special rules go through the
  effect table.
- **Code:** `Domain/Melee` (`Tables`, `Formation`, `RuleToken`, `RuleEffects`, `MeleeUnit`, `MeleeSimulation`),
  fed by `ListCard.Unit` (`UnitFacts`: character, model count of the line, base) which the rules API now sends;
  UI: `MeleeList` (compare mode in the rating (Matrix) list panel only: button, checkboxes, choose my side) and `MeleeSheet` (result).
  Checked against the 2,791 unit lines of the ETC demo: every line reads as a unit.
- **Effect table so far:** Hatred, Zeal, Fury, Poison Attacks, Lethal Strike, Multiple Wounds, Divine/Flaming/Toxic
  Attacks, Impact Hits, Stomp Attack, Devastating Charge (also Lance, Light Lance), First Strike, Aegis and
  Regeneration (also with "against Melee/Magical/Flaming Attacks"), Distracting, Standard Bearer, Battle Standard
  Bearer, Stubborn, Unstable, Courageous, Light Troops, Fight in Extra Rank. Everything else is listed as "not
  considered" in the sheet.
- **Known gaps:** rows with a crew count ("Chosen Crew (2)") count one model; Grind/Sweeping Attack, Parry, Weapon
  Master, Frenzy, Lightning Attacks (needs the target's Metal Armour), conditional Hatred and the like are not
  modelled; hits are split by frontage, not chosen by the attacker; the Break Test roll (2D6 at most Discipline minus
  modifier) and the Restricted Attacks per Height (Height 0: 3) still need a check against the rules text.

### Effect table: in code, not in the DB (owner decision, Dec 2026)

Versioned file in the repo, embedded in the domain; rolls out with every deploy, no data seed. Each entry: rule name + parameter, effect at the calculation hooks, hash of the rule text it was written for. The DB holds synced rules (prose + hash) and stored results; a hash mismatch marks the effect stale and the unit "not considered".

### Scope: melee only (owner decision, Dec 2026)

- **First version: close combat only.** No shooting, no magic phase. Later stage (idea): focused shooting on a unit –
  how many wounds does it take, does the unit still arrive after 1–2 rounds or is the army dead by then.
- **Compare units = a melee simulation of one Round of Combat** (later several rounds) between two **groups**
  (units + attached heroes/characters per side), expected values first, distribution later:
  1. **Set-up:** per side the models, ranks and frontage (input, default 5 wide: 20 models = 4 ranks; the list does
     not give the formation), charging or not, flank/rear, Standard Bearer, Battle Standard Bearer.
  2. **Agility order:** all attacks are resolved by Agility, highest first; **charging gives +1 Agility** (rule text
     "Determine Agility Order"). Per Agility step: attacks = models alive (and rank support: Fight in Extra Rank,
     supporting attacks) × Att; hit by Off vs Def table, wound by Str vs Res table, armour save with AP, then Aegis,
     Regeneration; rule effects on top (Fury, Hatred, Lethal Strike, Poison, Multiple Wounds, Devastating Charge ...).
     The result is **expected wounds per step**; casualties of the target are removed after the step, so a side that
     strikes first leaves the enemy **fewer attacking models** in the later steps (to verify against the Melee Phase
     rule text: casualties per step, simultaneous attacks in one step). Models are removed as averages.
  3. **Output as a readable sequence:** e.g. "Hero: 3.1 wounds → rats: 6.0 → High Elf great weapons: 4.2 → unit loses
     9.3 HP / 7 models", with the numbers behind every line (to-hit, to-wound, saves).
  4. **Combat Score** (rule text): static bonuses at the start – Charge +1 per side with a charging unit, Flank/Rear
     +2 per enemy facing, Rank bonus = Proper Ranks of the best unit (max +4), Standard Bearer +1 each, Battle
     Standard Bearer +1, other modifiers (rules, items); casualty-based bonuses after the attacks – +1 per Health
     Point lost by the enemy, +1 per wiped enemy unit. Higher total wins, tie = both win.
  5. **Break Test:** losing side tests Courage with a modifier of the score difference (Stubborn, Steady etc. change
     it); probability of passing from 2D6 vs Discipline (to verify), so the output includes the **chance that the loser
     breaks**. Not modelled in v1: pursuit, overrun, terrain, magic, order of Break Tests, player choices
     (targeting, who is in contact) – shown as stated assumptions.
- **Impact on the plan:** step 2 is "melee math" only (no shooting), step 3 "Compare units" = the melee simulation
  above for two groups, step 4 lint is melee-oriented (e.g. "no answer to a high-Resilience unit in melee"). Weapon
  rules and rules that matter in melee come first in the effect table; shooting-only rules get "known, no effect".

## Two layers, precomputed and stored (owner decision, Dec 2026)

- **Layer 1 – base:** the normal matchup calculation of the rules engine (this document, phases 1–3). Always shown.
- **Layer 2 – meta:** experience value from results: how lists of this kind won or lost (army/list level, see "Data").
  Computed and stored **separately**, never mixed into layer 1. UI: a switch **"Include meta analysis"**; off by
  default (decision 13). Switched on, layer 2 is shown next to layer 1 (and may feed the suggested rating).
- **Both are precomputed.** Lookup order: stored result for (list pair, rules version, layer) → if missing, compute
  once and store. The UI never calculates on click (CLAUDE.md: no recalculation on every click), it reads stored
  results; the stored results ship to the device like the rules cache, so offline still works for what is cached.
- **Key:** list ids (a changed list gets a new id, so old results never apply), rules version (date → `vflam/t9a`
  tag, see "Data"), layer, engine version. A new rules version or engine version makes older entries stale, not wrong:
  keep them, mark them, do not delete.
- **Warm-up at the start of a patch: only an idea, not planned.** Do it only if a new patch makes the UI very slow or
  the server struggles. Alternative (also then): compute **asynchronously**, so the user hardly notices: missing
  results are queued, computed in the background and pushed to the UI one by one as they finish; the UI shows what
  is there and fills in the rest. Layer 2 is recomputed only where enough post-patch results exist; a substantially
  changed unit starts empty.
- **Where:** a Mongo collection owned by the server; computation in a Hangfire job (same process style as the sync) or
  on demand in the API; the domain code is the same one that runs in the browser (hexagonal: store behind a port).
- **Open:** whether layer 2 may feed the suggested rating or stays a separate
  display.

## Roadmap

| Phase | Scope | Value | Effort | Data needed |
|---|---|---|---|---|
| 0 | Parse lists fully: unit size, points, model counts into `ArmyList`; list of rules the engine does not know | Foundation | S–M | have |
| 1 – MVP | **List lint and profile:** red flags and characteristics of one list (no shooting answer to fliers, few Aegis/armour layers, low Discipline, single points of failure, counts of fliers/war machines/magic missiles, list "shape"). Rule-based, templates, explainable. | Useful for every opponent, low risk | M | have |
| 2 – MVP | **Unit vs unit:** pick our unit and theirs → expected wounds/kills for shooting and melee (both charging), chance to win combat and break, with the numbers behind it. Like a mathhammer, but from the lists. | Concrete, verifiable, captains love checkable numbers | M–L | have |
| 3 | **Matchup summary:** for list A vs B, the key threats and answers (who can kill their biggest threat, what of ours is exposed), aggregated into a suggested rating with confidence and top reasons | The actual feature | L | have; tuned with matrices |
| 4 | **Calibration and validation:** compare suggestions with team ratings (consented, anonymised), later with results; fit a few weights per finding (logistic/ordinal, as planned for captain data in design.md) | Turns heuristics into evidence | M | matrices; results if NR allows |
| 5 | **LLM narration** (optional, PRO): paragraph per matchup from findings, in the user's language, "why" follow-ups restricted to findings | Readability, i18n | S–M | none |
| 6 | Other systems: `IGameSystemAnalysis` per system; for 40k statistics (more data) become more important | Market | L per system | per system |

Defer: whole-game simulation, movement/terrain, magic phase, fine-tuning, any unit-level model trained on results,
LLM judging matchups on its own.

## Validation

- **Engine correctness:** unit tests against hand-calculated examples; cross-check a sample with existing community
  calculators or forum math; LLM-as-reviewer on rules texts to find effects the engine misses (offline, by us).
- **Matchup quality:** agreement with team matrices (exact level and within one level), per army pair; blind expert
  review (3–5 strong players rate 30 matchups, compare with engine + reasons, also rate the reasons as right/wrong).
- **Backtest (only with results):** Brier score / log loss of suggested ratings vs game outcomes against baselines
  "army strength only" and "always 0"; expect weak signal, because skill dominates.
- **In use:** acceptance rate of suggestions, how often a team overrides them and in which direction.

## Costs (LLM narration, Claude API prices as of Nov 2026)

Assumption: ~8k input tokens (two lists, findings, instructions) and ~600 output tokens per matchup.

| Model | $/1M in / out | Per matchup | One team, 25 opponents × 8 × 8 = 1,600 matchups |
|---|---|---|---|
| Claude Haiku 5.5 | 0.10 / 0.50 | ~0.1 ct | ~$1.80 |
| Claude Sonnet 5.5 | 2 / 10 | ~2.2 ct | ~$35 |
| Claude Opus 5.5 | 4 / 20 | ~4.4 ct | ~$70 |

Batch API halves this; prompt caching of the instructions cuts input cost further. Generating all cells up front is
expensive with larger models – generate on demand (first open) and cache, or narrate only the own row.

## Risks

- **False confidence:** a number from partial rules looks precise; the analysis ignores skill, movement, terrain,
  missions. Mitigation: confidence, "not considered" list, ratings stay human, default off.
- **Effort of rule effects:** many special rules, per-army quirks, patches every few months. Mitigation: only rules that
  change math, flag unknown ones, tests per patch.
- **Data access:** NR results are available by API (verified) but using them in bulk needs NR's consent; internal NR interfaces may break. No version field: patch assignment by date is approximate.
- **Privacy:** using team matrices for calibration exposes strategy; needs explicit consent and anonymisation.
- **Licence:** CC BY-ND 4.0 forbids sharing adapted material – rule text paraphrased by an LLM and shown to users may
  count as adaptation **(legal question)**; computed numbers likely not. `vflam/t9a` has no licence file.
- **Community reception:** T9A players may see automated list judgement as unwelcome or as "netlisting" help; the
  T9A project may have a view on it **(ask them)**.
- **Offline vs PRO:** the engine runs in the browser, so gating it is soft.
- **Multi-game:** each system needs its own rules kernel; 40k data/IP (Games Workshop) is stricter than T9A.

## Open questions for the product owner

1. What is the first user-visible promise: list lint, unit-vs-unit numbers, or a suggested rating per cell?
2. May suggested ratings appear in the matrix at all, and with which default (decision 13 keeps recommendations off)?
3. PRO model: what is free (lint?), what is paid (matchup summary, narration)? Is soft gating of browser code acceptable?
4. Can we ask New Recruit for results data (and permission to use it) – and the T9A project for its view on
   automated list analysis and on showing paraphrased rules?
5. May we use teams' matrices (anonymised, opt-in) to calibrate and validate? Opt-in per team or per user?
6. Is an LLM provider acceptable for list data (lists are public on NR once shown; notes and ratings are not – never
   send those)?
7. Which game system comes second, and does it change the order (40k favours statistics)?
8. Who reviews the rule effects per T9A patch?
9. What counts as a "substantial" unit change that invalidates older results (per field), and is date-based version
   assignment good enough?
10. What is NR system id 6 (reports of recent events use it)?

## Proposed MVP scope

- Phase 0 + 1 + 2, T9A only, no LLM, no results data.
- In the list panel (matrix and pairing): a **"Profile & red flags"** block per list, and a **"Compare units"** sheet:
  pick one of our units and one of theirs → shooting and melee numbers both ways with the steps shown.
- Runs in the domain, offline, behind a PRO policy in the application layer.
- Shipped with a visible list of rules the engine does not consider.
- Success measure: 3–5 strong captains find the numbers correct on 30 checked unit pairs and use the block when rating.
