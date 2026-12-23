namespace XrealScreen.Core.Workspace;

/// <summary>
/// What the user chose for one virtual screen: its desktop resolution and, in a free layout, where it
/// floats and how big it is. Null keeps the automatic value, so a saved file may leave any of them out.
/// </summary>
public sealed record ScreenSetup
{
    /// <summary>Desktop pixels. Null follows the layout (or 1920×1080 in a free layout).</summary>
    public int? PixelWidth { get; init; }

    /// <summary>Desktop pixels. Used only together with <see cref="PixelWidth"/>.</summary>
    public int? PixelHeight { get; init; }

    /// <summary>Degrees to the right of straight ahead. Negative is to the left.</summary>
    public float? RightDegrees { get; init; }

    /// <summary>Degrees above eye level. Negative is below.</summary>
    public float? UpDegrees { get; init; }

    /// <summary>Width of the screen in the room. The height follows the resolution.</summary>
    public float? WidthMeters { get; init; }

    /// <summary>Distance from the eyes. A screen farther away looks smaller.</summary>
    public float? DistanceMeters { get; init; }
}

/// <summary>Per-screen resolution, and the free layout in which every screen has its own place (ADR-0020).</summary>
public static class FreeLayout
{
    public const float MaxRightDegrees = 90f;
    public const float MinUpDegrees = -40f;
    public const float MaxUpDegrees = 50f;
    public const float MinWidthMeters = 0.3f;
    public const float MaxWidthMeters = 3f;
    public const float MinDistanceMeters = 0.5f;
    public const float MaxDistanceMeters = 4f;

    /// <summary>About 38° wide at the default distance, so one whole screen fits in the glasses' 45° view.</summary>
    public const float DefaultWidthMeters = 1f;

    public const float DefaultDistanceMeters = 1.5f;

    /// <summary>Clear space between neighbours in the starting layout.</summary>
    private const float GapDegrees = 3f;

    /// <summary>Half of the glasses' vertical view (see GlassesOptics in Render).</summary>
    private const float HalfViewDegrees = 14.5f;

    private const int MinPixels = 480;
    private const int MaxPixels = 5120;

    /// <summary>Resolutions the Screens page offers after "Automatic".</summary>
    public static IReadOnlyList<Resolution> Resolutions { get; } =
    [
        new(1280, 720),
        new(1600, 900),
        new(1920, 1080),
        new(2560, 1440),
        new(3840, 2160),
        new(1920, 1200),
        new(2560, 1600),
        new(2560, 1080),
        new(3440, 1440),
        new(3840, 1080),
        new(1080, 1920),
        new(1200, 1920),
    ];

    /// <summary>The resolution chosen for screen <paramref name="index"/> (from 0), or null when it is automatic.</summary>
    public static Resolution? ChosenResolution(IReadOnlyList<ScreenSetup>? screens, int index)
    {
        if (screens is null || index < 0 || index >= screens.Count || screens[index] is not { PixelWidth: { } w, PixelHeight: { } h })
        {
            return null;
        }

        return new Resolution(EvenPixels(w), EvenPixels(h));

        static int EvenPixels(int value) => Math.Clamp(value, MinPixels, MaxPixels) / 2 * 2;
    }

    /// <summary>
    /// Shrinks each rectangle to the shape of the resolution chosen for that screen, so nothing is stretched.
    /// Screens on automatic keep their rectangle.
    /// </summary>
    public static IReadOnlyList<PixelRect> FitRects(IReadOnlyList<PixelRect> rects, IReadOnlyList<ScreenSetup>? screens)
    {
        ArgumentNullException.ThrowIfNull(rects);
        return screens is null
            ? rects
            : [.. rects.Select((rect, i) => ChosenResolution(screens, i) is { } r ? WorkspaceLayout.FitAspect(rect, r.AspectRatio) : rect)];
    }

    /// <summary>Desktop pixels for each rectangle: the chosen resolution, or one desktop pixel per glasses pixel.</summary>
    public static IReadOnlyList<Resolution> DesktopSizes(IReadOnlyList<PixelRect> rects, IReadOnlyList<ScreenSetup>? screens)
    {
        ArgumentNullException.ThrowIfNull(rects);
        return [.. rects.Select((rect, i) => ChosenResolution(screens, i) ?? new Resolution(rect.Width, rect.Height))];
    }

