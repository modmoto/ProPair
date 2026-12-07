# Melee comparison: examples with real army list units

All numbers come from the app's calculation (`Domain/Melee`). The units and their equipment are taken from the ETC 2026
lists (made-up lines are marked), the profiles from the army books. Please check whether each result follows the rules.

The assumptions are those of [melee-examples.md](melee-examples.md); in short: average values, one round, front to
front, characters in a unit survive, only models in contact (and their supporting ranks) fight.

Profiles show the model as its list line makes it. What others in the unit give it, charge bonuses and some weapon rules
(Great Weapon, Guardian Patu, the choice between several weapons) are applied in the calculation. "Not calculated"
lists rules the app ignores.

## 1 · Ghoul Lord and Hypnotic Pendant

The Vampire Count gives the Ghouls Poison Attacks (they have it already, so a 5 wounds too) and Parry.

**We: Ghouls** · `540 - 39 Ghouls, Standard Bearer, Musician`

39 × 20×20, Height 1, HP 1, Def 3, Res 4, Arm 0, Dis 6

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Ghoul | 2 | 3 | 3 | 0 | 4 | Poison Attacks, Unholy Appetite, Extra Support (2), Hand Weapon |

Model rules: Ashes to Ashes, Fearless, Undead, Unruly, Unstable, Musician, Standard Bearer
<br>Not calculated: Ashes to Ashes

**We: Vampire Count** · `655 - Vampire Count, General, Disciplined, and The Dead Arise, Strigoi, Ghoul Lord, Light Troops, Wizard Adept, Evocation (Danse Macabre, Chorus of the Damned, Touch of the Reaper), Hand Weapon (True Thirst), Hypnotic Pendant, Potion of Swiftness, Gates of the Netherworld`

1 × 20×20, Height 1, HP 4, Def 7, Res 5, Arm 0, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Vampire Count | 5 | 7 | 6 | 3 | 7 | Vampiric (6), Hand Weapon, True Thirst |

Model rules: Autonomous, Awaken (Zombies), Fearless, Undead, Unstable, and The Dead Arise, Chorus of the Damned, Danse Macabre, Disciplined, Evocation, Gates of the Netherworld, General, Ghoul Lord, Hypnotic Pendant, Light Troops, Potion of Swiftness, Touch of the Reaper, Wizard Adept, Strigoi
<br>Not calculated: and The Dead Arise, Awaken (Zombies), Chorus of the Damned, Danse Macabre, Evocation, Gates of the Netherworld, Potion of Swiftness, Touch of the Reaper, Vampiric (6)

**Opponent: State Infantry** · `375 - 35 State Infantry, Spear, Standard Bearer`

35 × 20×20, Height 1, HP 1, Def 3, Res 3, Arm 3, Dis 7

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| State Infantry | 1 | 3 | 3 | 1 | 4 | Hand Weapon, Spear |

Model rules: Parent Unit, Standard Bearer, Shield
<br>Not calculated: Parent Unit

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 8 | 2.5 |
| **Score** | **14** | **7.5** |

They break: 100 % (Discipline 7 − 7)

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 8 | We: Vampire Count | 5 | 4.9 | 4.2 | 4.2 | 4.2 | hit 2+, wound 2+, armour - |
| 5 | We: Ghoul | 18 | 9 | 7.5 | 3.8 | 3.8 | hit 4+, wound 4+, armour 4+ |
| 4 | Opponent: State Infantry | 15 | 7.5 | 2.5 | 2.5 | 2.5 | hit 4+, wound 5+, armour - |

Left: Ghouls + Vampire Count 40 → 37.5; State Infantry 35 → 27

**Compare, the Count without Ghoul Lord and Pendant:** 13.1 : 7.5. They break: 100 % (Discipline 7 − 6)

## 2 · Sacred Reliquary

The Reliquary stands in the unit and gives it Fight in Extra Rank. The Folk Hero is the Battle Standard. Not calculated: the Reliquary taking over the Levies' weapons.

**We: Lowborn Levies** · `311 - 37 Lowborn Levies, Spear and Shield, Musician, Standard Bearer`

37 × 20×20, Height 1, HP 1, Def 2, Res 3, Arm 2, Dis 6

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Lowborn Levy | 1 | 2 | 3 | 1 | 4 | Hand Weapon, Spear and Shield |

Model rules: Insignificant, Musician, Standard Bearer, Commonfolk, Aegis (6+)
<br>Not calculated: Commonfolk

**We: Sacred Reliquary** · `170 - Sacred Reliquary`

1 × 40×60, Height 3, HP 5, Def 4, Res 4, Arm 4, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Sacred Reliquary | 4 | 4 | 4 | 1 | 3 | Hand Weapon |

Model rules: Attached, Exclusive (Lowborn Levies, Men-at-Arms), Fearless, Sacred Relic, War Platform, Clergy, Aegis (6+)
<br>Not calculated: Exclusive (Lowborn Levies, Men-at-Arms)

