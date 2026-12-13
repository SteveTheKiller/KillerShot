namespace KillerShot.Scenes;

/// <summary>Where a source ends up when it is dragged or resized on the stage. Distances are
/// fractions of the picture, like the places themselves.</summary>
internal static class StageDrag
{
    internal const double Least = 0.04;
    private const double SnapWithin = 0.01;

    /// <summary>Moves a source. Its middle always stays in the picture, so it can be caught again.</summary>
    internal static SceneRect Move(SceneRect place, double dx, double dy, bool snap) => place with
    {
        X = MoveAlong(place.X + dx, place.Width, snap),
        Y = MoveAlong(place.Y + dy, place.Height, snap),
    };

    private static double MoveAlong(double start, double size, bool snap)
    {
        if (snap)
        {
            // Both edges and the middle. The nearest one wins.
            double best = SnapWithin, at = start;
            foreach (double line in (ReadOnlySpan<double>)[0, 1 - size, 0.5 - size / 2])
                if (Math.Abs(start - line) < best) (best, at) = (Math.Abs(start - line), line);
            start = at;
        }
        return Math.Clamp(start, -size / 2, 1 - size / 2);
    }

    /// <summary>Resizes by a handle: -1, 0 or 1 across and down, so (1, 1) is the bottom right
    /// corner. The opposite edge or corner stays where it is.</summary>
    internal static SceneRect Resize(SceneRect from, int across, int down, double dx, double dy, bool keepShape, bool snap)
    {
        double width = from.Width + across * dx, height = from.Height + down * dy;
        if (snap)
        {
            width = SnapSize(width, from.X, from.Width, across);
            height = SnapSize(height, from.Y, from.Height, down);
        }
        if (across != 0 && down != 0 && keepShape)
        {
            // How far along its own diagonal the corner was pulled.
            double scale = (width * from.Width + height * from.Height) / (from.Width * from.Width + from.Height * from.Height);
            scale = Math.Max(scale, Math.Max(Least / from.Width, Least / from.Height));
            width = from.Width * scale;
            height = from.Height * scale;
        }
        width = across == 0 ? from.Width : Math.Max(Least, width);
        height = down == 0 ? from.Height : Math.Max(Least, height);
        return new(across < 0 ? from.X + from.Width - width : from.X, down < 0 ? from.Y + from.Height - height : from.Y, width, height);
    }

    /// <summary>Lands the moving edge on the picture's edge when it is close.</summary>
    private static double SnapSize(double size, double start, double was, int side)
    {
        double toEdge = side > 0 ? 1 - start : start + was;
        return side != 0 && Math.Abs(size - toEdge) < SnapWithin ? toEdge : size;
    }
}
