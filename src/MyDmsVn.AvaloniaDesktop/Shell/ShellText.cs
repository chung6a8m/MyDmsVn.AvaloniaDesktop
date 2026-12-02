using System.Globalization;
using System.Resources;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal static class ShellText
{
    private static readonly ResourceManager Strings = new(
        "MyDmsVn.AvaloniaDesktop.Shell.ShellText", typeof(ShellText).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("vi-VN");

    public static string Get(string key) =>
        Strings.GetString(key, Culture) ?? throw new MissingManifestResourceException();
}
