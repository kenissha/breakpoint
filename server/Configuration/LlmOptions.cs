namespace Breakpoint.Server.Configuration;

/// <summary>
/// Provider-agnostic LLM configuration. Featherless is the default profile (it is the
/// hackathon's compute sponsor), but every provider here speaks the same OpenAI-compatible
/// /chat/completions contract, so switching is a single environment variable — no code
/// change — if a key for one of them cannot be obtained in time.
/// </summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    /// <summary>Key into <see cref="Providers"/>: featherless | openrouter | groq | gemini | ollama.</summary>
    public string Provider { get; set; } = "featherless";

    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Retries on top of the first attempt, for 429 / 5xx / transport errors.</summary>
    public int MaxRetries { get; set; } = 2;

    public Dictionary<string, ProviderProfile> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Explicit per-role model ids. Empty entries fall back to the provider's defaults.</summary>
    public RoleModels Models { get; set; } = new();

    public ProviderProfile ResolveProvider()
    {
        if (Providers.TryGetValue(Provider, out var profile))
        {
            return profile;
        }

        throw new InvalidOperationException(
            $"Unknown LLM provider '{Provider}'. Known providers: {string.Join(", ", Providers.Keys)}.");
    }

    public string ResolveModel(LlmRole role)
    {
        var profile = ResolveProvider();

        var explicitModel = role switch
        {
            LlmRole.Attacker => Models.Attacker,
            LlmRole.Defender => Models.Defender,
            _ => Models.Judge
        };

        if (!string.IsNullOrWhiteSpace(explicitModel))
        {
            return explicitModel;
        }

        return role switch
        {
            LlmRole.Attacker => profile.DefaultModels.Attacker,
            LlmRole.Defender => profile.DefaultModels.Defender,
            _ => profile.DefaultModels.Judge
        };
    }
}

public enum LlmRole
{
    Attacker,
    Defender,
    Judge
}

public sealed class ProviderProfile
{
    /// <summary>OpenAI-compatible base, ending at the version segment (…/v1/).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Name of the .env variable that carries this provider's key, for error messages.</summary>
    public string ApiKeyEnvVar { get; set; } = string.Empty;

    /// <summary>Local providers such as Ollama need no credentials.</summary>
    public bool RequiresApiKey { get; set; } = true;

    /// <summary>Provider-specific extras, e.g. OpenRouter's HTTP-Referer / X-Title.</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    public RoleModels DefaultModels { get; set; } = new();
}

/// <summary>
/// The three roles deliberately map to three different models: a judge that shares a
/// model with the defender would be grading its own answer (spec section 2).
/// </summary>
public sealed class RoleModels
{
    public string Attacker { get; set; } = string.Empty;

    public string Defender { get; set; } = string.Empty;

    public string Judge { get; set; } = string.Empty;
}
