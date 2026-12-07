namespace ProPair.Domain.Melee;

public static partial class MeleeSimulation
{
    public static FieldPlan Field(MeleeSide mine, MeleeSide theirs)
    {
        (mine, theirs) = Placed(mine, theirs);
        var sides = new[] { Body.Build(mine), Body.Build(theirs) };
        Body.Touch(sides[0], sides[1]);
        Body.Touch(sides[1], sides[0]);

        var marks = new Dictionary<Body, string>();
        var letter = 'A';
        foreach (var body in sides.SelectMany(side => side))
            marks[body] = body.Alone ? (letter++).ToString() : "U";

        var pieces = new List<FieldPiece>();
        var models = new List<FieldModel>();
        for (var s = 0; s < 2; s++)
        {
            var own = s == 0;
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
                    for (var rank = 0; left > 0 && rank < 200; rank++)
                        for (var column = 0; column < columns && left > 0; column++)
                        {
                            if (inside.Any(c => rank < c.Ranks && column >= c.File && column < c.File + c.Files)) continue;
                            var x = body.Left + column * wide;
                            models.Add(new FieldModel(rf.Source, own, body.Alone ? FieldKind.Alone : FieldKind.Unit, x,
                                rank * deep, wide, deep, rank == 0 ? aims.GetValueOrDefault(x, "") : ""));
                            ranks = rank + 1;
                            left--;
                        }

                    pieces.Add(new FieldPiece(rf.Source, own, body.Alone ? FieldKind.Alone : FieldKind.Unit, body.Left,
                        columns * wide, wide, deep, columns, ranks, 0, marks[body], struck));
                    foreach (var c in body.Characters)
                        Add(c, c.InFormation ? FieldKind.InUnit : FieldKind.Beside, "H", 0);
                }
                else
                    foreach (var c in body.Characters)
                        Add(c, FieldKind.Alone, marks[body], struck);

                void Add(Pool pool, FieldKind kind, string mark, int hit)
                {
                    var wide = pool.Unit.Base.Wide();
                    var deep = pool.Unit.Base.Deep();
                    pieces.Add(new FieldPiece(pool.Source, own, kind, pool.Left, wide, wide, deep, 1, 1, pool.File, mark, hit));
                    models.Add(new FieldModel(pool.Source, own, kind, pool.Left, 0, wide, deep, aims.GetValueOrDefault(pool.Left, "")));
                }
            }
        }

        return new FieldPlan(pieces, models);
    }
}
