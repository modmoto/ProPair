# Melee comparison: worked examples for review

All numbers come from the app's calculation (`Domain/Melee`). The units are invented to isolate one rule each
(real list units: [melee-examples-armies.md](melee-examples-armies.md)). Please check whether each result follows the rules.

## What the calculation assumes

- Average values: models, hits and Health Points are fractions. One Round of Combat, front to front, no terrain,
  no shooting or magic.
- A part of a model fights as that part (0.6 of a model: 60 % of its attacks). A model with several Health Points
  fights fully until its last one is gone. Proper Ranks count the rounded number of models.
- Units are centred on each other. Fighting: the models across the enemy's front plus one at each corner, and the
  supporting ranks behind them.
- Characters in a unit are assumed to survive; all enemy attacks go into the rank and file.
- Scores less than 0.5 apart are a draw without a Break Test. The difference is rounded to a whole number.
- 2nd round: starts with the survivors of the 1st; whoever lost is assumed to have held.
- A part that can make a Crush Attack does so (it can be switched off); every model in contact makes its Grind
  Attack.
- Press of Ranks is not calculated (removed with the next patch).

## Default profile

Unless stated otherwise: infantry, 20 models, 5 wide, 25×25, Height 1, Att 1, Off 4, Str 4, AP 0, Agi 3, Def 4,
Res 3, Arm 2, Dis 8, Standard Bearer. "We" charge.

Chain: attacks → hits → wounds → unsaved. "Static" is written as Charge / Rank Bonus / Standard Bearer.

---

## 1 · Base case

| | We | Opponent |
|---|--:|--:|
| Static | 6 (1/4/1) | 5 (0/4/1) |
| Casualty-based | 2.2 | 2.2 |
| **Score** | **8.2** | **7.2** |

10 → 5 (4+) → 3.3 (3+) → 2.2 (save 5+). 5 attacks from the front rank, 5 supporting.
**They break: 58 %** (Discipline 8 − 1 = 7)

## 2 · Shield and Parry

We: Off 6. Opponent: Def 3, Hand Weapon and Shield, Arm 3.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 1.7 | 2.2 |
| **Score** | **7.7** | **7.2** |

Parry raises Def to 6: hit on 4+ instead of 3+. Save 4+. **They break: 58 %**

## 3 · Great Weapon on the charge

We: Str 6, AP 2, Great Weapon. Opponent: Agi 1.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 4.2 | 2.2 |
| **Score** | **10.2** | **7.2** |

The opponent strikes first (Agi 1), we at Agi 0 despite charging. 10 → 5 → 4.2 (2+) → 4.2 (no save).
**They break: 28 %**

## 4 · Paired Weapons against Parry

We: Att 2, Off 5. Opponent as in 2.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 3.3 | 2.2 |
| **Score** | **9.3** | **7.2** |

15 attacks (2 per front model, 1 supporting). Parry ignored: 3+. The Shield still counts (4+).
**They break: 42 %**

## 5 · Spears receiving a charge

25 models each. We: Spear (Agi 4, AP 1). The opponent charges.

| | We | Opponent |
|---|--:|--:|
| Static | 5 (0/4/1) | 6 (1/4/1) |
| Casualty-based | 4.2 | 2.2 |
| **Score** | **9.2** | **8.2** |

15 attacks from 3 ranks. Both at Agi 4, simultaneous. **They break: 58 %**

## 6 · Cavalry, supporting attacks

8 riders, 4 wide, Height 2: rider Att 2 (Off 5, Str 5, AP 2), horse Att 1 (Str 3), Arm 5.

| | We | Opponent |
|---|--:|--:|
| Static | 2 (1/0/1) | 5 |
| Casualty-based | 9.6 | 0.6 |
| **Score** | **11.6** | **5.6** |

Rider 16 attacks → 8.9; horse 4 → 0.7. In the 2nd rank only 2 attacks per model, the rider's. 4 wide gives no
Proper Rank. **They break: 42 %** (Steady: at most −2)

## 7 · Lance Formation

