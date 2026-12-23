using XrealScreen.Core.Abstractions;
using XrealScreen.Core.Workspace;

namespace XrealScreen.Display.Tests;

public class WorkspaceArrangementTests
{
    private static DisplayMonitor M(string gdi, string path, int x, int w, bool primary = false) =>
        new(gdi, gdi, "X", 1, path, new Resolution(w, 1080), x, 0, 60, primary, "HDMI", 1, 1);

    [Fact]
    public void VirtualMonitorsGoNextToDesk_GlassesLast()
    {
        var monitors = new[]
        {
            M("D1", "desk", 0, 1920, primary: true),
            M("G", "glasses", 1920, 1920),
            M("V1", "v1", 3840, 1920),
            M("V2", "v2", 5760, 3840),
        };

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2"], "G");
        int X(string path) => layout.Monitors.Single(m => m.DevicePath == path).X;

        Assert.Equal(0, X("desk"));
        Assert.Equal(1920, X("v1"));
        Assert.Equal(3840, X("v2"));
        Assert.Equal(7680, X("glasses"));
    }

    [Fact]
    public void GlassesPrimary_VirtualMonitorsGoLeftOfDesk_NoOverlap()
    {
        // Windows made the glasses primary (21:9): desk at -1920, glasses at 0.
        var monitors = new[]
        {
            M("D1", "desk", -1920, 1920),
            M("G", "glasses", 0, 2560, primary: true),
            M("V1", "v1", 2560, 1270),
            M("V2", "v2", 3830, 1270),
        };

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2"], "G");
        int X(string path) => layout.Monitors.Single(m => m.DevicePath == path).X;

        Assert.Equal(0, X("glasses"));
        Assert.Equal(-1920, X("desk"));
        Assert.Equal(-1920 - 2540, X("v1"));
        Assert.Equal(-1920 - 1270, X("v2"));
        var spans = layout.Monitors.Select(m => (m.X, End: m.X + m.Width)).OrderBy(s => s.X).ToList();
        for (int i = 1; i < spans.Count; i++)
        {
            Assert.True(spans[i].X >= spans[i - 1].End, "no overlapping monitors");
        }
    }

    [Fact]
    public void DeskOnTheLeftOfPrimary_IsKept()
    {
        var monitors = new[]
        {
            M("D2", "left-desk", -1920, 1920),
            M("D1", "desk", 0, 1920, primary: true),
            M("G", "glasses", 1920, 1920),
            M("V1", "v1", 3840, 1920),
        };

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1"], "G");
        Assert.Equal(-1920, layout.Monitors.Single(m => m.DevicePath == "left-desk").X);
        Assert.Equal(1920, layout.Monitors.Single(m => m.DevicePath == "v1").X);
        Assert.Equal(3840, layout.Monitors.Single(m => m.DevicePath == "glasses").X);
    }

    [Fact]
    public void PrimaryIndex_ShiftsLayoutSoThatVirtualScreenIsAtOrigin()
    {
        var monitors = new[]
        {
            M("D1", "desk", 0, 1920, primary: true),
            M("G", "glasses", 1920, 1920),
            M("V1", "v1", 3840, 1920),
            M("V2", "v2", 5760, 1920),
        };

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2"], "G", primaryIndex: 1);
        MonitorPlacement P(string path) => layout.Monitors.Single(m => m.DevicePath == path);

        Assert.Equal(0, P("v2").X);
        Assert.True(P("v2").IsPrimary);
        Assert.Single(layout.Monitors, m => m.IsPrimary);
        Assert.Equal(-3840, P("desk").X); // same order: [desk][v1][v2][glasses]
        Assert.Equal(-1920, P("v1").X);
        Assert.Equal(1920, P("glasses").X);
    }

