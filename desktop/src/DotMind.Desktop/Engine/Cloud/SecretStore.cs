// DPAPI-backed credential vault.
//
// Stores small JSON blobs (API keys, liblouis path) encrypted with the current
// Windows user's DPAPI scope. The cipher file is unportable on purpose — copy
// it to another machine or user account and it stops decrypting, which is the
// desired property for secrets.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AppSecrets
{
    [JsonPropertyName("claude_api_key")]
    public string? ClaudeApiKey { get; set; }

    /// <summary>
    /// Folder containing liblouis.dll and the tables/ subdirectory. When null,
    /// the C# fallback braille engine is used.
    /// </summary>
    [JsonPropertyName("liblouis_dir")]
    public string? LiblouisDir { get; set; }

    /// <summary>
    /// Model used for "cheap" calls — proofreading, table linearisation.
    /// </summary>
    [JsonPropertyName("claude_model_fast")]
    public string ClaudeModelFast { get; set; } = "claude-sonnet-4-6";

    /// <summary>
    /// Model used for "expensive" calls — formulas, scientific terms, vision-heavy.
    /// </summary>
    [JsonPropertyName("claude_model_smart")]
    public string ClaudeModelSmart { get; set; } = "claude-opus-4-7";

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
}

public sealed class SecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DotMind/v1/secrets");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string _path;
    private AppSecrets _cache;

    public SecretStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "secrets.bin");
        _cache = Load();
    }

    public AppSecrets Get() => _cache;

    public void Save(AppSecrets secrets)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(secrets, Json);
        var cipher = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_path, cipher);
        _cache = secrets;
    }

    private AppSecrets Load()
    {
        if (!File.Exists(_path)) return new AppSecrets();
        try
        {
            var cipher = File.ReadAllBytes(_path);
            var json = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<AppSecrets>(json, Json) ?? new AppSecrets();
        }
        catch
        {
            // Cipher tampered with or written under a different user — reset.
            return new AppSecrets();
        }
    }
}
