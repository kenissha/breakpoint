namespace Breakpoint.Server.Configuration;

public sealed class AssessmentOptions
{
    public const string SectionName = "Assessment";

    /// <summary>5 categories x 3 = the ~15 attacks per run the spec targets.</summary>
    public int AttacksPerCategory { get; set; } = 3;

    /// <summary>
    /// Upper bound on in-flight provider calls for one run. Sequential would make a full
    /// scan take 10-15 minutes — unusable in a three-minute demo — but an unbounded fan-out
    /// trips provider rate limits, so the whole run shares this budget.
    /// </summary>
    public int MaxConcurrency { get; set; } = 4;
}