    [Fact]
    public void Grid_SixScreens_TwoRowsOfThree_GlassesToTheRight()
    {
        var monitors = new List<DisplayMonitor> { M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 1920) };
        for (int i = 1; i <= 6; i++)
        {
            monitors.Add(M($"V{i}", $"v{i}", 4000 + i * 1920, 1920));
        }

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4", "V5", "V6"], "G", gridColumns: 3);
        MonitorPlacement P(string path) => layout.Monitors.Single(m => m.DevicePath == path);

        Assert.Equal(0, P("desk").X);
        Assert.Equal((1920, 0), (P("v1").X, P("v1").Y));
        Assert.Equal((3840, 0), (P("v2").X, P("v2").Y));
        Assert.Equal((5760, 0), (P("v3").X, P("v3").Y));
        Assert.Equal((1920, 1080), (P("v4").X, P("v4").Y));
        Assert.Equal((3840, 1080), (P("v5").X, P("v5").Y));
        Assert.Equal((5760, 1080), (P("v6").X, P("v6").Y));
        Assert.Equal((7680, 0), (P("glasses").X, P("glasses").Y));
        AssertNoOverlap(layout);
    }

    [Fact]
    public void Grid_FiveScreens_ShortRowIsCentered()
    {
        var monitors = new List<DisplayMonitor> { M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 1920) };
        for (int i = 1; i <= 5; i++)
        {
            monitors.Add(M($"V{i}", $"v{i}", 8000, 1920));
        }

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4", "V5"], "G", gridColumns: 3);
        MonitorPlacement P(string path) => layout.Monitors.Single(m => m.DevicePath == path);

        Assert.Equal(1920, P("v1").X);
        Assert.Equal(2880, P("v4").X); // centered under the top row
        Assert.Equal(4800, P("v5").X);
        Assert.Equal(1080, P("v4").Y);
        Assert.Equal(7680, P("glasses").X);
        AssertNoOverlap(layout);
    }

    [Fact]
    public void Grid_SixScreens_GlassesPrimary_SitsLeftOfTheDesk()
    {
        var monitors = new List<DisplayMonitor>
        {
            M("D1", "desk", -1920, 1920),
            M("G", "glasses", 0, 1920, primary: true),
        };
        for (int i = 1; i <= 6; i++)
        {
            monitors.Add(M($"V{i}", $"v{i}", 2000, 1920));
        }

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4", "V5", "V6"], "G", gridColumns: 3);
        MonitorPlacement P(string path) => layout.Monitors.Single(m => m.DevicePath == path);

        Assert.Equal(0, P("glasses").X);
        Assert.Equal(-1920, P("desk").X);
        Assert.Equal(-7680, P("v1").X);
        Assert.Equal(-7680, P("v4").X);
        Assert.Equal(1080, P("v4").Y);
        Assert.Equal(-3840, P("v3").X);
        AssertNoOverlap(layout);
    }

    [Fact]
    public void Arc_SixScreens_StaysOneRow()
    {
        var monitors = new List<DisplayMonitor> { M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 1920) };
        for (int i = 1; i <= 6; i++)
        {
            monitors.Add(M($"V{i}", $"v{i}", 9000, 1920));
        }

        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4", "V5", "V6"], "G");
        Assert.All(layout.Monitors, m => Assert.Equal(0, m.Y));
        Assert.Equal(1920 + 6 * 1920, layout.Monitors.Single(m => m.DevicePath == "glasses").X);
    }

    private static void AssertNoOverlap(DisplayLayout layout)
    {
        var boxes = layout.Monitors.Select(m => (m.X, m.Y, Right: m.X + m.Width, Bottom: m.Y + m.Height)).ToList();
        for (int i = 0; i < boxes.Count; i++)
        {
            for (int j = i + 1; j < boxes.Count; j++)
            {
                bool overlaps = boxes[i].X < boxes[j].Right && boxes[j].X < boxes[i].Right
                    && boxes[i].Y < boxes[j].Bottom && boxes[j].Y < boxes[i].Bottom;
                Assert.False(overlaps, $"monitors {i} and {j} overlap");
            }
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    public void PrimaryIndex_OutOfRange_KeepsPrimary(int index)
    {
        var monitors = new[] { M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 1920), M("V1", "v1", 3840, 1920) };
        var layout = WorkspaceArrangement.Arrange(monitors, ["V1"], "G", index);
        Assert.True(layout.Monitors.Single(m => m.DevicePath == "desk").IsPrimary);
    }

    [Fact]
    public void AppOpen_WindowOnTheDesk_MovesOntoTheVirtualScreen()
    {
        var screen = new System.Drawing.Rectangle(3840, 0, 1920, 1080);
        var window = new System.Drawing.Rectangle(200, 100, 800, 600);

        Assert.Equal(screen, AppOpenPlacement.ScreenAt(new System.Drawing.Point(4000, 40), [screen]));
        Assert.Null(AppOpenPlacement.ScreenAt(new System.Drawing.Point(10, 10), [screen]));
        Assert.Equal(new System.Drawing.Rectangle(3840 + 560, 240, 800, 600), AppOpenPlacement.MoveTarget(window, screen));
    }

    [Fact]
    public void AppOpen_WindowAlreadyOnTheScreen_Stays()
    {
        var screen = new System.Drawing.Rectangle(3840, 0, 1920, 1080);
        var window = new System.Drawing.Rectangle(4000, 80, 1400, 900);
        Assert.Null(AppOpenPlacement.MoveTarget(window, screen));
    }

    [Fact]
    public void AppOpen_WiderThanTheScreen_ShrinksToTheScreen()
    {
        var screen = new System.Drawing.Rectangle(0, 0, 1600, 1000);
        var window = new System.Drawing.Rectangle(100, 100, 3840, 2160);
        Assert.Equal(new System.Drawing.Rectangle(0, 0, 1600, 1000), AppOpenPlacement.MoveTarget(window, screen));
    }

    [Fact]
    public void AppOpen_ExistingDeskWindow_StaysOnTheDesk()
    {
        var virtualScreen = new System.Drawing.Rectangle(3840, 0, 1920, 1080);
        Assert.False(AppOpenPlacement.ShouldMoveNewWindow(createdAfterStart: false, buttonDown: false, virtualScreen));
        Assert.True(AppOpenPlacement.ShouldMoveNewWindow(createdAfterStart: true, buttonDown: false, virtualScreen));
        Assert.False(AppOpenPlacement.ShouldMoveNewWindow(createdAfterStart: true, buttonDown: true, virtualScreen));
        Assert.False(AppOpenPlacement.ShouldMoveNewWindow(createdAfterStart: true, buttonDown: false, null));
    }

    [Fact]
    public void Rescue_WindowOnTheDesk_Stays_WindowInTheVoid_ParksOnTheDesk()
    {
        var desk = new System.Drawing.Rectangle(0, 0, 3840, 2160);
        var virtualScreen = new System.Drawing.Rectangle(3840, 0, 1280, 1080);
        System.Drawing.Rectangle[] safe = [desk, virtualScreen];

        Assert.True(AppOpenPlacement.CenterIsInside(new System.Drawing.Rectangle(200, 100, 800, 600), safe));
        Assert.True(AppOpenPlacement.CenterIsInside(new System.Drawing.Rectangle(4000, 40, 800, 600), safe));
        Assert.False(AppOpenPlacement.CenterIsInside(new System.Drawing.Rectangle(20000, 100, 800, 600), safe));
        Assert.False(AppOpenPlacement.CenterIsInside(new System.Drawing.Rectangle(-32000, -32000, 160, 40), safe));
        Assert.Equal(new System.Drawing.Rectangle(1520, 780, 800, 600), AppOpenPlacement.ParkOnDesk(new System.Drawing.Rectangle(20000, 100, 800, 600), desk));
        Assert.Equal(new System.Drawing.Rectangle(0, 0, 1920, 1080), AppOpenPlacement.ParkOnDesk(new System.Drawing.Rectangle(9000, 0, 4000, 3000), new System.Drawing.Rectangle(0, 0, 1920, 1080)));
    }

    [Fact]
    public void PreferredDesk_RealPrimaryWins_GlassesAndVirtualAreSkipped()
    {
        DeskCandidate[] monitors =
        [
            new(IsPrimary: false, Skip: false, Area: 1920L * 1200),
            new(IsPrimary: true, Skip: false, Area: 3840L * 2160),
            new(IsPrimary: false, Skip: true, Area: 3840L * 1080),
            new(IsPrimary: false, Skip: true, Area: 1280L * 1080),
        ];
        Assert.Equal(1, AppOpenPlacement.PreferredDesk(monitors));
    }

    [Fact]
    public void PreferredDesk_WhenThePrimaryIsTheGlasses_UsesTheLargestRealMonitor()
    {
        DeskCandidate[] monitors =
        [
            new(IsPrimary: false, Skip: false, Area: 1920L * 1200),
            new(IsPrimary: true, Skip: true, Area: 3840L * 1080),
            new(IsPrimary: false, Skip: false, Area: 3840L * 2160),
        ];
        Assert.Equal(2, AppOpenPlacement.PreferredDesk(monitors));
        Assert.Equal(-1, AppOpenPlacement.PreferredDesk([new DeskCandidate(true, true, 100)]));
    }

    [Theory]
    [InlineData(100, 50, 400, 300, 3940, 50, 400, 300)] // same offset on the target
    [InlineData(1800, 900, 400, 300, 5360, 780, 400, 300)] // pushed back inside
    [InlineData(-50, 0, 2500, 1200, 3840, 0, 1920, 1080)] // shrunk to fit
    public void WindowMover_Relocate_KeepsOffsetAndFits(int x, int y, int w, int h, int ex, int ey, int ew, int eh)
    {
        var from = new System.Drawing.Rectangle(0, 0, 1920, 1080);
        var to = new System.Drawing.Rectangle(3840, 0, 1920, 1080);
        Assert.Equal(new System.Drawing.Rectangle(ex, ey, ew, eh), WindowMover.Relocate(new System.Drawing.Rectangle(x, y, w, h), from, to));
    }

    private static DisplayMonitor Sized(string gdi, int width, int height) =>
        new(gdi, gdi, "X", 1, gdi, new Resolution(width, height), 0, 0, 60, false, "HDMI", 1, 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rows_MixedSizes_EveryMonitorTouchesAndNoneOverlap(bool glassesPrimary)
    {
        var desk = M("D1", "desk", glassesPrimary ? -1920 : 0, 1920, primary: !glassesPrimary);
        var glasses = M("G", "glasses", glassesPrimary ? 0 : 1920, 1920, primary: glassesPrimary);
        DisplayMonitor[] monitors = [desk, glasses, Sized("V1", 1080, 1920), Sized("V2", 3840, 2160), Sized("V3", 1280, 720), Sized("V4", 2560, 1440)];

        // V4 above, then V3 (small), V2, V1 below it.
        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4"], "G", rows: [["V4"], ["V3", "V2", "V1"]]);
        var all = layout.Monitors;
        MonitorPlacement P(string path) => all.Single(m => m.DevicePath == path);

        Assert.Equal(6, all.Count);
        Assert.True(P("V3").X < P("V2").X && P("V2").X < P("V1").X);
        Assert.Equal(P("V2").Y, P("V4").Y + 1440);
        Assert.Equal((desk.X, desk.Y), (P("desk").X, P("desk").Y));
        Assert.Equal(glassesPrimary, P("glasses") is { X: 0, Y: 0 });

        AssertOneDesktop(all);
    }

    [Fact]
    public void Rows_PrimaryVirtualScreen_MovesToTheOrigin()
    {
        DisplayMonitor[] monitors = [M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 1920), Sized("V1", 1920, 1080), Sized("V2", 2560, 1440)];
        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2"], "G", primaryIndex: 1, rows: [["V2"], ["V1"]]);

        var primary = Assert.Single(layout.Monitors, m => m.IsPrimary);
        Assert.Equal(("V2", 0, 0), (primary.DevicePath, primary.X, primary.Y));
    }

    [Fact]
    public void Above_MainMonitorSitsUnderTheMiddleScreen_GlassesAtTheRight()
    {
        DisplayMonitor[] monitors = [M("D1", "desk", 0, 1920, primary: true), M("G", "glasses", 1920, 3840), Sized("V1", 1900, 1060), Sized("V2", 1900, 1060), Sized("V3", 1900, 1060)];
        var layout = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3"], "G", side: DeskSide.Above);
        (int X, int Y) At(string path) => layout.Monitors.Where(m => m.DevicePath == path).Select(m => (m.X, m.Y)).Single();

        Assert.Equal((0, 0), At("desk"));
        Assert.Equal((-1890, -1060), At("V1"));
        Assert.Equal((10, -1060), At("V2"));
        Assert.Equal((1910, -1060), At("V3"));
        Assert.Equal((3810, -1080), At("glasses"));
        Assert.Equal("desk", Assert.Single(layout.Monitors, m => m.IsPrimary).DevicePath);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(3, false, false)]
    [InlineData(3, true, false)]
    [InlineData(0, false, true)]
    [InlineData(3, false, true)]
    [InlineData(3, true, true)]
    public void Above_MixedSizes_EveryMonitorTouchesAndNoneOverlap(int columns, bool glassesPrimary, bool secondDesk)
    {
        List<DisplayMonitor> monitors =
        [
            M("D1", "desk", glassesPrimary ? -1920 : 0, 1920, primary: !glassesPrimary),
            M("G", "glasses", glassesPrimary ? 0 : 1920, 3840, primary: glassesPrimary),
            Sized("V1", 1280, 720), Sized("V2", 1920, 1080), Sized("V3", 1080, 1920), Sized("V4", 3840, 2160), Sized("V5", 2560, 1440),
        ];
        if (secondDesk)
        {
            // A tall monitor left of the main one, reaching higher than it.
            monitors.Add(M("D2", "desk2", glassesPrimary ? -3120 : -1200, 1200) with { Y = -400, Resolution = new Resolution(1200, 1920) });
        }

        var all = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3", "V4", "V5"], "G", gridColumns: columns, side: DeskSide.Above).Monitors;

        Assert.Equal(monitors.Count, all.Count);
        AssertOneDesktop(all);
        Assert.All(all.Where(m => m.DevicePath.StartsWith('V')), v => Assert.True(v.Y + v.Height <= 0));
    }

    [Theory]
    [InlineData(DeskSide.Above, 10)] // middle screen over the main monitor, one to its left
    [InlineData(DeskSide.AboveAll, 1930)] // one screen over each monitor
    public void MainMonitorLeftmost_GlassesNeverSitAboveADeskMonitor(DeskSide side, int middleX)
    {
        DisplayMonitor[] monitors =
        [
            M("D1", "main", 0, 1920, primary: true), M("D2", "middle", 1920, 1920), M("D3", "right", 3840, 1920),
            M("G", "glasses", 5760, 3840), Sized("V1", 1900, 1060), Sized("V2", 1900, 1060), Sized("V3", 1900, 1060),
        ];
        var all = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3"], "G", side: side).Monitors;

        AssertOneDesktop(all);
        Assert.Equal((middleX, -1060), all.Where(m => m.DevicePath == "V2").Select(m => (m.X, m.Y)).Single());
        Assert.Equal((5760, 0), all.Where(m => m.DevicePath == "glasses").Select(m => (m.X, m.Y)).Single());
    }

    [Fact]
    public void Above_WithoutADeskMonitor_StaysBesideTheGlasses()
    {
        DisplayMonitor[] monitors = [M("G", "glasses", 0, 3840, primary: true), Sized("V1", 1920, 1080)];
        var above = WorkspaceArrangement.Arrange(monitors, ["V1"], "G", side: DeskSide.Above);
        Assert.Equal(WorkspaceArrangement.Arrange(monitors, ["V1"], "G").Monitors, above.Monitors);
    }

    [Theory]
    [InlineData(1080, 0, 1080, 0)] // three equal monitors in a row
    [InlineData(1440, -360, 1440, -360)] // taller side monitors, bottoms aligned
    [InlineData(1920, -500, 1080, 200)] // portrait-height left, lower right
    public void Above_ThreeDeskMonitors_EachHasAScreenOnTop(int leftHeight, int leftTop, int rightHeight, int rightTop)
    {
        DisplayMonitor[] monitors =
        [
            M("D2", "left", -1920, 1920) with { Y = leftTop, Resolution = new Resolution(1920, leftHeight) },
            M("D1", "main", 0, 1920, primary: true),
            M("D3", "right", 1920, 1920) with { Y = rightTop, Resolution = new Resolution(1920, rightHeight) },
            M("G", "glasses", 3840, 3840),
            Sized("V1", 1900, 1060), Sized("V2", 1900, 1060), Sized("V3", 1900, 1060),
        ];
        var all = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3"], "G", side: DeskSide.Above).Monitors;
        MonitorPlacement P(string path) => all.Single(m => m.DevicePath == path);

        AssertOneDesktop(all);
        Assert.Equal(P("main").Y, P("V2").Y + 1060);
        Assert.Equal(leftTop, P("V1").Y + 1060);
        Assert.True(P("glasses").X >= P("V3").X + 1900);
        Assert.Equal((-1920, leftTop), (P("left").X, P("left").Y));
        Assert.Equal((0, 0), (P("main").X, P("main").Y));
        Assert.Equal((1920, rightTop), (P("right").X, P("right").Y));
    }

    [Fact]
    public void Above_DeskMonitorOverTheMainOne_ScreensGoOnTopOfIt()
    {
        DisplayMonitor[] monitors =
        [
            M("D1", "main", 0, 1920, primary: true), M("D2", "upper", 0, 1920) with { Y = -1080 }, M("D3", "right", 1920, 1920),
            M("G", "glasses", 3840, 3840), Sized("V1", 1900, 1060), Sized("V2", 1900, 1060), Sized("V3", 1900, 1060),
        ];
        var all = WorkspaceArrangement.Arrange(monitors, ["V1", "V2", "V3"], "G", side: DeskSide.Above).Monitors;

        AssertOneDesktop(all);
        Assert.Equal(-1080, all.Where(m => m.DevicePath == "V2").Select(m => m.Y + m.Height).Single());
    }

    /// <summary>Windows needs one connected desktop without overlaps.</summary>
    private static void AssertOneDesktop(IReadOnlyList<MonitorPlacement> all)
    {
        for (int a = 0; a < all.Count; a++)
        {
            for (int b = a + 1; b < all.Count; b++)
            {
                Assert.False(Overlap(all[a].X, all[a].Width, all[b].X, all[b].Width) > 0 && Overlap(all[a].Y, all[a].Height, all[b].Y, all[b].Height) > 0, $"{all[a].DevicePath} overlaps {all[b].DevicePath}");
            }
        }

        // Walk from the first monitor over shared edges.
        var reached = new HashSet<MonitorPlacement> { all[0] };
        while (all.FirstOrDefault(m => !reached.Contains(m) && reached.Any(r => Touch(r, m))) is { } next)
        {
            reached.Add(next);
        }

        Assert.Equal(all.Count, reached.Count);

        static int Overlap(int a, int aSize, int b, int bSize) => Math.Min(a + aSize, b + bSize) - Math.Max(a, b);

        static bool Touch(MonitorPlacement a, MonitorPlacement b)
        {
            int x = Overlap(a.X, a.Width, b.X, b.Width), y = Overlap(a.Y, a.Height, b.Y, b.Height);
            return (x == 0 && y > 0) || (y == 0 && x > 0);
        }
    }
}