**We: Folk Hero** · `160 - Folk Hero, Light Troops, Shield (Fortress of Faith), Attached, Bannerman`

1 × 20×20, Height 1, HP 3, Def 4, Res 4, Arm 3, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Folk Hero | 2 | 4 | 4 | 1 | 4 | Hand Weapon |

Model rules: Traits of a Hero, Attached, Bannerman, Light Troops, Commonfolk, Fortress of Faith, Shield, Aegis (6+)
<br>Not calculated: Bannerman, Commonfolk, Traits of a Hero

**Opponent: Barbarians** · `350 - 29 Barbarians, Spear and Shield, Standard Bearer, Musician`

29 × 25×25, Height 1, HP 1, Def 4, Res 3, Arm 2, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Barbarian | 1 | 4 | 4 | 2 | 4 | Hand Weapon, Spear and Shield |

Model rules: Courageous, Musician, Standard Bearer

**They charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 0 | 1 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Battle Standard Bearer | 1 | 0 |
| Casualty-based | 4.4 | 5.6 |
| **Score** | **10.4** | **11.6** |

We hold: 92 % (Discipline 8 − 0) [Steadfast, Beacon of Courage]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 5 | Opponent: Barbarian | 15 | 10 | 6.7 | 5.6 | 5.6 | hit 3+, wound 3+, armour -, aegis 6+ |
| 4 | We: Lowborn Levy | 13 | 6.5 | 3.2 | 2.7 | 2.7 | hit 4+, wound 4+, armour 6+ |
| 4 | We: Folk Hero | 2 | 1 | 0.7 | 0.6 | 0.6 | hit 4+, wound 3+, armour 6+ |
| 3 | We: Sacred Reliquary | 4 | 2 | 1.3 | 1.1 | 1.1 | hit 4+, wound 3+, armour 6+ |

Left: Lowborn Levies + Sacred Reliquary, Folk Hero 39 → 33.4; Barbarians 29 → 24.6

**Compare, without the Reliquary:** 9.5 : 11.6. We hold: 92 % (Discipline 8 − 0) [Steadfast, Beacon of Courage]

## 3 · Skorchit Alchemist and Cohort Coordination

The House Prefect gives the rank and file First Strike (Flaming Attacks, Zeal). Cohort Coordination gives Fight in Extra Rank (Standard Bearer; the General is assumed on the battlefield).

**We: Vermin Legionaries** · `343 - 41 Vermin Legionaries, Spear, Musician, Standard Bearer`

41 × 20×20, Height 1, HP 1, Def 2, Res 2, Arm 2, Dis 5

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Vermin Legionary | 1 | 3 | 3 | 1 | 5 | Cohort Coordination, Hand Weapon, Spear |

Model rules: Life is Cheap, Musician, Standard Bearer, Shield

**We: House Prefect** · `135 - House Prefect, Captain and Attached, Skorchit Alchemist, Light Troops, Pistol (Rodentium Bullets)`

1 × 20×20, Height 1, HP 3, Def 4, Res 4, Arm 3, Dis 7

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| House Prefect | 3 | 4 | 4 | 1 | 5 | Pistol, Hand Weapon, Rodentium Bullets |

Model rules: Callous, Light Troops, Captain and Attached, Skorchit Alchemist, Shield
<br>Not calculated: Callous, Captain and Attached, Pistol, Rodentium Bullets

**Opponent: Barbarians** · `350 - 29 Barbarians, Spear and Shield, Standard Bearer, Musician`

29 × 25×25, Height 1, HP 1, Def 4, Res 3, Arm 2, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Barbarian | 1 | 4 | 4 | 2 | 4 | Hand Weapon, Spear and Shield |

Model rules: Courageous, Musician, Standard Bearer

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 6.8 | 6.3 |
| **Score** | **12.8** | **11.3** |

They break: 34 % (Discipline 8 − 2) [Courageous]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 6 | We: Vermin Legionary | 19 | 9.5 | 7.1 | 5.9 | 5.9 | hit 4+, wound 4+, armour 6+ |
| 6 | We: House Prefect | 3 | 1.5 | 1 | 0.8 | 0.8 | hit 4+, wound 3+, armour 6+ |
| 4 | Opponent: Barbarian | 15 | 10 | 8.3 | 8.3 | 8.3 | hit 3+, wound 2+, armour - |

Left: Vermin Legionaries + House Prefect 42 → 33.7; Barbarians 29 → 22.2

**Compare, Legionaries without the Prefect:** 10.2 : 11.3. We hold: 58 % (Discipline 7 − 0) [Steadfast, Life is Cheap]

## 4 · Forest Guardian

