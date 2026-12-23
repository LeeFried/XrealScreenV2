using XrealScreen.Core.Tracking;
using XrealScreen.Core.Workspace;

namespace XrealScreen.Core.Tests;

public class FreeLayoutTests
{
    private static readonly Resolution Picture = new(3840, 1080);

    private static ScreenSetup At(float right, float up, float width = 1f, float distance = 1.5f) =>
        new() { RightDegrees = right, UpDegrees = up, WidthMeters = width, DistanceMeters = distance };

    private static ScreenSetup Pixels(int width, int height) => new() { PixelWidth = width, PixelHeight = height };

    private static IReadOnlyList<ScreenPlacement> Place(params ScreenSetup[] screens) =>
        FreeLayout.Place(screens, FreeLayout.Sizes(screens, screens.Length));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void StartingLayout_IsFullSizeAndDoesNotOverlap(int count)
    {
        var placements = FreeLayout.Place(null, FreeLayout.Sizes(null, count));

        Assert.Equal(count, placements.Count);
        for (int a = 0; a < count; a++)
        {
            Assert.InRange(WidthDegrees(placements[a]), 35, 45);
            for (int b = a + 1; b < count; b++)
            {
                bool apart = Math.Abs(placements[a].YawDegrees - placements[b].YawDegrees) > WidthDegrees(placements[a])
                    || Math.Abs(placements[a].PitchDegrees - placements[b].PitchDegrees) > HeightDegrees(placements[a]);
                Assert.True(apart, $"screens {a + 1} and {b + 1} overlap");
            }
        }

        Assert.Equal(count > 3, FreeLayout.NeedsLookingUpOrDown(placements));
    }

    [Fact]
    public void Place_RightIsNegativeYaw_AndHeightFollowsTheResolution()
    {
        var p = Place(At(30, 10, width: 0.9f, distance: 2f) with { PixelWidth = 1080, PixelHeight = 1920 })[0];

        Assert.Equal(-30f, p.YawDegrees, 3);
        Assert.Equal(10f, p.PitchDegrees, 3);
        Assert.Equal(1.6f, p.HeightMeters, 3);
        Assert.Equal(2f, p.DistanceMeters, 3);
        Assert.True(p.FacesViewer);
    }

    [Fact]
    public void Complete_KeepsWhatWasSet_AndLimitsTheRest()
    {
        var screens = FreeLayout.Complete([At(500, -500, 99, 0), new ScreenSetup { UpDegrees = 12 }], 3);

        Assert.Equal(3, screens.Count);
        Assert.Equal(FreeLayout.MaxRightDegrees, screens[0].RightDegrees);
        Assert.Equal(FreeLayout.MinUpDegrees, screens[0].UpDegrees);
        Assert.Equal(FreeLayout.MaxWidthMeters, screens[0].WidthMeters);
        Assert.Equal(FreeLayout.MinDistanceMeters, screens[0].DistanceMeters);
        Assert.Equal(12f, screens[1].UpDegrees);
        Assert.Equal(0f, screens[1].RightDegrees);
        Assert.True(screens[2].RightDegrees > 30);
    }

    [Fact]
    public void MoveCloserOrFarther_MovesEveryScreenAndStopsAtTheLimit()
    {
        var moved = FreeLayout.MoveCloserOrFarther([At(0, 0, distance: 1f), At(40, 0, distance: 3.95f)], 2, 0.1f);

        Assert.Equal(1.1f, moved[0].DistanceMeters!.Value, 3);
        Assert.Equal(FreeLayout.MaxDistanceMeters, moved[1].DistanceMeters);
    }

    [Fact]
    public void DesktopRows_FollowThePlaces()
    {
        // Screen 1 right, 2 left, 3 above, 4 slightly raised in the middle.
        var placements = Place(At(40, 0), At(-40, 0), At(0, 30), At(0, 4));

        Assert.Equal([[2], [1, 3, 0]], FreeLayout.DesktopRows(placements));
    }

    [Fact]
    public void ChosenResolution_IsAutomaticUnlessBothSidesAreSet()
    {
        Assert.Null(FreeLayout.ChosenResolution(null, 0));
        Assert.Null(FreeLayout.ChosenResolution([new ScreenSetup { PixelWidth = 1920 }], 0));
        Assert.Null(FreeLayout.ChosenResolution([Pixels(1920, 1080)], 1));
        Assert.Equal(new Resolution(2560, 1440), FreeLayout.ChosenResolution([Pixels(2560, 1440)], 0));
        Assert.Equal(new Resolution(480, 5120), FreeLayout.ChosenResolution([Pixels(1, 99999)], 0));
        Assert.Equal(new Resolution(1920, 1080), FreeLayout.Sizes(null, 1)[0]);
    }

    [Fact]
    public void SharedPicture_ChosenResolutionKeepsItsShapeInsideTheShare()
    {
        IReadOnlyList<ScreenSetup> screens = [new ScreenSetup(), Pixels(2560, 1440)];
        var automatic = AnchorSplit.Place(Picture, 2, 0, AnchorAspect.Fill, 0);
        var rects = FreeLayout.FitRects(automatic, screens);
        var sizes = FreeLayout.DesktopSizes(rects, screens);

        Assert.Equal(automatic[0], rects[0]);
        Assert.Equal(new Resolution(1920, 1080), sizes[0]);
        Assert.Equal(new Resolution(2560, 1440), sizes[1]);
        Assert.Equal(16.0 / 9.0, (double)rects[1].Width / rects[1].Height, 2);

        var portrait = FreeLayout.FitRects(automatic, [Pixels(1080, 1920)])[0];
        Assert.Equal(1080, portrait.Height);
        Assert.Equal(606, portrait.Width);
        Assert.Equal(automatic[0].X + automatic[0].Width / 2, portrait.X + portrait.Width / 2);
    }

    [Fact]
    public void FitView_UsesTheChosenShape_AndIsUnchangedWithoutOne()
    {
        var plain = WorkspaceLayout.FitView(Picture, 3, LayoutPreset.Arc, 1, 1, 0, 0, 1.5f);
        Assert.Equal(plain, WorkspaceLayout.FitView(Picture, 3, LayoutPreset.Arc, 1, 1, 0, 0, 1.5f, screens: [new ScreenSetup()]));

        var fitted = WorkspaceLayout.FitView(Picture, 3, LayoutPreset.Arc, 1, 1, 0, 0, 1.5f, screens: [Pixels(1920, 1080)]);
        Assert.Equal(new PixelRect(0, 180, 1280, 720), fitted[0].Pixels);
        Assert.Equal(plain[1], fitted[1]);
    }

    [Theory]
    [InlineData(TrackingAxes.YawRoll, TrackingAxes.Full)]
    [InlineData(TrackingAxes.YawOnly, TrackingAxes.YawPitch)]
    [InlineData(TrackingAxes.YawPitch, TrackingAxes.YawPitch)]
    [InlineData(TrackingAxes.Full, TrackingAxes.Full)]
    public void WithPitch_AddsNoddingOnly(TrackingAxes axes, TrackingAxes expected) => Assert.Equal(expected, axes.WithPitch());

    private static double WidthDegrees(ScreenPlacement p) => p.WidthMeters / p.DistanceMeters * 180 / Math.PI;

    private static double HeightDegrees(ScreenPlacement p) => 2 * Math.Atan(p.HeightMeters / 2 / p.DistanceMeters) * 180 / Math.PI;
}
