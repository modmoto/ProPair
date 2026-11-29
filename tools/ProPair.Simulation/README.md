# Strategy simulation

Lets the recommendation strategies pair against opponents whose matrix differs from ours, many times, and scores
each result with a hidden "true" matrix. Not part of the app or the Docker image.

```bash
dotnet run -c Release --project tools/ProPair.Simulation -- 2000 0,0.25,0.5 1
```

Arguments: number of random matrices per noise level, noise levels, seed.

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

## Results (30 Nov 2026, 2000 matrices per noise level)

Full tables: [results-2026-11-30.md](results-2026-11-30.md). Averaged over all four opponent strategies:

| Our strategy | Noise 0: points / "-" / "0/-" | Noise 0.25 | Noise 0.5 |
|---|---|---|---|
| Play safe | +0.46 / 0.13 / 1.90 | +0.61 / 0.16 / 2.02 | +0.65 / 0.15 / 2.14 |
| Best average | **+1.54** / 0.38 / 1.38 | **+1.43** / 0.39 / 1.57 | **+1.20** / 0.37 / 1.72 |
| Avoid minus | +1.42 / 0.22 / 1.48 | +1.36 / 0.27 / 1.68 | **+1.20** / 0.27 / 1.82 |
| Safe R1, then average | +0.99 / 0.31 / 1.62 | +1.03 / 0.30 / 1.76 | +0.89 / 0.31 / 1.92 |
| Safe R1-2, then average | +0.56 / 0.22 / 1.82 | +0.65 / 0.24 / 1.94 | +0.64 / 0.23 / 2.07 |
| Random | −3.69 / 1.56 / 2.39 | −3.30 / 1.55 / 2.24 | −3.01 / 1.55 / 2.08 |

- *Best average* brings the most points at every noise level; the lead shrinks as the matrices differ more.
- *Play safe* has the fewest `-` games (about 0.15 instead of 0.38) but pays with more `0/-` and fewer plus games:
  about 1 point less per pairing (0.6 at noise 0.5).
- *Avoid minus* keeps almost all points and has about 30 % fewer `-` games; at noise 0.5 it is as good as
  *Best average* in points.
- Caveat: points are the plain rating sum. If a `-` costs more than twice a `0/-` in real game points, the safer
  strategies look better than here.