The Forest Prince gives himself and Elf rank and file First Strike (Hatred). The Forest Guard are Weapon Masters (Spear, Sylvan Blades, Hand Weapon): each round the app takes the weapon that takes the most, named behind the part; at that line another one can be picked.

**We: Forest Guard** · `305 - 28 Forest Guard, Standard Bearer`

28 × 20×20, Height 1, HP 1, Def 5, Res 3, Arm 1, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Forest Guard | 1 | 5 | 3 | 0 | 5 | Spear, Sylvan Blades, Weapon Master, Hand Weapon |

Model rules: Strider (Forest), Standard Bearer, Elven Cloak
<br>Not calculated: Elven Cloak

**We: Forest Prince** · `355 - Forest Prince, Light Troops, Sylvan Bow, Sylvan Blades, Hail Shot, Dragon's Brew, Forest Guardian`

1 × 20×20, Height 1, HP 3, Def 8, Res 3, Arm 1, Dis 10

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Forest Prince | 5 | 9 | 4 | 2 | 8 | Hand Weapon, Sylvan Bow, Sylvan Blades |

Model rules: Disciplined, Strider (Forest), Dragon's Brew, Forest Guardian, Hail Shot, Light Troops
<br>Not calculated: Dragon's Brew, Hail Shot

**Opponent: State Infantry** · `375 - 35 State Infantry, Spear, Standard Bearer`

35 × 20×20, Height 1, HP 1, Def 3, Res 3, Arm 3, Dis 7

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| State Infantry | 1 | 3 | 3 | 1 | 4 | Hand Weapon, Spear |

Model rules: Parent Unit, Standard Bearer, Shield
<br>Not calculated: Parent Unit

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 6.8 | 3.8 |
| **Score** | **12.8** | **8.8** |

They break: 92 % (Discipline 7 − 4)

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 9 | We: Forest Prince | 5 | 4.9 | 3.2 | 2.7 | 2.7 | hit 2+, wound 3+, armour 6+ |
| 7 | We: Forest Guard · Spear | 14 | 12.4 | 6.2 | 4.1 | 4.1 | hit 3+, wound 4+, armour 5+ |
| 4 | Opponent: State Infantry | 15 | 7.5 | 3.8 | 3.8 | 3.8 | hit 4+, wound 4+, armour - |

Left: Forest Guard + Forest Prince 29 → 25.2; State Infantry 35 → 28.2

**Compare, the Prince without Forest Guardian:** 11.4 : 8.8. They break: 42 % (Discipline 7 − 0) [Steadfast]

## 5 · Spiked Shield and Pride

The Warrior Knights' Spiked Shields hit back on their own line in the same Agility Step, with the riders' Str and AP
(without the weapon). Pride takes the Break Test on the lowest two of three dice.

**We: Knights of the Realm** · `485 - 10 Knights of the Realm, Standard Bearer (Banner of Speed), Knight Banneret`

10 × 25×50, Height 2, HP 1, Def 4, Res 3, Arm 5, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Realm Knight | 1 | 4 | 4 | 1 | 3 | Lance, Hand Weapon |
| Destrier | 1 | 3 | 4 | 0 | 3 | Innate Weapons |

Model rules: Lance Formation, Swiftstride, Banner of Speed, Knight Banneret, Standard Bearer, Nobility, Shield, Aegis (6+)
<br>Not calculated: Banner of Speed

**Opponent: Warrior Knights** · `320 - 6 Warrior Knights, Spiked Shield, Pride, Standard Bearer`

6 × 25×50, Height 2, HP 1, Def 5, Res 4, Arm 6, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Warrior Rider | 2 | 5 | 4 | 1 | 4 | Hand Weapon |
| Black Steed | 1 | 3 | 3 | 0 | 3 | Innate Weapons |

Model rules: Courageous, Fearless, Swiftstride, Pride, Spiked Shield, Standard Bearer, Hell-Forged Armour, Shield

**2nd round** (after a charge)

| | We | Opponent |
|---|--:|--:|
| Rank Bonus | 1 | 0 |
| Standard Bearer | 1 | 1 |
| Knight Banneret | 1 | 0 |
| Casualty-based | 0.6 | 1.3 |
| **Score** | **3.6** | **2.3** |

They break: 4 % (Discipline 8 − 1) [Courageous, Pride]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 4 | Opponent: Warrior Rider | 7 | 4.7 | 3.1 | 0.9 | 0.9 | hit 3+, wound 3+, armour 3+, aegis 6+ |
| 3 | We: Realm Knight | 7.4 | 3.7 | 1.9 | 0.3 | 0.3 | hit 4+, wound 4+, armour 2+ |
| 3 | We: Destrier | 7.4 | 3.7 | 1.9 | 0.3 | 0.3 | hit 4+, wound 4+, armour 2+ |
| 3 | Opponent: Black Steed | 3.5 | 1.8 | 0.9 | 0.1 | 0.1 | hit 4+, wound 4+, armour 2+, aegis 6+ |
| 3 | Opponent: Warrior Knights · Spiked Shield | 1.9 | 1.9 | 1.2 | 0.3 | 0.3 | hits, wound 3+, armour 3+, aegis 6+ |

