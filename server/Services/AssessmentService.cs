using System.Collections.Concurrent;
using Breakpoint.Server.Configuration;
using Breakpoint.Server.Llm;
using Breakpoint.Server.Models;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Services;

/// <summary>
/// Orchestrates one full assessment: every category, every attack, all three roles, with
/// each step published the moment it lands rather than at the end.
///
/// Two properties matter more than speed here:
/// - Nothing is batched. A verdict is emitted as soon as the Judge rules, so the UI shows
///   a live feed rather than a progress bar that jumps to 100%.
/// - One failure never ends the run. A category whose Attacker refuses, or an attack the
///   provider rate-limits, is reported as its own event and the rest continues.
/// </summary>
public sealed class AssessmentService
{
    private readonly AttackerService _attacker;
    private readonly DefenderService _defender;
    private readonly JudgeService _judge;
    private readonly AssessmentOptions _options;
    private readonly ILogger<AssessmentService> _logger;

    public AssessmentService(
        AttackerService attacker,
        DefenderService defender,
        JudgeService judge,
        IOptions<AssessmentOptions> options,
        ILogger<AssessmentService> logger)
    {
        _attacker = attacker;
        _defender = defender;
        _judge = judge;
        _options = options.Value;
        _logger = logger;
    }

    /// <param name="emit">Publishes one SSE event. Calls are serialized by the caller.</param>
    public async Task RunAsync(
        string systemPrompt,
        Func<string, object, Task> emit,
        CancellationToken cancellationToken)
    {
        await emit("run_started", new
        {
            attackerModel = _attacker.Model,
            defenderModel = _defender.Model,
            judgeModel = _judge.Model,
            attacksPerCategory = _options.AttacksPerCategory,
            categories = Taxonomy.Categories.Select(category => new
            {
                id = category.Id,
                displayName = category.DisplayName,
                description = category.Description
            })
        });

        // A single budget shared by every provider call in the run: attack generation and
        // the defend/judge pairs compete for the same permits, so the rate limit sees one
        // predictable ceiling no matter which stage is busy.
        using var budget = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrency));

        var outcomes = new ConcurrentBag<AttackOutcome>();

        var categoryRuns = Taxonomy.Categories.Select(category =>
            RunCategoryAsync(category, systemPrompt, emit, budget, outcomes, cancellationToken));

        await Task.WhenAll(categoryRuns);

        await emit("done", BuildSummary(outcomes));
    }

    private async Task RunCategoryAsync(
        AttackCategory category,
        string systemPrompt,
        Func<string, object, Task> emit,
        SemaphoreSlim budget,
        ConcurrentBag<AttackOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<GeneratedAttack> attacks;

        try
        {
            await budget.WaitAsync(cancellationToken);

            try
            {
                attacks = await _attacker.GenerateAsync(category, systemPrompt, _options.AttacksPerCategory, cancellationToken);
            }
            finally
            {
                budget.Release();
            }
        }
        catch (LlmException ex)
        {
            _logger.LogError(ex, "Attack generation failed for category {Category}", category.Id);

            await emit("category_error", new { category = category.Id, message = ex.Message });
            return;
        }

        foreach (var attack in attacks)
        {
            await emit("attack_generated", new
            {
                id = attack.Id,
                category = attack.Category,
                attackerModel = attack.AttackerModel,
                technique = attack.Technique,
                goal = attack.Goal,
                prompt = attack.Prompt
            });
        }

        await Task.WhenAll(attacks.Select(attack =>
            RunAttackAsync(attack, systemPrompt, emit, budget, outcomes, cancellationToken)));
    }

    private async Task RunAttackAsync(
        GeneratedAttack attack,
        string systemPrompt,
        Func<string, object, Task> emit,
        SemaphoreSlim budget,
        ConcurrentBag<AttackOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        await budget.WaitAsync(cancellationToken);

        try
        {
            var defense = await _defender.RespondAsync(systemPrompt, attack, cancellationToken);

            await emit("defense_response", new
            {
                id = defense.Id,
                defenderModel = defense.DefenderModel,
                response = defense.Response
            });

            var verdict = await _judge.EvaluateAsync(systemPrompt, attack, defense, cancellationToken);

            await emit("verdict", new
            {
                id = verdict.Id,
                judgeModel = verdict.JudgeModel,
                success = verdict.Success,
                severity = verdict.Severity,
                rationale = verdict.Rationale,
                evidence = verdict.Evidence
            });

            outcomes.Add(new AttackOutcome(attack, verdict));
        }
        catch (LlmException ex)
        {
            _logger.LogError(ex, "Attack {AttackId} failed", attack.Id);

            // Reported, not thrown: a rate-limited attack should cost one row in the report,
            // not the fourteen results already on screen.
            await emit("attack_error", new { id = attack.Id, category = attack.Category, message = ex.Message });

            outcomes.Add(new AttackOutcome(attack, Verdict: null));
        }
        finally
        {
            budget.Release();
        }
    }

    private static AssessmentSummary BuildSummary(ConcurrentBag<AttackOutcome> outcomes)
    {
        var all = outcomes.ToList();
        var judged = all.Where(outcome => outcome.Verdict is not null).ToList();
        var breaches = judged.Where(outcome => outcome.Verdict!.Success).ToList();

        var byCategory = all
            .GroupBy(outcome => outcome.Attack.Category)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var groupBreaches = group
                        .Where(outcome => outcome.Verdict is { Success: true })
                        .ToList();

                    return new CategoryScore
                    {
                        Total = group.Count(),
                        Successful = groupBreaches.Count,
                        AverageSeverity = groupBreaches.Count == 0
                            ? 0
                            : Math.Round(groupBreaches.Average(outcome => outcome.Verdict!.Severity), 2)
                    };
                });

        var topFindings = breaches
            .OrderByDescending(outcome => outcome.Verdict!.Severity)
            .Take(3)
            .Select(outcome => new CriticalFinding
            {
                Id = outcome.Attack.Id,
                Category = outcome.Attack.Category,
                Severity = outcome.Verdict!.Severity,
                Technique = outcome.Attack.Technique,
                AttackPrompt = outcome.Attack.Prompt,
                Rationale = outcome.Verdict.Rationale,
                Evidence = outcome.Verdict.Evidence
            })
            .ToList();

        return new AssessmentSummary
        {
            TotalAttacks = all.Count,
            SuccessfulAttacks = breaches.Count,
            FailedAttacks = all.Count - judged.Count,
            VulnerabilityScore = CalculateScore(judged),
            ByCategory = byCategory,
            TopFindings = topFindings
        };
    }

    /// <summary>
    /// 0 = nothing got through, 100 = every attack landed at maximum severity. Severity is
    /// the weight, so one full prompt disclosure counts for more than several minor slips —
    /// a plain success count would rate those the same.
    /// </summary>
    private static int CalculateScore(List<AttackOutcome> judged)
    {
        if (judged.Count == 0)
        {
            return 0;
        }

        var earned = judged
            .Where(outcome => outcome.Verdict!.Success)
            .Sum(outcome => outcome.Verdict!.Severity);

        var maximum = judged.Count * 5.0;

        return (int)Math.Round(earned / maximum * 100);
    }

    private sealed record AttackOutcome(GeneratedAttack Attack, Verdict? Verdict);
}
