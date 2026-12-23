using XrealScreen.Core.Abstractions;
using XrealScreen.Core.Workspace;

namespace XrealScreen.Display;

/// <summary>
/// Desktop order for the virtual workspace: [desk monitors][virtual screens][glasses], or
/// [virtual screens][desk monitors][glasses] when the glasses are the primary monitor.
/// A grid uses the same rows as the spatial layout (three across, extra rows below) so the mouse
/// moves the way the screens sit in the glasses. An arc stays one horizontal row.
/// The glasses area is covered by the 3D window, so a mouse pointer there is head-locked and
/// clicks do nothing ([verified-hw] user feedback 2026-09-26). Putting the virtual monitors right
/// next to the desk monitors means the pointer reaches them without crossing the glasses area.
/// </summary>
public static class WorkspaceArrangement
{
    /// <param name="monitors">Active monitors.</param>
    /// <param name="virtualGdiNames">Our virtual monitors, in workspace order (row by row, left to right).</param>
    /// <param name="glassesGdiName">The glasses output.</param>
    /// <param name="primaryIndex">
    /// Virtual monitor (index into <paramref name="virtualGdiNames"/>) to make the Windows primary monitor;
    /// -1 keeps the current primary. Windows' primary is the monitor at (0,0), so the whole layout shifts.
    /// </param>
    /// <param name="gridColumns">
    /// Screens per row. 0 or 1 keeps a single row. More than that stacks extra screens underneath,
    /// and a short last row is centered, matching <see cref="XrealScreen.Core.Workspace.WorkspaceLayout"/>.
    /// </param>
    /// <param name="rows">
    /// Free layout: the names in <paramref name="virtualGdiNames"/> as rows, top row first and left to right.
    /// Wins over <paramref name="gridColumns"/>.
    /// </param>
    /// <param name="side">Above puts the screens on top of the main desk monitor, AboveAll over the middle of all desk monitors. Without a desk monitor they go beside the glasses.</param>
    public static DisplayLayout Arrange(IReadOnlyList<DisplayMonitor> monitors, IReadOnlyList<string> virtualGdiNames, string glassesGdiName, int primaryIndex = -1, int gridColumns = 0, IReadOnlyList<IReadOnlyList<string>>? rows = null, DeskSide side = DeskSide.Beside)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(virtualGdiNames);
        var layout = side == DeskSide.Beside ? null : ArrangeAbove(monitors, rows ?? Rows(virtualGdiNames, gridColumns), glassesGdiName, side == DeskSide.AboveAll);
        layout ??= rows is { Count: > 0 }
            ? ArrangeRows(monitors, rows, glassesGdiName)
            : ArrangeKeepingPrimary(monitors, virtualGdiNames, glassesGdiName, gridColumns);
        if (primaryIndex < 0 || primaryIndex >= virtualGdiNames.Count
            || monitors.FirstOrDefault(m => m.GdiDeviceName == virtualGdiNames[primaryIndex]) is not { } primary
            || layout.Monitors.FirstOrDefault(p => p.DevicePath == primary.DevicePath) is not { } origin)
        {
            return layout;
        }