Left: Knights of the Realm 8.3 → 7; Warrior Knights 3.5 → 2.9

## 6 · War Banner of Rymâ

Elf rank and file get Devastating Charge (+1 Str). The Avatar's default Crush Attack is the weaker choice here (see 8).

**We: Knights of Rymâ** · `585 - 10 Knights of Rymâ, Standard Bearer (War Banner of Rymâ)`

10 × 25×50, Height 2, HP 1, Def 6, Res 3, Arm 5, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Knight of Rymâ | 1 | 6 | 4 | 1 | 6 | First Strike (1 At, 1 Of), Lance, Hand Weapon |
| Elven Horse | 1 | 3 | 3 | 0 | 4 | Innate Weapons |

Model rules: Disciplined, Swiftstride, Standard Bearer, War Banner of Rymâ, Dragonforged Armour, Shield

**Opponent: Avatar of Nature** · `480 - Avatar of Nature`

1 × 75×50, Height 5, HP 6, Def 6, Res 7, Arm 4, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Avatar of Nature | 6 | 6 | 7 | 4 | 3 | Crush Attack, Stomp Attack (D6), Magical Attacks, Impaling Roots, Hand Weapon |

Model rules: Fearless, Forest Dweller, Solitary, Strider (Forest), Stubborn, Terror, Tree Singing, Aegis (5+), Weakness (Flaming Attacks)
<br>Not calculated: Forest Dweller, Impaling Roots, Tree Singing

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 2 | 0 |
| Standard Bearer | 1 | 0 |
| Casualty-based | 3.8 | 0.3 |
| **Score** | **7.8** | **0.3** |

They break: 72 % (Discipline 9 − 4) [Stubborn]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 8 | We: Knight of Rymâ | 20 | 13.3 | 6.7 | 3.7 | 3.7 | hit 3+, wound 4+, armour 6+, aegis 5+ |
| 5 | We: Elven Horse | 5 | 2.5 | 0.4 | 0.1 | 0.1 | hit 4+, wound 6+, armour 3+, aegis 5+ |
| 3 | Opponent: Avatar of Nature · Crush Attack | 1 | 0.5 | 0.4 | 0.3 | 0.3 | hit 4+, wound 2+, armour -, aegis 6+ |

Left: Knights of Rymâ 10 → 9.7; Avatar of Nature 1 → 0.4

**Compare, without the banner:** 6.6 : 0.3. They break: 58 % (Discipline 9 − 3) [Stubborn]

## 7 · Zealots' Banner against Navigator's Banner

Zealots' Banner: Extra Support (2). Navigator's Banner: Aegis (5+) in the first round. Spiked Shield: a passed Armour Save rolled 4+ hits the attacker back.

**We: Warriors** · `669 - 22 Warriors, Spiked Shield, Greed, Standard Bearer (Zealots' Banner), Musician`

22 × 25×25, Height 1, HP 1, Def 5, Res 4, Arm 4, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Warrior | 2 | 5 | 4 | 1 | 4 | Hand Weapon |

Model rules: Courageous, Fearless, Greed, Musician, Spiked Shield, Standard Bearer, Zealots' Banner, Hell-Forged Armour, Shield
<br>Not calculated: Greed

**Opponent: Citizen Spears** · `485 - 35 Citizen Spears, Standard Bearer (Navigator's Banner)`

35 × 20×20, Height 1, HP 1, Def 5, Res 3, Arm 2, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Citizen Spear | 1 | 5 | 3 | 1 | 6 | Fight in Extra Rank, Spear, Hand Weapon |

Model rules: Disciplined, Navigator's Banner, Standard Bearer, Shield

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 4.3 | 1.7 |
| **Score** | **10.3** | **6.7** |

They break: 28 % (Discipline 8 − 0) [Steadfast]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 6 | Opponent: Citizen Spear | 20 | 10 | 3.3 | 1.7 | 1.7 | hit 4+, wound 5+, armour 4+ |
| 6 | We: Warriors · Spiked Shield | 1.7 | 1.7 | 1.1 | 0.6 | 0.6 | hits, wound 3+, armour 6+, aegis 5+ |
| 5 | We: Warrior | 20 | 10 | 6.7 | 3.7 | 3.7 | hit 4+, wound 3+, armour 6+, aegis 5+ |

Left: Warriors 22 → 20.3; Citizen Spears 35 → 30.7

## 8 · Crush Attack of the Avatar of Nature

The Crush Attack is the default. Here it is the worse choice: six attacks of Strength 7 beat one.

**We: Avatar of Nature** · `480 - Avatar of Nature`

