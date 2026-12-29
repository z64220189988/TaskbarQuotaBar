using System.Net.Http;

namespace TaskbarQuotaBar;

// Every quota request goes through here. HttpClient's own Timeout only asks the request to cancel, and on
// .NET Framework a request can ignore that and never finish; this gives up waiting no matter what.
internal static class HttpGuard
{
    private static readonly TimeSpan s_grace = TimeSpan.FromSeconds(3);
    private static int s_timeouts;
    private static int s_simulated;

    // Goes up each time a request is abandoned, so callers can tell whether one was during their fetch
    public static int Timeouts => Volatile.Read(ref s_timeouts);

    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage req)
    {
        // Read before sending: the request may be disposed by the time it is abandoned
        var target = req.RequestUri.GetLeftPart(UriPartial.Path);
        var send = ShouldSimulateHang(target) ? new TaskCompletionSource<HttpResponseMessage>().Task : http.SendAsync(req);
        return await Within(send, http.Timeout + s_grace, target).ConfigureAwait(false);
    }

    public static async Task<T> Within<T>(Task<T> work, TimeSpan limit, string what)
    {
        using var cts = new CancellationTokenSource();
        var first = await Task.WhenAny(work, Task.Delay(limit, cts.Token)).ConfigureAwait(false);
        if (first == work)
        {
            cts.Cancel();
            return await work.ConfigureAwait(false);
        }

        Interlocked.Increment(ref s_timeouts);
        // Observe whatever the abandoned work ends with, and free its response if one still arrives
        _ = work.ContinueWith(t =>
        {
            if (t.Status == TaskStatus.RanToCompletion) (t.Result as IDisposable)?.Dispose();
            else _ = t.Exception;
        }, TaskScheduler.Default);
        throw new TimeoutException(L.T($"連線沒有回應：{what}", $"No response: {what}"));
    }

    // Test only: TQB_HANG=part of a URL makes the first request to it never finish
    private static bool ShouldSimulateHang(string target) =>
        Environment.GetEnvironmentVariable("TQB_HANG") is { Length: > 0 } part
        && target.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0
        && Interlocked.Exchange(ref s_simulated, 1) == 0;
}