12 riders, 3 wide (knight Str 5, AP 2; horse Str 3; Arm 4) against 25 infantry.

| | We | Opponent |
|---|--:|--:|
| Static | 3 (1/**1**/1) | 5 |
| Casualty-based | 7.0 | 1.1 |
| **Score** | **10.0** | **6.1** |

All 4 ranks fight: 12 knights → 5, 12 horses → 2. Rank Bonus at most 1. **They break: 17 %**

## 8 · Lance Formation with a character that lacks it

As 7 plus a character (Att 4, Off 6, Str 5, AP 2). Theoretical: Equitaine characters have the rule.

| | We | Opponent |
|---|--:|--:|
| Static | 2 (1/0/1) | 5 |
| Casualty-based | 8.6 | 1.1 |
| **Score** | **10.6** | **6.1** |

Not "entirely" Lance Formation: 5 files needed, so no Proper Rank. The extra ranks still count per model with the
rule: 11 knight and 11 horse attacks. **They break: 42 %** (Steady)

## 9 · Impact Hits and Stomp Attack

Chariot, 50×100 (crew Att 2; chassis Str 5, AP 2, Impact Hits D6+1, Stomp Attack D3).

| | We | Opponent |
|---|--:|--:|
| Static | 1 (1/0/0) | 5 |
| Casualty-based | 5.9 | 0.7 |
| **Score** | **6.9** | **5.7** |

Agi 10: 4.5 hits → 3.8. Crew → 0.4. Agi 0: Stomp 2 hits → 1.7. Only 4 models touch the chariot, so the opponent
has 8 attacks. **They break: 58 %** (Steady)

## 10 · Devastating Charge and 2nd round

Devastating Charge (+1 Str, +1 AP, +1 Att).

| | 1st: We | 1st: Opponent | 2nd: We | 2nd: Opponent |
|---|--:|--:|--:|--:|
| Models at the start | 20 | 20 | 17.8 | 14.8 |
| Static | 6 | 5 | 4 (0/3/1) | 4 |
| Casualty-based | 5.2 | 2.2 | 2.2 | 2.2 |
| **Score** | **11.2** | **7.2** | **6.2** | **6.2** |

1st round: **they break 17 %**. 2nd round: draw, no test.

## 11 · Hatred and Fury

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 4.4 | 2.2 |
| **Score** | **10.4** | **7.2** |

10 attacks → 10 hits (75 % with the reroll plus 25 % extra hits) → 6.7 → 4.4. **They break: 28 %**

## 12 · Poison Attacks and Lethal Strike

We: Str 3. Opponent: Arm 5, Aegis 5+.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 0.7 | 2.2 |
| **Score** | **6.7** | **7.2** |

5 hits, 1.7 of them wound automatically, 3.3 wounds in total. 0.6 of them Lethal (no armour, only Aegis).
**We hold: 58 %**

## 13 · Regeneration 4+: Flaming Attacks or not

| | Flaming: We | Opponent | Normal: We | Opponent |
|---|--:|--:|--:|--:|
| Casualty-based | 2.2 | 2.2 | 1.1 | 2.2 |
| **Score** | **8.2** | **7.2** | **7.1** | **7.2** |

Flaming Attacks ignore Regeneration. Right: less than 0.5 apart, draw.

## 14 · Multiple Wounds D3 against 2 Health Points

We: Str 5, AP 2. Opponent: 6 models, 3 wide, Height 3, HP 2.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 3 (0/2/1) |
| Casualty-based | 7.4 | 2.5 |
| **Score** | **13.4** | **5.5** |

4.4 unsaved wounds × 1.67 (D3 capped at 2: 1, 2, 2). 2.3 models are left, so 3 still fight (2 Health Points each): 9 attacks. **They break: 0 %** (8 − 8)

## 15 · Distracting

We: Off 3.

| | We | Opponent |
|---|--:|--:|
| Casualty-based | 1.5 | 2.2 |
| **Score** | **7.5** | **7.2** |

Hit on 5+ instead of 4+. Draw.

## 16 · Wiped before striking

15 elites (Att 3, Off 7, Str 6, AP 3, Agi 8) against 7 models.

