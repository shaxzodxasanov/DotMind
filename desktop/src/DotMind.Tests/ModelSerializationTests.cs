// Round-trips the shared DTOs through System.Text.Json with snake_case so the
// desktop and FastAPI agree on the wire format.
using System.Text.Json;
using DotMind.Core;
using Xunit;

namespace DotMind.Tests;

public sealed class ModelSerializationTests
{
    [Fact]
    public void HealthResponse_Deserialises_FromSnakeCase()
    {
        var json = """
        {
          "status":"ok","version":"0.1.0","env":"development",
          "integrations":{
            "ai":{"name":"stub","live":false},
            "ocr":{"name":"stub","live":false},
            "braille":{"engine":"liblouis","live":true,"bundled_tables":["uz-latn.utb","uz-cyrl.utb"]}
          },
          "languages":["uz-latn","uz-cyrl","en-us-g1","en-us-g2","math"]
        }
        """;

        var resp = JsonSerializer.Deserialize<HealthResponse>(json, JsonContext.Default);
        Assert.NotNull(resp);
        Assert.Equal("ok", resp!.Status);
        Assert.True(resp.Integrations.Braille.Live);
        Assert.Contains("uz-latn", resp.Languages);
    }

    [Fact]
    public void BrailleTranslateRequest_Serialises_FromCamelCase()
    {
        var req = new BrailleTranslateRequest("Salom Dunyo", "uz-latn", 1);
        var json = JsonSerializer.Serialize(req, JsonContext.Default);
        Assert.Contains("\"text\":\"Salom Dunyo\"", json);
        Assert.Contains("\"language\":\"uz-latn\"", json);
        Assert.Contains("\"grade\":1", json);
    }
}
