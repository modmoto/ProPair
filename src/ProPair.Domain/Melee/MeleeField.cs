namespace ProPair.Domain.Melee;

public enum FieldKind { Unit, InUnit, Beside, Alone }

public sealed record FieldPiece(MeleeUnit Unit, bool Mine, FieldKind Kind, int X, int Width, int BaseWidth, int BaseLength,
    int Columns, int Ranks, int File, string Mark, int Strikers);

public sealed record FieldModel(MeleeUnit Unit, bool Mine, FieldKind Kind, int X, int Y, int Width, int Length, string Aim,
    bool Strikes);

public sealed record FieldPlan(IReadOnlyList<FieldPiece> Pieces, IReadOnlyList<FieldModel> Models);

public static class MeleeField
{
    public const int Step = 5;

    public static (int Columns, int X) Tap(FieldPiece unit, int at)
    {
        var cell = (int)Math.Floor((at - unit.X) / (double)unit.BaseWidth);
        var (columns, x) = (unit.Columns, unit.X);
        if (cell >= columns || (cell >= 0 && cell * 2 >= columns)) columns = cell + 1;
        else
        {
            columns -= cell;
            x += cell * unit.BaseWidth;
        }

        var most = Math.Max(1, unit.Unit.Models);
        if (columns > most)
        {
            if (x < unit.X) x += (columns - most) * unit.BaseWidth;
            columns = most;
        }

        return (Math.Max(1, columns), x);
    }

    public static int Drag(FieldPlan plan, FieldPiece piece, int x)
    {
        x = (int)Math.Round(x / (double)Step) * Step;
        var others = plan.Pieces.Where(p => p.Mine == piece.Mine && p != piece && p.Kind != FieldKind.InUnit
            && !(piece.Kind == FieldKind.Unit && p.Kind == FieldKind.Beside)).OrderBy(p => p.X).ToList();
        bool Free(int at) => others.All(o => at + piece.Width <= o.X || at >= o.X + o.Width);
        return Free(x)
            ? x
            : others.SelectMany(o => new[] { o.X - piece.Width, o.X + o.Width }).Where(Free)
                .DefaultIfEmpty(piece.X).MinBy(at => Math.Abs(at - x));
    }

    public static int DragFile(FieldPiece unit, FieldPiece hero, int x) =>
        Math.Clamp((int)Math.Floor((x - unit.X) / (double)unit.BaseWidth), 0,
            Math.Max(0, unit.Columns - hero.Width / unit.BaseWidth));
}