| | We | Opponent |
|---|--:|--:|
| Static | 5 (1/3/1) | 2 (0/1/1) |
| Casualty-based (Health Points + wiped) | 8 (7 + 1) | 0 |
| **Score** | **13** | **2** |

Excess wounds do not count, nobody strikes back, no test.

## 17 · Steadfast

15 elites against a horde of 40 with Dis 7.

| | We | Opponent |
|---|--:|--:|
| Static | 5 | 5 |
| Casualty-based | 11.1 | 2.2 |
| **Score** | **16.1** | **7.2** |

Lost by 9, but more Proper Ranks and Solid: no modifier. **They break: 42 %** (test on 7)

## 18 · Stubborn and Battle Standard Bearer

Opponent: 15 Stubborn models and a Battle Standard Bearer.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 (Rank 3, Standard 1, Battle Standard 1) |
| Casualty-based | 8.3 | 2.1 |
| **Score** | **14.3** | **7.1** |

Lost by 7, Stubborn halves rounding up to 4, test on 4 with reroll. **They break: 69 %**

## 19 · Unstable

30 skeletons and a General with Battle Standard, both Unstable.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 6 |
| Casualty-based | 8.3 | 2.7 |
| **Score** | **14.3** | **8.7** |

6 − 1 (Beacon of Courage) − 1 (Steady) − 1 (Solid) = **3 Health Points lost**. They are gone in the 2nd round.

## 20 · Wide front against a narrow one

30 infantry, **10 wide**, against 12 Lance riders, 3 wide (75 mm), no charge.

| | We | Opponent |
|---|--:|--:|
| Static | 4 | 2 |
| Casualty-based | 1.1 | 7.0 |
| **Score** | **5.1** | **9.0** |

3 models across the 75 mm plus 2 at the corners, 5 supporting: 10 attacks. **We hold: 17 %**

## 21 · Spears against cavalry

25 spears (Spear: AP 1, +1 against Mount or Centauroid) receive 12 Lance riders (Arm 4).

| | We | Opponent |
|---|--:|--:|
| Static | 5 (0/4/1) | 3 (1/1/1) |
| Casualty-based | 3.3 | 7.0 |
| **Score** | **8.3** | **10.0** |

AP 2 against the riders: their save is 5+. 15 attacks. **We hold: 42 %**

## 22 · Single model on 50 mm against spears

Monster, 50×50, Att 5, Off 5, Str 5, AP 2, Res 5, Arm 3, HP 6, Dis 9, against 25 spears.

| | We | Opponent |
|---|--:|--:|
| Static | 1 (1/0/0) | 5 |
| Casualty-based | 2.8 | 1.3 |
| **Score** | **3.8** | **6.3** |

2 spearmen across the 50 mm plus 2 at the corners, 3 ranks: 12 attacks. **We hold: 42 %**

## 23 · Poison Attacks once or twice

We: Str 3. Opponent: no armour.

| | Once: We | Opponent | Twice: We | Opponent |
|---|--:|--:|--:|--:|
| Casualty-based | 3.3 | 2.2 | 4.2 | 2.2 |
| **Score** | **9.3** | **7.2** | **10.2** | **7.2** |

Once: 6 to hit wounds automatically. Twice: 5 and 6.

## 24 · Spear plus Fight in Extra Rank

25 spears that also have Fight in Extra Rank.

| | We | Opponent |
|---|--:|--:|
| Static | 6 | 5 |
| Casualty-based | 5.6 | 2.2 |
| **Score** | **11.6** | **7.2** |

Front rank and 3 supporting ranks: 20 attacks. **They break: 17 %**

## 25 · Impact Hits on two model parts

Chariot: chassis Impact Hits D6, draught beasts Impact Hits 1.

| | We | Opponent |
|---|--:|--:|
| Static | 1 (1/0/0) | 5 |
| Casualty-based | 3.4 | 0.7 |
| **Score** | **4.4** | **5.7** |

Only one part makes Impact Hits, the stronger one: 3.5 hits. **We hold: 58 %**
