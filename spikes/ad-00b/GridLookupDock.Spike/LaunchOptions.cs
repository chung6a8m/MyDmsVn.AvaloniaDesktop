using System.Globalization;
using Avalonia.Controls;

namespace GridLookupDock.Spike;

public enum GridFixture { Stress, Sales }

public sealed record LaunchOptions(DataGridVisualLayoutMode Renderer, CultureInfo EditorCulture, string? Report,
    GridFixture Fixture = GridFixture.Sales, int Rows = 100)
{
    public static LaunchOptions Default { get; } =
        new(DataGridVisualLayoutMode.Nested, CultureInfo.GetCultureInfo("vi-VN"), null);

    public static LaunchOptions Parse(string[] args)
    {
        var options = Default;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (key is not ("--renderer" or "--editor-culture" or "--native-probe" or "--fixture" or "--rows"))
                throw new ArgumentException($"Unknown option: {key}");
            if (!seen.Add(key))
                throw new ArgumentException($"Duplicate option: {key}");
            if (++i == args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for {key}");
            var value = args[i];
            options = key switch
            {
                "--fixture" => options with { Fixture = value switch
                {
                    "stress" => GridFixture.Stress,
                    "sales" => GridFixture.Sales,
                    _ => throw new ArgumentException("--fixture requires stress or sales")
                } },
                "--renderer" => options with { Renderer = value switch
                {
                    "nested" => DataGridVisualLayoutMode.Nested,
                    _ => throw new ArgumentException("--renderer requires nested; AD-00D uses the official ProDataGrid package.")
                } },
                "--rows" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rows)
                    && rows is >= 1 and <= 10_000 => options with { Rows = rows },
                "--rows" => throw new ArgumentException("--rows requires an integer from 1 to 10000"),
                "--editor-culture" when value is "vi-VN" or "en-US" =>
                    options with { EditorCulture = CultureInfo.GetCultureInfo(value) },
                "--editor-culture" => throw new ArgumentException("--editor-culture requires vi-VN or en-US"),
                _ => options with { Report = Path.GetFullPath(value) }
            };
        }
        return options;
    }
}
