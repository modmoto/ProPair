# Strategy simulation

Lets the recommendation strategies pair against opponents whose matrix differs from ours, many times, and scores
each result with a hidden "true" matrix. Not part of the app or the Docker image.

```bash
dotnet run -c Release --project tools/ProPair.Simulation -- 2000 0,0.25,0.5 1
```

Arguments: number of random matrices per noise level, noise levels, seed. The same arguments give the same matrices in
every run, so two versions of a strategy can be compared on the same games.

## Model

- **Truth:** every cell of an 8×8 matrix is one of `-` `0/-` `0` `0/+` `+` (−2 … +2), middle values more common
  (12 / 22 / 32 / 22 / 12 %).
- **Views:** each team sees the truth, but every middle cell (`0/-`, `0`, `0/+`) is misjudged by one step with
  probability *noise*, independently per team; clear games (`+`, `-`) both teams see right.
  The opponent uses its own view, negated (its perspective).
- **Pairing:** both teams follow their strategy with their own view – the first option of the recommendation, as a
  captain following the ★ would. *Random* picks any legal move.
- **Result:** the sum of the **true** ratings of our 8 games, plus how many of them are truly `-` / `0/-`.

Every strategy plays the same matrices, so differences between strategies are paired (the ± is the standard error of
the difference to *Best average*).

Strategies: *Play safe*, *Best average*, *Avoid minus* (the app's modes), *Safe R1 / R1-2, then average* (play safe in
the first rounds, best average afterwards), *Random* (baseline).

## Results (1 Dec 2026, 2000 matrices per noise level, with the tie-break)

Full tables: [results-2026-12-01.md](results-2026-12-01.md). Averaged over all four opponent strategies:

| Our strategy | Noise 0: points / "-" / "0/-" | Noise 0.25 | Noise 0.5 |
|---|---|---|---|
| Play safe | +0.42 / 0.11 / 1.94 | +0.37 / 0.16 / 2.10 | +0.57 / 0.16 / 2.15 |
| Best average | **+1.68** / 0.34 / 1.39 | **+1.39** / 0.38 / 1.59 | +1.21 / 0.36 / 1.73 |
| Avoid minus | +1.60 / 0.19 / 1.45 | +1.28 / 0.28 / 1.67 | **+1.25** / 0.26 / 1.80 |
| Safe R1, then average | +1.06 / 0.25 / 1.64 | +0.87 / 0.28 / 1.83 | +0.85 / 0.27 / 1.95 |
| Safe R1-2, then average | +0.55 / 0.18 / 1.88 | +0.47 / 0.22 / 2.01 | +0.57 / 0.21 / 2.11 |
| Random | −3.56 / 1.52 / 2.36 | −3.34 / 1.57 / 2.21 | −3.03 / 1.55 / 2.09 |

- *Best average* brings the most points at noise 0 and 0.25; the lead shrinks as the matrices differ more.
- *Play safe* has the fewest `-` games (0.11–0.16 instead of 0.34–0.38) but pays with more `0/-` and fewer plus games:
  about 1.3 / 1.0 / 0.6 points less per pairing.
- *Avoid minus* gives up at most about 0.1 points and has 26–44 % fewer `-` games; at noise 0.5 it is level with
  *Best average* in points.
- Caveat: points are the plain rating sum. If a `-` costs more than twice a `0/-` in real game points, the safer
  strategies look better than here.

### Effect of the tie-break (decision 15b)

Same matrices, once with the advisor before the tie-break. Points / "-" games, without → with:

| Our strategy | Noise 0 | Noise 0.25 | Noise 0.5 |
|---|---|---|---|
| Play safe | +0.54 → +0.42 / 0.12 → 0.11 | +0.51 → +0.37 / 0.16 → 0.16 | +0.63 → +0.57 / 0.17 → 0.16 |
| Best average | +1.64 → +1.68 / 0.36 → 0.34 | +1.37 → +1.39 / 0.39 → 0.38 | +1.23 → +1.21 / 0.37 → 0.36 |
| Avoid minus | +1.53 → +1.60 / 0.21 → 0.19 | +1.29 → +1.28 / 0.28 → 0.28 | +1.21 → +1.25 / 0.28 → 0.26 |

- *Best average* and *Avoid minus*: points change by less than 0.1, `-` games stay or get slightly fewer.
- *Play safe*: 0.06–0.14 points less with practically the same `-` games. Likely reason (not tested on its own): among
  equally safe options the minus left over now ranks before the best-average value, which ordered them before.
- Both teams use the same version within a run, so the opponent changes too. No standard error was computed for the
  differences between the two runs.

### Order in *Play safe* (1 Dec 2026, adopted)

The tables above are from before this change: they rank the minus left over before the *Best average* value in *Play
safe* (also in *Safe R1 / R1-2*). Compared on 2000 matrices per noise level, with all opponents on the previous order,
mean over the four opponents (points / "-" games):

| *Play safe* | Noise 0 | Noise 0.25 | Noise 0.5 |
|---|---|---|---|
| Minus left over first (previous) | +0.41 / 0.11 | +0.40 / 0.15 | +0.53 / 0.16 |
| *Best average* value first (current) | +0.61 / 0.12 | +0.60 / 0.16 | +0.66 / 0.16 |
| No tie-break by the minus left over | +0.60 / 0.12 | +0.62 / 0.15 | +0.66 / 0.16 |

Paired difference current − previous: +0.19 / +0.19 / +0.13 points (standard error about 0.02), "-" games unchanged
within the error, 0.05–0.08 fewer "0/-" games. The comparison ran on a temporary variant of the tool, not in the repo.

The earlier run of 30 Nov 2026 ([results-2026-11-30.md](results-2026-11-30.md)) used other matrices.