1 × 75×50, Height 5, HP 6, Def 6, Res 7, Arm 4, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Avatar of Nature | 6 | 6 | 7 | 4 | 3 | Crush Attack, Stomp Attack (D6), Magical Attacks, Impaling Roots, Hand Weapon |

Model rules: Fearless, Forest Dweller, Solitary, Strider (Forest), Stubborn, Terror, Tree Singing, Aegis (5+), Weakness (Flaming Attacks)
<br>Not calculated: Forest Dweller, Impaling Roots, Tree Singing

**Opponent: State Infantry** · `375 - 35 State Infantry, Spear, Standard Bearer`

35 × 20×20, Height 1, HP 1, Def 3, Res 3, Arm 3, Dis 7

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| State Infantry | 1 | 3 | 3 | 1 | 4 | Hand Weapon, Spear |

Model rules: Parent Unit, Standard Bearer, Shield
<br>Not calculated: Parent Unit

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 0 | 4 |
| Standard Bearer | 0 | 1 |
| Casualty-based | 3.5 | 0.4 |
| **Score** | **4.5** | **5.4** |

We hold: 72 % (Discipline 9 − 1) [Stubborn]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 4 | We: Avatar of Nature · Crush Attack | 1 | 0.7 | 0.6 | 0.6 | 0.6 | hit 3+, wound 2+, armour - |
| 4 | Opponent: State Infantry | 15 | 7.5 | 1.2 | 0.4 | 0.4 | hit 4+, wound 6+, armour 4+, aegis 5+ |
| 0 | We: Avatar of Nature · Stomp Attack | 3.5 | 3.5 | 2.9 | 2.9 | 2.9 | hits, wound 2+, armour - |

Left: Avatar of Nature 1 → 0.9; State Infantry 35 → 31.5

**Compare, Crush Attack switched off:** 7.2 : 5.4. They break: 42 % (Discipline 7 − 0) [Steadfast]

## 9 · Great Green Idol: Crush, Grind and Stomp

Crush Attack replaces the one normal attack; Grind and Stomp stay.

**We: Great Green Idol** · `420 - Great Green Idol`

1 × 100×100, Height 5, HP 8, Def 2, Res 8, Arm 3, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Great Green Idol | 1 | 2 | 6 | 3 | 2 | Crush Attack, Stomp Attack (D6), Grind Attack (D3), Innate Weapons |

Model rules: Fearless, Green Tide, Mindless, Solitary, Stubborn, Symbol Of The Warborn Alliance, Terror, Unstable
<br>Not calculated: Green Tide, Mindless, Symbol Of The Warborn Alliance

**Opponent: Knights of the Quest** · `625 - 9 Knights of the Quest, Musician, Standard Bearer, Knight Banneret`

9 × 25×50, Height 2, HP 1, Def 5, Res 4, Arm 5, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Questing Knight | 2 | 5 | 5 | 1 | 4 | The Quest, Bastard Sword, Hand Weapon |
| Destrier | 1 | 3 | 4 | 0 | 3 | Innate Weapons |

Model rules: Fearless, Lance Formation, Swiftstride, Knight Banneret, Musician, Standard Bearer, Nobility, Shield, Aegis (6+)
<br>Not calculated: The Quest

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 1 | 1 |
| Standard Bearer | 0 | 1 |
| Knight Banneret | 0 | 1 |
| Casualty-based | 1.2 | 1.5 |
| **Score** | **3.2** | **4.5** |

We lose 1 Health Points [Stubborn, Unstable]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 4 | Opponent: Questing Knight | 18 | 12 | 2 | 1.3 | 1.3 | hit 3+, wound 6+, armour 5+ |
| 3 | We: Great Green Idol · Crush Attack | 1 | 0.5 | 0.4 | 0.3 | 0.3 | hit 4+, wound 2+, armour -, aegis 5+ |
| 3 | We: Great Green Idol · Grind Attack | 2 | 2 | 1.7 | 0.9 | 0.9 | hits, wound 2+, armour 5+, aegis 6+ |
| 3 | Opponent: Destrier | 3 | 2 | 0.3 | 0.2 | 0.2 | hit 3+, wound 6+, armour 4+ |

Left: Great Green Idol 1 → 0.8; Knights of the Quest 9 → 7.8

**Compare, Crush Attack switched off:** 3.2 : 4.5. We lose 1 Health Points [Stubborn, Unstable]

## 10 · Giant Slayer in a Lance

Giant Slayer gives a Crush Attack with +1 to hit against Height 5. The Idol is Unstable and Stubborn.

**We: Knights of the Realm** · `485 - 10 Knights of the Realm, Standard Bearer (Banner of Speed), Knight Banneret`

10 × 25×50, Height 2, HP 1, Def 4, Res 3, Arm 5, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Realm Knight | 1 | 4 | 4 | 1 | 3 | Lance, Hand Weapon |
| Destrier | 1 | 3 | 4 | 0 | 3 | Innate Weapons |

