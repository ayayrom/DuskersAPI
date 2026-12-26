using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

static partial class PackageTests
{
    private sealed class TestSource(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(respond(++Calls));
    }

    private static async Task TestDownloads()
    {
        byte[] expected = "pinned"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(expected));
        HttpResponseMessage Ok() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(expected) };
        static HttpResponseMessage Busy(int seconds) => new(HttpStatusCode.ServiceUnavailable)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds)) }
        };

        async Task Verify(Func<int, HttpResponseMessage> respond, Type? failure, params int[] delays)
        {
            var source = new TestSource(respond);
            using var client = new HttpClient(source);
            var waits = new List<TimeSpan>();
            try
            {
                var loaded = await PackageDownload.Fetch(client, "fixture", hash, "https://example.invalid/file",
                    wait => { waits.Add(wait); return Task.CompletedTask; });
                if (failure != null || !loaded.SequenceEqual(expected)) throw new Exception("Accepted a bad download.");
            }
            catch (Exception error) when (error.GetType() == failure) { }
            if (source.Calls != delays.Length + 1 || !waits.SequenceEqual(delays.Select(s => TimeSpan.FromSeconds(s))))
                throw new Exception("Incorrect download attempts or backoff.");
        }

        await Verify(_ => Ok(), null);
        await Verify(n => n == 1 ? Busy(4) : Ok(), null, 4);
        await Verify(n => n switch
        {
            1 => throw new HttpRequestException(HttpRequestError.ConnectionError),
            2 => throw new TaskCanceledException("Timeout", new TimeoutException()),
            _ => Ok()
        }, null, 1, 2);
        await Verify(_ => new(HttpStatusCode.ServiceUnavailable), typeof(HttpRequestException), 1, 2);
        await Verify(_ => Busy(60), typeof(HttpRequestException));
        await Verify(_ => new(HttpStatusCode.NotFound), typeof(HttpRequestException));
        await Verify(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) }, typeof(InvalidDataException));
        await Verify(n => n == 1 ? Busy(0) : new(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) },
            typeof(InvalidDataException), 1);
        Console.WriteLine("Bounded download retries, server delays and checksum rejection passed.");
    }
}
