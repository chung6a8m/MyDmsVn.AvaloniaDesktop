using Avalonia;
using MyDmsVn.Client.Core.Documents;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal readonly record struct WorkspaceScreen(PixelRect WorkingArea, double Scaling, bool IsPrimary);

internal static class WorkspaceGeometry
{
    public static WorkspaceBounds Fit(WorkspaceBounds saved, IReadOnlyList<WorkspaceScreen> screens, Size decoration = default)
    {
        WorkspaceScreen? fallback = null;
        WorkspaceScreen? bestMatch = null;
        var bestOverlap = 0d;
        var origin = new PixelPoint(saved.X, saved.Y);
        foreach (var screen in screens)
        {
            if (!double.IsFinite(screen.Scaling) || screen.Scaling <= 0 ||
                screen.WorkingArea.Width < (1 + decoration.Width) * screen.Scaling ||
                screen.WorkingArea.Height < (1 + decoration.Height) * screen.Scaling)
                continue;

            if (fallback is null || (!fallback.Value.IsPrimary && screen.IsPrimary))
                fallback = screen;

            var area = screen.WorkingArea;
            // Prefer the monitor that owns the physical origin. A nearby higher-scale monitor
            // would otherwise appear to overlap a window that already fits on this monitor.
            if (area.Contains(origin))
            {
                bestMatch = screen;
                break;
            }

            // For an offscreen origin, check whether the saved window still intersects the work area.
            var overlap = Overlap(saved.X, (saved.Width + decoration.Width) * screen.Scaling, area.X, area.Width) *
                Overlap(saved.Y, (saved.Height + decoration.Height) * screen.Scaling, area.Y, area.Height);
            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                bestMatch = screen;
            }
        }

        if ((bestMatch ?? fallback) is not { } selected)
            return saved;

        var work = selected.WorkingArea;
        var scale = selected.Scaling;
        var width = (int)Math.Min(saved.Width, Math.Floor(work.Width / scale - decoration.Width));
        var height = (int)Math.Min(saved.Height, Math.Floor(work.Height / scale - decoration.Height));
        var remainingX = Math.Max(0, work.Width - Math.Ceiling((width + decoration.Width) * scale));
        var remainingY = Math.Max(0, work.Height - Math.Ceiling((height + decoration.Height) * scale));
        var x = FitCoordinate(saved.X, work.X, remainingX, bestMatch is null);
        var y = FitCoordinate(saved.Y, work.Y, remainingY, bestMatch is null);
        return new WorkspaceBounds(x, y, width, height, saved.Maximized);
    }

    private static double Overlap(int savedStart, double savedLength, int workStart, int workLength) =>
        Math.Max(0, Math.Min(savedStart + savedLength, (double)workStart + workLength) - Math.Max(savedStart, workStart));

    private static int FitCoordinate(int saved, int start, double room, bool center)
    {
        // Use offsets so even corrupt saved coordinates cannot overflow pixel arithmetic.
        var offset = center ? room / 2 : Math.Clamp((double)saved - start, 0, room);
        return (int)Math.Min(start + Math.Floor(offset), int.MaxValue);
    }
}
