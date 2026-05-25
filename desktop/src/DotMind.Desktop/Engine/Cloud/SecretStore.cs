// DPAPI-backed credential vault.
//
// Stores small JSON blobs (API keys, liblouis path, AI provider routing)
// encrypted with the current Windows user's DPAPI scope. The cipher file is
// unportable on purpose — copy it to another machine or user account and it
// stops decrypting, which is the desired property for secrets.
//
// Schema (current):
//   {
//     "providers": { "anthropic": { api_key, model_fast, model_smart }, "gemini": { ... } },
//     "task_routes": { "layout": "anthropic", "proofread": "anthropic", "image": "anthropic" },
//     "liblouis_dir": "...",
//     "auto_proofread": false,
//     "interface_language": "uz"
//   }
//
// Migration from the v1 shape (top-level claude_api_key + claude_model_fast +
// claude_model_smart) happens transparently on Load() — we read the old keys
// and seed providers["anthropic"] from them, then drop them on the next Save.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AppSecrets
{
    [JsonPropertyName("providers")]
    public Dictionary<string, ProviderSecrets> Providers { get; set; } = new();

    [JsonPropertyName("task_routes")]
    public TaskRoutes TaskRoutes { get; set; } = new();

    /// <summary>
    /// Folder containing liblouis.dll and the tables/ subdirectory. When null,
    /// the C# fallback braille engine is used.
    /// </summary>
    [JsonPropertyName("liblouis_dir")]
    public string? LiblouisDir { get; set; }

    /// <summary>
    /// When true, proofread suggestions are applied without asking. When false,
    /// the report is returned and the UI shows a diff for accept/reject.
    /// </summary>
    [JsonPropertyName("auto_proofread")]
    public bool AutoProofread { get; set; } = false;

    /// <summary>
    /// UI language code: "uz" (default), "en", or "ru". Read at startup by
    /// LocalEngine and pushed into Localization.Strings.Current.
    /// </summary>
    [JsonPropertyName("interface_language")]
    public string InterfaceLanguage { get; set; } = "uz";

    /// <summary>Convenience accessor used by the rest of the app and tests.</summary>
    public ProviderSecrets GetOrAddProvider(string providerId)
    {
        if (!Providers.TryGetValue(providerId, out var p))
        {
            p = new ProviderSecrets();
            Providers[providerId] = p;
        }
        return p;
    }
}

public sealed class ProviderSecrets
{
    [JsonPropertyName("api_key")]
    public string? ApiKey { get; set; }

    [JsonPropertyName("model_fast")]
    public string ModelFast { get; set; } = "";

    [JsonPropertyName("model_smart")]
    public string ModelSmart { get; set; } = "";

    /// <summary>
    /// Optional user-set daily request cap. AiUsageMonitor warns before the
    /// next call when the cap is reached. null = no user cap (built-in
    /// free-tier limit may still apply).
    /// </summary>
    [JsonPropertyName("daily_request_limit")]
    public int? DailyRequestLimit { get; set; }

    /// <summary>Optional user-set daily input-token cap. null = no user cap.</summary>
    [JsonPropertyName("daily_token_limit")]
    public int? DailyTokenLimit { get; set; }
}

public sealed class TaskRoutes
{
    [JsonPropertyName("layout")]    public string Layout { get; set; }    = "anthropic";
    [JsonPropertyName("proofread")] public string Proofread { get; set; } = "anthropic";
    [JsonPropertyName("image")]     public string Image { get; set; }     = "anthropic";

    public string GetForTask(AiTask task) => task switch
    {
        AiTask.Layout    => Layout,
        AiTask.Proofread => Proofread,
        AiTask.Image     => Image,
        _ => Layout,
    };
}