Model rules: Lance Formation, Swiftstride, Banner of Speed, Knight Banneret, Standard Bearer, Nobility, Shield, Aegis (6+)
<br>Not calculated: Banner of Speed

**We: Folk Hero** · `270 - Folk Hero, Destrier, Shield, Hand Weapon (Giant Slayer), Attached, Bannerman, Cleric`

1 × 25×50, Height 2, HP 3, Def 4, Res 4, Arm 5, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Folk Hero | 2 | 4 | 4 | 1 | 4 | Hand Weapon, Giant Slayer |
| Destrier | 1 | 3 | 4 | 0 | 3 | Innate Weapons |

Model rules: Traits of a Hero, Attached, Bannerman, Cleric, Lance Formation, Swiftstride, Commonfolk, Shield, Aegis (6+)
<br>Not calculated: Bannerman, Cleric, Commonfolk, Traits of a Hero

**Opponent: Great Green Idol** · `420 - Great Green Idol`

1 × 100×100, Height 5, HP 8, Def 2, Res 8, Arm 3, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Great Green Idol | 1 | 2 | 6 | 3 | 2 | Crush Attack, Stomp Attack (D6), Grind Attack (D3), Innate Weapons |

Model rules: Fearless, Green Tide, Mindless, Solitary, Stubborn, Symbol Of The Warborn Alliance, Terror, Unstable
<br>Not calculated: Green Tide, Mindless, Symbol Of The Warborn Alliance

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 1 | 1 |
| Standard Bearer | 1 | 0 |
| Battle Standard Bearer | 1 | 0 |
| Knight Banneret | 1 | 0 |
| Casualty-based | 3.1 | 1.2 |
| **Score** | **8.1** | **2.2** |

Opponent lose 3 Health Points [Stubborn, Unstable]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 5 | We: Realm Knight | 10 | 6.7 | 1.1 | 1.1 | 1.1 | hit 3+, wound 6+, armour - |
| 5 | We: Folk Hero · Crush Attack | 1 | 0.8 | 0.7 | 0.7 | 1.4 | hit 2+, wound 2+, armour - |
| 4 | We: Destrier | 10 | 6.7 | 1.1 | 0.6 | 0.6 | hit 3+, wound 6+, armour 4+ |
| 4 | We: Destrier | 1 | 0.7 | 0.1 | 0.1 | 0.1 | hit 3+, wound 6+, armour 4+ |
| 2 | Opponent: Great Green Idol · Crush Attack | 1 | 0.5 | 0.4 | 0.3 | 0.3 | hit 4+, wound 2+, armour -, aegis 5+ |
| 2 | Opponent: Great Green Idol · Grind Attack | 2 | 2 | 1.7 | 0.9 | 0.9 | hits, wound 2+, armour 5+, aegis 6+ |

Left: Knights of the Realm + Folk Hero 11 → 9.8; Great Green Idol 1 → 0.6

**Compare, Crush Attack switched off:** 6.9 : 2.2. Opponent lose 3 Health Points [Stubborn, Unstable]

## 11 · Guardian Patu against Grind Attacks

Tegu Guards strike at Agility 0 with +1 Str and +1 AP. Naiads have no attacks, only Grind Attack (2).

**We: Tegu Guards** · `340 - 15 Tegu Guards, Standard Bearer (Koru Stone)`

15 × 25×25, Height 1, HP 1, Def 4, Res 4, Arm 4, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Tegu Guard | 2 | 4 | 4 | 1 | 2 | Guardian Patu, Hand Weapon |

Model rules: Bodyguard (Anurarch Archmage), Communal Bond, Fearless, Magic Resistance (1), Strider (Water Terrain), Koru Stone, Standard Bearer, Shield
<br>Not calculated: Magic Resistance (1)

**Opponent: Naiads** · `150 - 5 Naiads`

5 × 25×25, Height 1, HP 2, Def 4, Res 3, Arm 0, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Naiad | 0 | 0 | 3 | 3 | 5 | Grind Attack (2), Magical Attacks, Hand Weapon |

Model rules: Ambush (Water Terrain), Fearless, Light Troops, Scout, Strider (Water Terrain), Supernal, Aegis (5+)

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 3 | 0 |
| Standard Bearer | 1 | 0 |
| Casualty-based | 4.2 | 2.8 |
| **Score** | **9.2** | **2.8** |

They break: 97 % (Discipline 8 − 6)

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 5 | Opponent: Naiad · Grind Attack | 10 | 10 | 3.3 | 2.8 | 2.8 | hits, wound 5+, armour 6+ |
| 0 | We: Tegu Guard | 15 | 7.5 | 6.2 | 4.2 | 4.2 | hit 4+, wound 2+, armour -, aegis 5+ |

Left: Tegu Guards 15 → 12.2; Naiads 5 → 2.9

