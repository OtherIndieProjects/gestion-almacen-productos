using System.Net;
using System.Net.Http.Json;
using GestionAlmacenProductos.Shared.Logi;
using Xunit;

namespace GestionAlmacenProductos.Shared.Tests;

public sealed class IdempotencyKeyTests
{
    [Fact]
    public async Task PostInventoryCountAsync_sends_IdempotencyKey_header()
    {
        string? seenKey = null;
        var handler = new CaptureHandler(req =>
        {
            if (req.Headers.TryGetValues("Idempotency-Key", out var values))
                seenKey = values.FirstOrDefault();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { }),
            };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:5088/") };
        var client = new LogiClient(http);
        client.Configure("http://127.0.0.1:5088");
        client.RestoreSession(
            "http://127.0.0.1:5088",
            "test-access",
            "test-refresh",
            "tester",
            Guid.NewGuid(),
            "Tester");

        // Mark claims so Can* helpers don't matter; PostInventoryCountAsync doesn't check them.
        await client.PostInventoryCountAsync(Guid.Parse("11111111-1111-1111-1111-111111111111"));

        Assert.False(string.IsNullOrWhiteSpace(seenKey));
        Assert.Equal(32, seenKey!.Length); // Guid "N"
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public CaptureHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
            _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(_respond(request));
    }
}