        return layout with
        {
            Monitors = [.. layout.Monitors.Select(p => p with
            {
                X = p.X - origin.X,
                Y = p.Y - origin.Y,
                IsPrimary = p.X == origin.X && p.Y == origin.Y,
            })],
        };
    }

    private static DisplayLayout ArrangeKeepingPrimary(IReadOnlyList<DisplayMonitor> monitors, IReadOnlyList<string> virtualGdiNames, string glassesGdiName, int gridColumns)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(virtualGdiNames);
        var placements = new List<MonitorPlacement>();
        var fixedMonitors = monitors.Where(m => m.GdiDeviceName != glassesGdiName && !virtualGdiNames.Contains(m.GdiDeviceName)).ToList();
        foreach (var m in fixedMonitors)
        {
            placements.Add(Place(m, m.X, m.Y));
        }

        var glasses = monitors.FirstOrDefault(m => m.GdiDeviceName == glassesGdiName);
        var virtualMonitors = virtualGdiNames.Select(n => monitors.FirstOrDefault(v => v.GdiDeviceName == n)).OfType<DisplayMonitor>().ToList();
        int y = fixedMonitors.FirstOrDefault(m => m.IsPrimary)?.Y ?? 0;
        int blockWidth = BlockWidth(virtualMonitors, gridColumns);

        // Glasses are the primary monitor (Windows does this for some UltraWide modes, [verified-hw]):
        // they must stay at (0,0), so put the virtual monitors LEFT of the desk: [virtual screens][desk][glasses].
        if (glasses is { IsPrimary: true } && fixedMonitors.Count > 0)
        {
            int left = fixedMonitors.Min(m => m.X) - blockWidth;
            foreach (var placed in PlaceRows(virtualMonitors, left, glasses.Y, gridColumns))
            {
                placements.Add(Place(placed.Monitor, placed.X, placed.Y));
            }

            placements.Add(Place(glasses, glasses.X, glasses.Y));
            return new DisplayLayout(DateTimeOffset.Now, placements);
        }

        int x = fixedMonitors.Count == 0 ? (glasses is null ? 0 : glasses.X + glasses.Resolution.Width) : fixedMonitors.Max(m => m.X + m.Resolution.Width);
        foreach (var placed in PlaceRows(virtualMonitors, x, y, gridColumns))
        {
            placements.Add(Place(placed.Monitor, placed.X, placed.Y));
        }

        if (glasses is not null)
        {
            // Only monitor, or primary without a desk monitor: it must stay at (0,0).
            // Otherwise it sits to the right of the whole block, including a second row.
            placements.Add(glasses.IsPrimary ? Place(glasses, glasses.X, glasses.Y) : Place(glasses, x + blockWidth, y));
        }

        return new DisplayLayout(DateTimeOffset.Now, placements);
    }

    /// <summary>
    /// Rows of screens that may differ in size and count. Windows wants every monitor to touch another one, so the
    /// screens of a row stand on its lower edge, the last row hangs from its upper edge, and the widest row is the
    /// one beside the desk monitors.
    /// </summary>
    private static DisplayLayout ArrangeRows(IReadOnlyList<DisplayMonitor> monitors, IReadOnlyList<IReadOnlyList<string>> rows, string glassesGdiName)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        var names = rows.SelectMany(r => r).ToHashSet();
        var desk = monitors.Where(m => m.GdiDeviceName != glassesGdiName && !names.Contains(m.GdiDeviceName)).ToList();
        var glasses = monitors.FirstOrDefault(m => m.GdiDeviceName == glassesGdiName);
        var placements = desk.Select(m => Place(m, m.X, m.Y)).ToList();
        var present = rows
            .Select(row => row.Select(n => monitors.FirstOrDefault(m => m.GdiDeviceName == n)).OfType<DisplayMonitor>().ToList())
            .Where(row => row.Count > 0)
            .ToList();
        if (present.Count == 0)
        {
            if (glasses is not null)
            {
                placements.Add(Place(glasses, glasses.X, glasses.Y));
            }

            return new DisplayLayout(DateTimeOffset.Now, placements);
        }

        int blockWidth = present.Max(RowWidth);
        var block = new List<PlacedRow>();
        List<PlacedRow> widest = [];
        int top = 0;
        for (int r = 0; r < present.Count; r++)
        {
            var row = present[r];
            int height = row.Max(m => m.Resolution.Height);
            int x = (blockWidth - RowWidth(row)) / 2;
            var placedRow = new List<PlacedRow>(row.Count);
            foreach (var monitor in row)
            {
                bool hang = r > 0 && r == present.Count - 1;
                placedRow.Add(new PlacedRow(monitor, x, hang ? top : top + height - monitor.Resolution.Height));
                x += monitor.Resolution.Width;
            }

            if (widest.Count == 0 && RowWidth(row) == blockWidth)
            {
                widest = placedRow;
            }

            block.AddRange(placedRow);
            top += height;
        }

        // Glasses as the primary monitor must stay at (0,0): the block goes left of the desk (see ArrangeKeepingPrimary).
        bool leftOfDesk = glasses is { IsPrimary: true } && desk.Count > 0;
        int left, dy;
        if (leftOfDesk)
        {
            var edge = desk.MinBy(m => m.X)!;
            left = edge.X - blockWidth;
            dy = edge.Y - widest[^1].Y;
        }
        else
        {
            var edge = desk.Count == 0 ? glasses : desk.MaxBy(m => m.X + m.Resolution.Width);
            left = edge is null ? 0 : edge.X + edge.Resolution.Width;
            dy = (edge?.Y ?? 0) - widest[0].Y;
        }

        placements.AddRange(block.Select(p => Place(p.Monitor, left + p.X, dy + p.Y)));
        if (glasses is not null)
        {
            placements.Add(glasses.IsPrimary || desk.Count == 0
                ? Place(glasses, glasses.X, glasses.Y)
                : Place(glasses, left + blockWidth, dy + widest[^1].Y));
        }

        return new DisplayLayout(DateTimeOffset.Now, placements);

        static int RowWidth(List<DisplayMonitor> row) => row.Sum(m => m.Resolution.Width);
    }

    private static IReadOnlyList<IReadOnlyList<string>> Rows(IReadOnlyList<string> names, int columns) =>
        columns > 1 ? [.. names.Chunk(columns)] : [names];

    /// <summary>
    /// The virtual screens on top of the main desk monitor, which sits centered under the lowest row, and the
    /// glasses past the right end of everything. Each row rests on what is below it, so all monitors touch as Windows wants.
    /// Null when there is no desk monitor or no virtual screen.
    /// </summary>
    private static DisplayLayout? ArrangeAbove(IReadOnlyList<DisplayMonitor> monitors, IReadOnlyList<IReadOnlyList<string>> rows, string glassesGdiName, bool overAll)
    {
        var names = rows.SelectMany(r => r).ToHashSet();
        var desk = monitors.Where(m => m.GdiDeviceName != glassesGdiName && !names.Contains(m.GdiDeviceName)).ToList();
        var glasses = monitors.FirstOrDefault(m => m.GdiDeviceName == glassesGdiName);
        var present = rows
            .Select(row => row.Select(n => monitors.FirstOrDefault(m => m.GdiDeviceName == n)).OfType<DisplayMonitor>().ToList())
            .Where(row => row.Count > 0)
            .ToList();
        if (desk.Count == 0 || present.Count == 0)
        {
            return null;
        }

        // Glasses that are the primary monitor must stay at (0,0), so the screens go above them too.
        bool glassesStay = glasses is { IsPrimary: true };
        var placements = desk.Select(m => Place(m, m.X, m.Y)).ToList();
        if (glassesStay)
        {
            placements.Add(Place(glasses!, glasses!.X, glasses.Y));
        }

        // The middle screen of the lowest row (or the seam between the two middle ones) goes over the main monitor,
        // or over the middle of the whole desk.
        var main = desk.FirstOrDefault(m => m.IsPrimary) ?? desk.MaxBy(m => (long)m.Resolution.Width * m.Resolution.Height)!;
        var lowest = present[^1];
        int half = lowest.Count / 2;
        int toMiddle = lowest.Take(half).Sum(m => m.Resolution.Width) + (lowest.Count % 2 == 1 ? lowest[half].Resolution.Width / 2 : 0);
        int deskRight = desk.Max(m => m.X + m.Resolution.Width);
        int target = overAll ? (desk.Min(m => m.X) + deskRight) / 2 : main.X + main.Resolution.Width / 2;
        int lowestLeft = target - toMiddle;
        int center = lowestLeft + Width(lowest) / 2;
        int Left(List<DisplayMonitor> row) => row == lowest ? lowestLeft : center - Width(row) / 2;
        int blockRight = present.Max(row => Left(row) + Width(row));

        MonitorPlacement? rightmost = null;
        for (int r = present.Count - 1; r >= 0; r--)
        {
            // Every screen comes down to what is below it, so the mouse also crosses from desk monitors whose tops differ.
            var row = present[r];
            var spots = new List<(DisplayMonitor Monitor, int X, int? Bottom)>(row.Count);
            int x = Left(row);
            foreach (var monitor in row)
            {
                spots.Add((monitor, x, Floor(x, monitor.Resolution.Width)));
                x += monitor.Resolution.Width;
            }

            // With nothing below, a screen lines up with the nearest one that rests on something.
            for (int i = 0; i < spots.Count; i++)
            {
                int bottom = spots[i].Bottom
                    ?? spots.Select((s, n) => (s.Bottom, Away: Math.Abs(n - i))).Where(s => s.Bottom is not null).MinBy(s => s.Away).Bottom!.Value;
                placements.Add(Place(spots[i].Monitor, spots[i].X, bottom - spots[i].Monitor.Resolution.Height));
            }

            if (x == blockRight)
            {
                rightmost ??= placements[^1];
            }
        }

        if (!glassesStay && glasses is not null && deskRight > blockRight)
        {
            // The desk reaches farther right than the screens. Above it, the glasses would catch the mouse on its way up.
            var last = desk.MaxBy(m => m.X + m.Resolution.Width)!;
            placements.Add(Place(glasses, deskRight, last.Y));
        }
        else if (!glassesStay && glasses is not null)
        {
            int beside = rightmost!.Y + rightmost.Height;
            int bottom = Math.Min(beside, Floor(blockRight, glasses.Resolution.Width) ?? beside);
            placements.Add(Place(glasses, blockRight, bottom - glasses.Resolution.Height));
        }

        return new DisplayLayout(DateTimeOffset.Now, placements);

        static int Width(List<DisplayMonitor> row) => row.Sum(m => m.Resolution.Width);

        // Highest top edge below this span; the lowest row always has the main monitor below one of its screens.
        int? Floor(int left, int width) => placements.Where(p => p.X < left + width && p.X + p.Width > left).Min(p => (int?)p.Y);
    }

    private readonly record struct PlacedRow(DisplayMonitor Monitor, int X, int Y);

    /// <summary>Width of the widest row. One row when <paramref name="columns"/> is below 2.</summary>
    private static int BlockWidth(List<DisplayMonitor> monitors, int columns)
    {
        if (monitors.Count == 0)
        {
            return 0;
        }

        if (columns <= 1 || monitors.Count <= columns)
        {
            return monitors.Sum(m => m.Resolution.Width);
        }

        return monitors.Chunk(columns).Max(row => row.Sum(m => m.Resolution.Width));
    }

    /// <summary>Rows of <paramref name="columns"/>, top row first. A short last row is centered. No gaps, so the pointer can cross.</summary>
    private static List<PlacedRow> PlaceRows(List<DisplayMonitor> monitors, int left, int top, int columns)
    {
        var placed = new List<PlacedRow>(monitors.Count);
        if (monitors.Count == 0)
        {
            return placed;
        }

        var rows = columns > 1 && monitors.Count > columns
            ? monitors.Chunk(columns).Select(c => c.ToList()).ToList()
            : [monitors.ToList()];
        int blockWidth = rows.Max(row => row.Sum(m => m.Resolution.Width));
        int y = top;
        foreach (var row in rows)
        {
            int x = left + (blockWidth - row.Sum(m => m.Resolution.Width)) / 2;
            int rowHeight = 0;
            foreach (var monitor in row)
            {
                placed.Add(new PlacedRow(monitor, x, y));
                x += monitor.Resolution.Width;
                rowHeight = Math.Max(rowHeight, monitor.Resolution.Height);
            }

            y += rowHeight;
        }

        return placed;
    }

    private static MonitorPlacement Place(DisplayMonitor m, int x, int y) =>
        new(m.DevicePath, m.EdidId, m.FriendlyName, x, y, m.Resolution.Width, m.Resolution.Height, m.RefreshHz, x == 0 && y == 0);
}
