namespace ProPair.Domain.Melee;

public static partial class MeleeSimulation
{
    public static FieldPlan Field(MeleeSide mine, MeleeSide theirs)
    {
        (mine, theirs) = Placed(mine, theirs);
        (mine, theirs, _) = Arm(mine, theirs);
        var sides = new[] { Body.Build(mine), Body.Build(theirs) };
        Afflicted(sides[0], sides[1]);
        TakeWeapons(mine, sides[0]);
        TakeWeapons(theirs, sides[1]);
        ChooseSupport(mine, sides[0], sides[1]);
        ChooseSupport(theirs, sides[1], sides[0]);
        Body.Touch(sides[0], sides[1]);
        Body.Touch(sides[1], sides[0]);

        var marks = new Dictionary<Body, string>();
        var ownMarks = new Dictionary<Pool, string>();
        var letter = 'A';
        foreach (var body in sides.SelectMany(side => side))
        {
            if (body.RankAndFile is not null) marks[body] = (letter++).ToString();
            foreach (var c in body.Characters)
                ownMarks[c] = (letter++).ToString();
            if (body.RankAndFile is null) marks[body] = ownMarks[body.Characters.First()];
        }

        var pieces = new List<FieldPiece>();
        var models = new List<FieldModel>();
        for (var s = 0; s < 2; s++)
        {
            var own = s == 0;
            var side = own ? mine : theirs;
            foreach (var body in sides[s])
            {
                var struck = sides[1 - s].Sum(e => e.Targeted.Count(t => ReferenceEquals(t.Target, body)));
                var aims = body.Targeted.DistinctBy(t => t.From).ToDictionary(t => t.From, t => marks[t.Target]);

                if (body.RankAndFile is { } rf)
                {
                    var wide = rf.Unit.Base.Wide();
                    var deep = rf.Unit.Base.Deep();
                    var inside = body.Characters.Where(c => c.InFormation).ToList();
                    var columns = Math.Max(1, body.Columns);
                    var left = (int)Math.Ceiling(rf.Models - 1e-9);
                    var ranks = 0;
                    var reach = SupportingRanks(side, body, rf);
                    var striking = aims.Keys.ToHashSet();
                    foreach (var c in inside.Where(c => aims.ContainsKey(c.Left)))
                        striking.UnionWith(Enumerable.Range(c.File, c.Files).Select(file => body.Left + file * wide));
                    for (var rank = 0; left > 0 && rank < 200; rank++)
                    {
                        var first = models.Count;
                        for (var column = 0; column < columns && left > 0; column++)
                        {
                            if (inside.Any(c => rank < c.Ranks && column >= c.File && column < c.File + c.Files)) continue;
                            var x = body.Left + column * wide;
                            models.Add(new FieldModel(rf.Source, own, body.Alone ? FieldKind.Alone : FieldKind.Unit, x,
                                rank * deep, wide, deep, rank == 0 ? aims.GetValueOrDefault(x, "") : "",
                                rank == 0 && aims.ContainsKey(x)));
                            ranks = rank + 1;
                            left--;
                        }

                        if (rank == 0 || rank > reach) continue;
                        foreach (var i in Enumerable.Range(first, models.Count - first)
                                     .OrderByDescending(i => striking.Contains(models[i].X))
                                     .Take((int)Math.Ceiling(body.Fighting(rank) - 1e-9)))
                            models[i] = models[i] with { Strikes = true };
                    }

                    pieces.Add(new FieldPiece(rf.Source, own, body.Alone ? FieldKind.Alone : FieldKind.Unit, body.Left,
                        columns * wide, wide, deep, columns, ranks, 0, marks[body], struck));
                    foreach (var c in body.Characters)
                        Add(c, c.InFormation ? FieldKind.InUnit : FieldKind.Beside, ownMarks[c], 0);
                }
                else
                    foreach (var c in body.Characters)
                        Add(c, FieldKind.Alone, ownMarks[c], struck);

                void Add(Pool pool, FieldKind kind, string mark, int hit)
                {
                    var wide = pool.Unit.Base.Wide();
                    var deep = pool.Unit.Base.Deep();
                    pieces.Add(new FieldPiece(pool.Source, own, kind, pool.Left, wide, wide, deep, 1, 1, pool.File, mark, hit));
                    models.Add(new FieldModel(pool.Source, own, kind, pool.Left, 0, wide, deep, aims.GetValueOrDefault(pool.Left, ""),
                        aims.ContainsKey(pool.Left)));
                }
            }
        }

        return new FieldPlan(pieces, models);
    }
}
