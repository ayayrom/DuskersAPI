using System.Net;

internal static class PackageDownload
{
    private static bool Temporary(Exception error) => error switch
    {
        OperationCanceledException { InnerException: TimeoutException } => true,
        HttpRequestException { StatusCode: null } request => request.HttpRequestError is
            HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.ResponseEnded,
        HttpRequestException request => request.StatusCode is HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout,
        _ => false
    };

    // Retry one GET, never an entire build. Leave bad pins and invalid cache entries visible.
    internal static async Task<byte[]> Fetch(HttpClient http, string file, string hash, string url,
        Func<TimeSpan, Task>? delay = null)
    {
        delay ??= Task.Delay;
        Console.WriteLine($"Downloading {file}.");
        for (int attempt = 1; ; attempt++)
        {
            var wait = TimeSpan.FromSeconds(attempt);
            try
            {
                using var response = await http.GetAsync(url);
                if (!response.IsSuccessStatusCode && response.Headers.RetryAfter is { } retry)
                {
                    var requested = retry.Delta ?? retry.Date - DateTimeOffset.UtcNow;
                    if (requested > wait) wait = requested.Value;
                }
                response.EnsureSuccessStatusCode();
                return PackageSet.Verified(file, await response.Content.ReadAsByteArrayAsync(), hash);
            }
            catch (Exception error) when (attempt < 3 && wait <= TimeSpan.FromSeconds(30) && Temporary(error))
            {
                Console.WriteLine($"Retrying {file} in {wait.TotalSeconds:0.##}s after attempt {attempt} failed. {error.Message}");
            }
            await delay(wait);
        }
    }
}