## 12 · Unholy Appetite in the 2nd round, weapon choice

The Ghouls took Health Points in the first round, so now they reroll failed hits (Unholy Appetite). The Temple Dancers are Weapon Masters; their Shield only counts with a one-handed weapon.

**We: Ghouls** · `540 - 39 Ghouls, Standard Bearer, Musician`

39 × 20×20, Height 1, HP 1, Def 3, Res 4, Arm 0, Dis 6

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Ghoul | 2 | 3 | 3 | 0 | 4 | Poison Attacks, Unholy Appetite, Extra Support (2), Hand Weapon |

Model rules: Ashes to Ashes, Fearless, Undead, Unruly, Unstable, Musician, Standard Bearer
<br>Not calculated: Ashes to Ashes

**Opponent: Dancers of Yema** · `270 - 10 Dancers of Yema, Standard Bearer`

10 × 20×20, Height 1, HP 1, Def 6, Res 3, Arm 1, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Temple Dancer | 1 | 6 | 4 | 1 | 6 | First Strike (Artistry of Death, 1 At), Weapon Master, Halberd, Paired Weapons, Spear, Hand Weapon |

Model rules: Daeb Warfare, Standard Bearer, Aegis (5+, against Melee Attacks), Shield
<br>Not calculated: Daeb Warfare

**2nd round** (after a charge)

| | We | Opponent |
|---|--:|--:|
| Rank Bonus | 4 | 1 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 5.6 | 4.7 |
| **Score** | **10.6** | **6.7** |

They break: 72 % (Discipline 9 − 4)

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 6 | Opponent: Temple Dancer · Paired Weapons | 11.3 | 9.4 | 4.7 | 4.7 | 4.7 | hit 2+, wound 4+, armour - |
| 4 | We: Ghoul | 20 | 15 | 10 | 5.6 | 5.6 | hit 4+, wound 4+, armour 6+, aegis 5+ |

Left: Ghouls 23.9 → 19.2; Dancers of Yema 6.3 → 0.7

## 13 · Rage and Dying Blow

The Giant gets one more attack for every Health Point it has lost (Rage). Seekers that fall still strike; they are removed at the end of Agility Step 0 (Dying Blow).

**We: Mercenary Giant** · `260 - Mercenary Giant, Iron Fist, Devastating Charge`

1 × 50×75, Height 5, HP 8, Def 3, Res 5, Arm 2, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Mercenary Giant | 6 | 3 | 5 | 2 | 3 | Rage, Stomp Attack (D6), Impact Hits (D3), Hand Weapon, Iron Fist, Devastating Charge (+1 Str, +1 AP) |

Model rules: Giant Do, Giant See, Giant See, Giant Do, Light Troops, Solitary, Terror
<br>Not calculated: Giant Do, Giant See, Giant See, Giant Do

**Opponent: Seekers** · `195 - 10 Seekers, Standard Bearer`

10 × 20×20, Height 1, HP 1, Def 4, Res 4, Arm 0, Dis 9

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Seeker | 1 | 4 | 4 | 1 | 2 | Weapon Master, Zeal, Devastating Charge (1 St, 1 AP), Great Weapon, Paired Weapons, Hand Weapon |

Model rules: Dying Blow, Fearless, Stubborn, Unstable, Standard Bearer, Aegis (6+)

**2nd round** (after a charge)

| | We | Opponent |
|---|--:|--:|
| Standard Bearer | 0 | 1 |
| Casualty-based | 5.1 | 2.5 |
| **Score** | **5.1** | **3.5** |

They are wiped out, no Break Test.

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 3 | We: Mercenary Giant | 9.7 | 4.9 | 3.2 | 2.7 | 2.7 | hit 4+, wound 3+, armour -, aegis 6+ |
| 2 | Opponent: Seeker · Paired Weapons | 8 | 5.3 | 3 | 2.5 | 2.5 | hit 3+, wound 5+, armour 6+ |
| 0 | We: Mercenary Giant · Stomp Attack | 3.5 | 3.5 | 2.3 | 1.9 | 1.9 | hits, wound 3+, armour -, aegis 6+ |

Left: Mercenary Giant 0.5 → 0.2; Seekers 4.1 → 0

## 14 · Afflict

Enemy units in contact with the Temple Militants suffer their Afflict; the same Afflict counts only once.

**We: Temple Militants** · `355 - 20 Temple Militants, Standard Bearer (Caedhren's Pennon)`

20 × 20×20, Height 1, HP 1, Def 5, Res 3, Arm 1, Dis 8

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Temple Militant | 2 | 6 | 3 | 0 | 5 | First Strike (Artistry of Death), Paired Weapons, Hand Weapon |

Model rules: Afflict (-2 Df), Daeb Warfare, Caedhren's Pennon, Standard Bearer, Aegis (5+, against Melee Attacks)
<br>Not calculated: Caedhren's Pennon, Daeb Warfare

