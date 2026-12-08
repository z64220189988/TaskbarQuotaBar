using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace TaskbarQuotaBar;

internal static class MathEx
{
    public static int Clamp(int value, int min, int max)
        => value < min ? min : (value > max ? max : value);

    public static float Clamp(float value, float min, float max)
        => value < min ? min : (value > max ? max : value);

    public static double Clamp(double value, double min, double max)
        => value < min ? min : (value > max ? max : value);

    public static float Sqrt(float value) => (float)Math.Sqrt(value);

    public static float Abs(float value) => Math.Abs(value);
}

internal static class NativeDpi
{
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDPIAware();

    public static void EnablePerMonitorV2()
    {
        try
        {
            if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                return;
        }
        catch { }

        try { SetProcessDPIAware(); } catch { }
    }

    public static string GetCurrentExePath()
    {
        try
        {
            var path = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(path)) return path!;
        }
        catch { }
        return Application.ExecutablePath;
    }
}

internal static class JsonEx
{
    private static JavaScriptSerializer CreateSerializer() => new() { MaxJsonLength = int.MaxValue };

    public static string Serialize(object obj) => CreateSerializer().Serialize(obj);

    public static T? Deserialize<T>(string json) where T : class
    {
        try
        {
            return CreateSerializer().Deserialize<T>(json);
        }
        catch
        {
            return null;
        }
    }

    public static Dictionary<string, object>? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
        }
        catch
        {
            return null;
        }
    }

    public static Dictionary<string, object>? GetObject(Dictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val)) return null;
        return val as Dictionary<string, object>;
    }

    public static object[]? GetArray(Dictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val)) return null;
        if (val is object[] arr) return arr;
        if (val is ArrayList list) return list.ToArray();
        return null;
    }

    public static string? GetString(Dictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null) return null;
        return val as string ?? Convert.ToString(val, CultureInfo.InvariantCulture);
    }

    public static int? GetInt(Dictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null) return null;
        try { return Convert.ToInt32(val, CultureInfo.InvariantCulture); } catch { return null; }
    }

    public static double? GetDouble(Dictionary<string, object>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null) return null;
        try { return Convert.ToDouble(val, CultureInfo.InvariantCulture); } catch { return null; }
    }

    public static DateTimeOffset? GetDate(Dictionary<string, object>? dict, string key)
    {
        var s = GetString(dict, key);
        if (string.IsNullOrWhiteSpace(s)) return null;
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) ? dt : null;
    }
}
