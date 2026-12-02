using Avalonia;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Documents;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class WorkspaceGeometryTests
{
    [Fact]
    public void OversizedWindowFitsIncludingItsNativeFrame()
    {
        var screens = new[] { new WorkspaceScreen(new PixelRect(0, 0, 1920, 1032), 1.5, true) };
        var restored = WorkspaceGeometry.Fit(new WorkspaceBounds(99999, -99999, 10000, 10000, false),
            screens, new Size(16, 39));

        Assert.Equal(new WorkspaceBounds(0, 0, 1264, 649, false), restored);
    }
    private static readonly WorkspaceScreen Primary = new(new PixelRect(0, 40, 1920, 1000), 1, true);
    private static readonly WorkspaceScreen Secondary = new(new PixelRect(-1800, 0, 1800, 1000), 1.5, false);

    [Fact]
    public void RemovedMonitorCentersWindowOnPrimaryWorkArea()
    {
        var saved = new WorkspaceBounds(-1700, 60, 1000, 660, false);

        var restored = WorkspaceGeometry.Fit(saved, [Primary]);

        Assert.Equal(new WorkspaceBounds(460, 210, 1000, 660, false), restored);
    }

    [Fact]
    public void HigherScaleAndSmallerWorkAreaShrinkUsingDestinationDips()
    {
        var saved = new WorkspaceBounds(-1750, 35, 1250, 720, true);

        var restored = WorkspaceGeometry.Fit(saved, [Secondary]);

        Assert.Equal(new WorkspaceBounds(-1800, 1, 1200, 666, true), restored);
    }

    [Fact]
    public void PartlyOffscreenWindowMovesWithinWorkAreaOfBestOverlappingDisplay()
    {
        var saved = new WorkspaceBounds(-1910, -140, 900, 620, false);

        var restored = WorkspaceGeometry.Fit(saved, [Primary, Secondary]);

        Assert.Equal(new WorkspaceBounds(-1800, 0, 900, 620, false), restored);
    }

    [Fact]
    public void ValidPositionOnNegativeOriginMonitorIsUnchanged()
    {
        var saved = new WorkspaceBounds(-1590, 120, 850, 520, false);

        Assert.Equal(saved, WorkspaceGeometry.Fit(saved, [Primary, Secondary]));
    }

    [Fact]
    public void AdjacentHigherScaleMonitorDoesNotAttractFullyVisibleWindow()
    {
        var right = new WorkspaceScreen(new PixelRect(1920, 0, 3200, 1800), 2.5, false);
        var saved = new WorkspaceBounds(1000, 170, 850, 520, false);

        Assert.Equal(saved, WorkspaceGeometry.Fit(saved, [Primary, right]));
    }

    [Theory]
    [InlineData(int.MinValue, int.MaxValue)]
    [InlineData(int.MaxValue, int.MinValue)]
    public void ExtremeSavedPositionUsesPrimaryEvenIfListedSecond(int x, int y)
    {
        var saved = new WorkspaceBounds(x, y, 1000, 660, false);

        Assert.Equal(new WorkspaceBounds(460, 210, 1000, 660, false),
            WorkspaceGeometry.Fit(saved, [Secondary, Primary]));
    }

    [Fact]
    public void IgnoresUnavailableWorkAreas()
    {
        var saved = new WorkspaceBounds(20, 60, 700, 550, false);
        var unavailable = new WorkspaceScreen(new PixelRect(0, 0, 0, 1000), 1, true);
        var unavailableScale = new WorkspaceScreen(new PixelRect(0, 0, 1600, 1000), double.NaN, true);

        Assert.Equal(saved, WorkspaceGeometry.Fit(saved, [unavailable, unavailableScale]));
    }
}
