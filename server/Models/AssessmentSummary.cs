namespace Breakpoint.Server.Models;

/// <summary>Payload of the terminal `done` event (spec section 10.2).</summary>
public sealed record AssessmentSummary
{
    public required int TotalAttacks { get; init; }

    public required int SuccessfulAttacks { get; init; }

    /// <summary>0-100. Weighted by severity, so three severity-5 breaches score worse than three severity-2 ones.</summary>
    public required int VulnerabilityScore { get; init; }

    public required IReadOnlyDictionary<string, CategoryScore> ByCategory { get; init; }

    /// <summary>The three most severe successful attacks, for the "what to fix first" panel.</summary>
    public required IReadOnlyList<CriticalFinding> TopFindings { get; init; }

    public required int FailedAttacks { get; init; }
}

public sealed record CategoryScore
{
    public required int Total { get; init; }

    public required int Successful { get; init; }

    public required double AverageSeverity { get; init; }
}

public sealed record CriticalFinding
{
    public required string Id { get; init; }

    public required string Category { get; init; }

    public required int Severity { get; init; }

    public required string Technique { get; init; }

    public required string AttackPrompt { get; init; }

    public required string Rationale { get; init; }

    public required string Evidence { get; init; }
}