    /// <summary>
    /// Exactly <paramref name="count"/> screens with every place filled in and inside the limits. Values that
    /// were never set come from the starting layout: up to three screens around the user at eye level, and the
    /// next three in a row above them.
    /// </summary>
    public static IReadOnlyList<ScreenSetup> Complete(IReadOnlyList<ScreenSetup>? screens, int count)
    {
        count = Math.Clamp(count, 1, WorkspaceLayout.MaxScreens);
        var result = new ScreenSetup[count];
        for (int i = 0; i < count; i++)
        {
            var screen = screens is not null && i < screens.Count && screens[i] is { } saved ? saved : new ScreenSetup();
            (float right, float up) = StartingPlace(i, count);
            result[i] = screen with
            {
                RightDegrees = Limit(screen.RightDegrees, right, -MaxRightDegrees, MaxRightDegrees),
                UpDegrees = Limit(screen.UpDegrees, up, MinUpDegrees, MaxUpDegrees),
                WidthMeters = Limit(screen.WidthMeters, DefaultWidthMeters, MinWidthMeters, MaxWidthMeters),
                DistanceMeters = Limit(screen.DistanceMeters, DefaultDistanceMeters, MinDistanceMeters, MaxDistanceMeters),
            };
        }

        return result;
    }

    /// <summary>Desktop resolution of each screen in a free layout.</summary>
    public static IReadOnlyList<Resolution> Sizes(IReadOnlyList<ScreenSetup>? screens, int count) =>
        [.. Enumerable.Range(0, Math.Clamp(count, 1, WorkspaceLayout.MaxScreens)).Select(i => ChosenResolution(screens, i) ?? UltrawideModes.Base)];

    /// <summary>Panels for the renderer. <paramref name="sizes"/> gives the shape of each screen, and there is one placement per size.</summary>
    public static IReadOnlyList<ScreenPlacement> Place(IReadOnlyList<ScreenSetup>? screens, IReadOnlyList<Resolution> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        if (sizes.Count == 0)
        {
            return [];
        }

        var complete = Complete(screens, sizes.Count);
        return [.. complete.Select((s, i) => new ScreenPlacement(
            i + 1,
            -s.RightDegrees!.Value, // positive yaw is to the left
            s.UpDegrees!.Value,
            s.WidthMeters!.Value,
            (float)(s.WidthMeters.Value / sizes[i].AspectRatio),
            s.DistanceMeters!.Value,
            FacesViewer: true))];
    }

    /// <summary>Every screen closer or farther by <paramref name="deltaMeters"/>, each within the limits.</summary>
    public static IReadOnlyList<ScreenSetup> MoveCloserOrFarther(IReadOnlyList<ScreenSetup>? screens, int count, float deltaMeters) =>
        [.. Complete(screens, count).Select(s => s with
        {
            DistanceMeters = Math.Clamp(s.DistanceMeters!.Value + deltaMeters, MinDistanceMeters, MaxDistanceMeters),
        })];

    /// <summary>True when part of a screen can only be seen by looking up or down.</summary>
    public static bool NeedsLookingUpOrDown(IReadOnlyList<ScreenPlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        return placements.Any(p => MathF.Abs(p.PitchDegrees) + HalfHeightDegrees(p) > HalfViewDegrees + 0.5f);
    }

    /// <summary>
    /// Desktop rows that match the places in the room, so the mouse crosses screens the way they sit: top row
    /// first, left to right. The values are indexes into <paramref name="placements"/>. A screen joins a row
    /// when its middle is within half a screen height of the row's first screen.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> DesktopRows(IReadOnlyList<ScreenPlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        var rows = new List<List<int>>();
        foreach (int i in Enumerable.Range(0, placements.Count).OrderByDescending(i => placements[i].PitchDegrees))
        {
            if (rows.Count > 0)
            {
                ScreenPlacement first = placements[rows[^1][0]];
                float reach = (HalfHeightDegrees(first) + HalfHeightDegrees(placements[i])) / 2f;
                if (first.PitchDegrees - placements[i].PitchDegrees < reach)
                {
                    rows[^1].Add(i);
                    continue;
                }
            }

            rows.Add([i]);
        }

        return [.. rows.Select(row => (IReadOnlyList<int>)[.. row.OrderByDescending(i => placements[i].YawDegrees)])];
    }

    private static (float Right, float Up) StartingPlace(int index, int count)
    {
        const int perRow = WorkspaceLayout.GridColumns;
        int row = index / perRow;
        int inRow = Math.Min(perRow, count - row * perRow);
        float width = DefaultWidthMeters / DefaultDistanceMeters * 180f / MathF.PI;
        float height = 2f * MathF.Atan(DefaultWidthMeters / (float)UltrawideModes.Base.AspectRatio / 2f / DefaultDistanceMeters) * 180f / MathF.PI;
        float right = (index % perRow - (inRow - 1) / 2f) * (width + GapDegrees);
        return (right, row * (height + GapDegrees));
    }

    private static float HalfHeightDegrees(ScreenPlacement p) => MathF.Atan(p.HeightMeters / 2f / p.DistanceMeters) * 180f / MathF.PI;

    private static float Limit(float? value, float fallback, float min, float max) =>
        value is { } v && float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}
