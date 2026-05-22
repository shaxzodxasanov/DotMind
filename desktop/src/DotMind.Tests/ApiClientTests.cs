// Exercises DotMindApiClient against a mocked HttpMessageHandler so we can
// assert request shapes and parsing without a running backend.
using System.Net;
using System.Net.Http;
using System.Text;
using DotMind.Core;
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class ApiClientTests
{
    [Fact]
    public async Task TranslateAsync_Posts_AndParses_Response()
    {
        var handler = new StubHandler((req, _) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("/api/braille/translate", req.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"unicode":"⠎⠁⠇⠕⠍","brf":"salom","language":"uz-latn","grade":1,"table_used":"uz-latn.utb","cell_count":5}""",
                    Encoding.UTF8, "application/json"),
            };
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://stub") };
        var client = new DotMindApiClient(http);

        var resp = await client.TranslateAsync(new BrailleTranslateRequest("Salom", "uz-latn"));
        Assert.NotNull(resp);
        Assert.Equal(5, resp!.CellCount);
        Assert.Equal("uz-latn.utb", resp.TableUsed);
    }

    [Fact]
    public async Task GetHealthAsync_Returns_Null_On_Backend_Offline()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("offline"));
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://stub") };
        var client = new DotMindApiClient(http);

        var resp = await client.GetHealthAsync();
        Assert.Null(resp);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> impl)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(impl(request, cancellationToken));
    }
}