public sealed class SecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DotMind/v1/secrets");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>Default model names per known provider. Used when secrets are blank.</summary>
    private static readonly Dictionary<string, (string Fast, string Smart)> Defaults = new()
    {
        ["anthropic"] = ("claude-sonnet-4-6",  "claude-opus-4-7"),
        ["gemini"]    = ("gemini-2.5-flash",   "gemini-2.5-pro"),
        ["openai"]    = ("gpt-4o-mini",        "gpt-4o"),
        ["deepseek"]  = ("deepseek-chat",      "deepseek-reasoner"),
    };

    private readonly string _path;
    private AppSecrets _cache;

    public SecretStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "secrets.bin");
        _cache = Load();
    }

    public AppSecrets Get() => _cache;

    /// <summary>Provider ids the app knows about, for the Settings UI.</summary>
    public static IReadOnlyList<string> KnownProviderIds => Defaults.Keys.ToArray();

    public static (string Fast, string Smart) DefaultModelsFor(string providerId) =>
        Defaults.TryGetValue(providerId, out var d) ? d : ("", "");

    public void Save(AppSecrets secrets)
    {
        SeedDefaults(secrets);
        var json = JsonSerializer.SerializeToUtf8Bytes(secrets, Json);
        var cipher = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_path, cipher);
        _cache = secrets;
    }

    private AppSecrets Load()
    {
        if (!File.Exists(_path))
        {
            var fresh = new AppSecrets();
            SeedDefaults(fresh);
            return fresh;
        }
        try
        {
            var cipher = File.ReadAllBytes(_path);
            var json = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
            var secrets = ParseWithMigration(json);
            SeedDefaults(secrets);
            return secrets;
        }
        catch
        {
            // Cipher tampered with or written under a different user — reset.
            var reset = new AppSecrets();
            SeedDefaults(reset);
            return reset;
        }
    }

    /// <summary>
    /// Parse the decrypted JSON, accepting either the current schema or the
    /// v1 shape (top-level claude_api_key + claude_model_*).
    /// </summary>
    private static AppSecrets ParseWithMigration(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Common fields
        var secrets = new AppSecrets
        {
            LiblouisDir = root.TryGetProperty("liblouis_dir", out var ld) && ld.ValueKind == JsonValueKind.String
                ? ld.GetString() : null,
            AutoProofread = root.TryGetProperty("auto_proofread", out var ap) && ap.ValueKind == JsonValueKind.True,
            InterfaceLanguage = root.TryGetProperty("interface_language", out var il) && il.ValueKind == JsonValueKind.String
                ? il.GetString() ?? "uz" : "uz",
        };

        // New shape
        if (root.TryGetProperty("providers", out var providersEl) && providersEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in providersEl.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                secrets.Providers[entry.Name] = new ProviderSecrets
                {
                    ApiKey = entry.Value.TryGetProperty("api_key", out var k) && k.ValueKind == JsonValueKind.String
                        ? k.GetString() : null,
                    ModelFast = entry.Value.TryGetProperty("model_fast", out var f) && f.ValueKind == JsonValueKind.String
                        ? f.GetString() ?? "" : "",
                    ModelSmart = entry.Value.TryGetProperty("model_smart", out var s) && s.ValueKind == JsonValueKind.String
                        ? s.GetString() ?? "" : "",
                    DailyRequestLimit = entry.Value.TryGetProperty("daily_request_limit", out var drl) && drl.ValueKind == JsonValueKind.Number
                        ? drl.GetInt32() : null,
                    DailyTokenLimit = entry.Value.TryGetProperty("daily_token_limit", out var dtl) && dtl.ValueKind == JsonValueKind.Number
                        ? dtl.GetInt32() : null,
                };
            }
        }

        if (root.TryGetProperty("task_routes", out var routesEl) && routesEl.ValueKind == JsonValueKind.Object)
        {
            if (routesEl.TryGetProperty("layout",    out var l) && l.ValueKind == JsonValueKind.String) secrets.TaskRoutes.Layout    = l.GetString() ?? "anthropic";
            if (routesEl.TryGetProperty("proofread", out var p) && p.ValueKind == JsonValueKind.String) secrets.TaskRoutes.Proofread = p.GetString() ?? "anthropic";
            if (routesEl.TryGetProperty("image",     out var i) && i.ValueKind == JsonValueKind.String) secrets.TaskRoutes.Image     = i.GetString() ?? "anthropic";
        }

        // v1 migration — if no providers were defined, pull claude_api_key etc. into anthropic.
        if (secrets.Providers.Count == 0
            || (secrets.Providers.TryGetValue("anthropic", out var existing) && string.IsNullOrEmpty(existing.ApiKey)))
        {
            var legacyKey   = root.TryGetProperty("claude_api_key",     out var ck) && ck.ValueKind == JsonValueKind.String ? ck.GetString() : null;
            var legacyFast  = root.TryGetProperty("claude_model_fast",  out var cf) && cf.ValueKind == JsonValueKind.String ? cf.GetString() : null;
            var legacySmart = root.TryGetProperty("claude_model_smart", out var cs) && cs.ValueKind == JsonValueKind.String ? cs.GetString() : null;
            if (!string.IsNullOrEmpty(legacyKey) || !string.IsNullOrEmpty(legacyFast) || !string.IsNullOrEmpty(legacySmart))
            {
                var anthropic = secrets.GetOrAddProvider("anthropic");
                if (string.IsNullOrEmpty(anthropic.ApiKey) && !string.IsNullOrEmpty(legacyKey)) anthropic.ApiKey = legacyKey;
                if (string.IsNullOrEmpty(anthropic.ModelFast)  && !string.IsNullOrEmpty(legacyFast))  anthropic.ModelFast  = legacyFast!;
                if (string.IsNullOrEmpty(anthropic.ModelSmart) && !string.IsNullOrEmpty(legacySmart)) anthropic.ModelSmart = legacySmart!;
            }
        }

        return secrets;
    }

    /// <summary>Ensure every known provider has at least default model names.</summary>
    private static void SeedDefaults(AppSecrets secrets)
    {
        foreach (var (id, (fast, smart)) in Defaults)
        {
            var p = secrets.GetOrAddProvider(id);
            if (string.IsNullOrWhiteSpace(p.ModelFast))  p.ModelFast  = fast;
            if (string.IsNullOrWhiteSpace(p.ModelSmart)) p.ModelSmart = smart;
        }
    }
}