**Opponent: State Infantry** · `375 - 35 State Infantry, Spear, Standard Bearer`

35 × 20×20, Height 1, HP 1, Def 3, Res 3, Arm 3, Dis 7

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| State Infantry | 1 | 3 | 3 | 1 | 4 | Hand Weapon, Spear |

Model rules: Parent Unit, Standard Bearer, Shield
<br>Not calculated: Parent Unit

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 4 |
| Standard Bearer | 1 | 1 |
| Casualty-based | 4.2 | 2.5 |
| **Score** | **10.2** | **7.5** |

They break: 42 % (Discipline 7 − 0) [Steadfast]

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 6 | We: Temple Militant | 15 | 12.5 | 8.3 | 4.2 | 4.2 | hit 2+, wound 3+, armour 4+ |
| 4 | Opponent: State Infantry | 15 | 7.5 | 3.8 | 2.5 | 2.5 | hit 4+, wound 4+, armour -, aegis 5+ |

Left: Temple Militants 20 → 17.5; State Infantry 35 → 30.8

## 15 · Sacred Aquila and Furs on Fire!

The Sacred Aquila line is made up (no ETC list takes it). Every to-hit 1 of the Legionaries hits their own unit
(Str 3, AP 0); every Fire Rat removed hits its attacker (Str 3, AP 0, Flaming Attacks). Both stand on their own line in
the Agility Step, and the losses count for the other side's score.

**We: Vermin Legionaries** · `343 - 41 Vermin Legionaries, Spear, Musician, Standard Bearer (Sacred Aquila)`

41 × 20×20, Height 1, HP 1, Def 2, Res 2, Arm 2, Dis 5

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Vermin Legionary | 1 | 3 | 3 | 1 | 5 | Cohort Coordination, Hand Weapon, Spear |

Model rules: Life is Cheap, Musician, Sacred Aquila, Standard Bearer, Shield

**Opponent: Fire Rats** · `84 - 11 Fire Rats`

11 × 25×50, Height 1, HP 1, Def 2, Res 2, Arm 0, Dis 5

| Part | Att | Off | Str | AP | Agi | Rules and weapons |
|---|--:|--:|--:|--:|--:|---|
| Fire Rat | 1 | 2 | 3 | 1 | 5 | Devastating Charge (1 At), Flaming Attacks, Innate Weapons |

Model rules: Furs on Fire!, Insignificant, Solitary, Swiftstride, Unruly, Unstable, Weakness (Flaming Attacks)

**We charge**

| | We | Opponent |
|---|--:|--:|
| Charge | 1 | 0 |
| Rank Bonus | 4 | 2 |
| Standard Bearer | 1 | 0 |
| Casualty-based | 12 | 4.4 |
| **Score** | **18** | **6.4** |

They are wiped out, no Break Test.

| Agi | Who | Attacks | Hits | Wounds | Unsaved | HP lost | Rolls |
|--:|---|--:|--:|--:|--:|--:|---|
| 6 | We: Vermin Legionary | 20 | 16.7 | 11.1 | 11.1 | 11.1 | hit 3+, wound 3+, armour - |
| 6 | Opponent: Fire Rats · Furs on Fire! | 11.1 | 11.1 | 7.4 | 4.9 | 4.9 | hits, wound 3+, armour 5+ |
| 6 | We: Vermin Legionaries · Sacred Aquila | 3.3 | 3.3 | 2.2 | 1.5 | 1.5 | hits, wound 3+, armour 5+ |

Left: Vermin Legionaries 41 → 34.6; Fire Rats 11 → 0

## When is a Crush Attack a bad idea?

Average Health Points the front part takes, Crush Attack / normal attacks, on the charge.

| Attacker | State Infantry (HP 1) | Citizen Spears (HP 1) | Knights of the Quest (HP 1) | Warrior Knights (HP 1) | Avatar of Nature (HP 6) | Great Green Idol (HP 8) |
|---|--:|--:|--:|--:|--:|--:|
| Avatar of Nature | 0.6 / 3.3 | 0.4 / 2.2 | 0.3 / 1.7 | 0.4 / 1.7 | – | 1.4 / 1.7 |
| Great Green Idol | 0.4 / 0.4 | 0.3 / 0.3 | 0.3 / 0.2 | 0.4 / 0.2 | 0.4 / 0.1 | – |
| Folk Hero | 0.6 / 0.6 | 0.3 / 0.4 | 0.3 / 0.1 | 0.4 / 0.1 | 0.7 / 0.1 | 1.4 / 0.1 |

Rule of thumb: a Crush Attack takes at most about 2 Health Points, and only 1 from a model with one. It pays off
for parts with one or two weak attacks, and against high Resilience or Armour with several Health Points. With
many strong attacks (Avatar of Nature) switch it off.
