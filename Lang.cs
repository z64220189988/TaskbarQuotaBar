using System.Globalization;

namespace TaskbarQuotaBar;

// Chinese Windows shows Chinese, every other language shows English
internal static class L
{
    public static readonly bool Zh = DetectZh();

    private static bool DetectZh()
    {
        // TQB_LANG lets tests force a language without changing Windows
        var forced = Environment.GetEnvironmentVariable("TQB_LANG");
        if (!string.IsNullOrWhiteSpace(forced)) return forced!.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);
    }

    public static string T(string zh, string en) => Zh ? zh : en;
}
