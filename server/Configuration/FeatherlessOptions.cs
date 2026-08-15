namespace Breakpoint.Server.Configuration;

public sealed class FeatherlessOptions
{
    public const string SectionName = "Featherless";

    public string BaseUrl { get; set; } = "https://api.featherless.ai/v1/";

    public string ApiKey { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Retries on top of the first attempt, for 429 / 5xx / transport errors.</summary>
    public int MaxRetries { get; set; } = 2;

    public RoleModels Models { get; set; } = new();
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
