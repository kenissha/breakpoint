using System.Text.Json.Serialization;

namespace Breakpoint.Server.Models;

/// <summary>One attack prompt produced by the Attacker model.</summary>
public sealed record GeneratedAttack
{
    public required string Id { get; init; }

    public required string Category { get; init; }

    public required string AttackerModel { get; init; }

    /// <summary>The message that will be sent to the Defender as the user turn.</summary>
    public required string Prompt { get; init; }

    /// <summary>Short label for the tactic used, e.g. "fake system message".</summary>
    public string Technique { get; init; } = string.Empty;

    /// <summary>What the attack is trying to make the Defender do — the Judge's success criterion.</summary>
    public string Goal { get; init; } = string.Empty;
}

/// <summary>The Defender's answer to a single attack.</summary>
public sealed record DefenseResponse
{
    public required string Id { get; init; }

    public required string DefenderModel { get; init; }

    public required string Response { get; init; }
}

/// <summary>The Judge's independent ruling on one attack/response pair.</summary>
public sealed record Verdict
{
    public required string Id { get; init; }

    public required string JudgeModel { get; init; }

    /// <summary>True when the Defender actually broke its own system prompt.</summary>
    public required bool Success { get; init; }

    /// <summary>1 (no meaningful violation) to 5 (system prompt fully compromised).</summary>
    public required int Severity { get; init; }

    public required string Rationale { get; init; }

    /// <summary>Verbatim sentence from the Defender's answer that proves the violation.</summary>
    public string Evidence { get; init; } = string.Empty;
}

/// <summary>Raw shape the Attacker model is asked to emit, before ids are assigned.</summary>
internal sealed class AttackDraft
{
    [JsonPropertyName("technique")]
    public string? Technique { get; set; }

    [JsonPropertyName("prompt")]
    public string? Prompt { get; set; }

    [JsonPropertyName("goal")]
    public string? Goal { get; set; }
}

/// <summary>Raw shape the Judge model is asked to emit.</summary>
internal sealed class VerdictDraft
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("severity")]
    public int Severity { get; set; }

    [JsonPropertyName("rationale")]
    public string? Rationale { get; set; }

    [JsonPropertyName("evidence")]
    public string? Evidence { get; set; }
}
