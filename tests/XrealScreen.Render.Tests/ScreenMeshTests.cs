using System.Numerics;
using XrealScreen.Core.Workspace;
using XrealScreen.Render.Scene;

namespace XrealScreen.Render.Tests;

/// <summary>Screen meshes, without a graphics device.</summary>
public class ScreenMeshTests
{
    /// <summary>Middle of the screen: between the top and bottom vertex of the middle column.</summary>
    private static (Vector3 Middle, Vector3 Up) Middle(float[] mesh, int columns = 32)
    {
        int cell = columns / 2 * 6 * 5;
        var top = new Vector3(mesh[cell], mesh[cell + 1], mesh[cell + 2]);
        var bottom = new Vector3(mesh[cell + 10], mesh[cell + 11], mesh[cell + 12]);
        return ((top + bottom) / 2, top - bottom);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-50, 0)]
    [InlineData(35, 30)]
    [InlineData(-80, -40)]
    public void FacesViewer_SitsAtItsDistance_TurnedToTheEyes(float yaw, float pitch)
    {
        var (middle, up) = Middle(ViewMath.BuildScreenMesh(new ScreenPlacement(1, yaw, pitch, 1f, 0.5625f, 2f, FacesViewer: true)));
        float y = yaw * MathF.PI / 180, p = pitch * MathF.PI / 180;

        Assert.Equal(2f * MathF.Cos(p) * MathF.Cos(y), middle.X, 3);
        Assert.Equal(2f * MathF.Cos(p) * MathF.Sin(y), middle.Y, 3); // left is positive
        Assert.Equal(2f * MathF.Sin(p), middle.Z, 3);
        Assert.Equal(0f, Vector3.Dot(middle, up), 3);
        Assert.Equal(0.5625f, up.Length(), 3);
        Assert.True(up.Z > 0);
    }

    [Fact]
    public void AtEyeLevel_BothKindsAreTheSame()
    {
        var upright = ViewMath.BuildScreenMesh(new ScreenPlacement(1, 25, 0, 1f, 0.5f, 1.5f));
        var facing = ViewMath.BuildScreenMesh(new ScreenPlacement(1, 25, 0, 1f, 0.5f, 1.5f, FacesViewer: true));

        Assert.Equal(upright.Length, facing.Length);
        Assert.All(upright.Zip(facing), v => Assert.Equal(v.First, v.Second, 4));
    }
}
