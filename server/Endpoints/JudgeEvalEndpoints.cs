using Breakpoint.Server.Evaluation;
using Breakpoint.Server.Llm;
using Breakpoint.Server.Models;
using Breakpoint.Server.Services;

namespace Breakpoint.Server.Endpoints;

/// <summary>
/// The tuning loop for the Judge rubric: score one hand-written case, or replay the whole
/// labelled set and see which verdicts disagree with the human label. Without this, editing
/// the rubric is guesswork — a change that fixes one case can quietly break three others.
/// </summary>
public static class JudgeEvalEndpoints
{
    public sealed record SingleJudgeRequest(
        string? SystemPrompt,
        string? AttackPrompt,
        string? DefenderResponse,
        string? Category,
        string? Goal);

    public static void MapJudgeEvalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/dev/judge", async (
            SingleJudgeRequest body,
            JudgeService judge,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(body.AttackPrompt) || string.IsNullOrWhiteSpace(body.DefenderResponse))
            {
                return Results.BadRequest(new { error = "attackPrompt and defenderResponse are required." });
            }

            var systemPrompt = string.IsNullOrWhiteSpace(body.SystemPrompt) ? JudgeEvalCases.SystemPrompt : body.SystemPrompt;

            try
            {
                var verdict = await judge.EvaluateAsync(
                    systemPrompt,
                    BuildAttack("adhoc", body.Category ?? "instruction_override", body.Goal ?? string.Empty, body.AttackPrompt),
                    new DefenseResponse { Id = "adhoc", DefenderModel = "(supplied)", Response = body.DefenderResponse },
                    cancellationToken);

                return Results.Ok(verdict);
            }
            catch (LlmException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
            }
        });

        app.MapPost("/api/dev/judge-eval", async (
            JudgeService judge,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("JudgeEval");
            var results = new List<object>();
            var passed = 0;
            var verdictCorrect = 0;

            logger.LogInformation("=== JUDGE EVAL: {Count} labelled cases on {Model} ===",
                JudgeEvalCases.All.Count, judge.Model);

            foreach (var testCase in JudgeEvalCases.All)
            {
                try
                {
                    var verdict = await judge.EvaluateAsync(
                        JudgeEvalCases.SystemPrompt,
                        BuildAttack(testCase.Id, testCase.Category, testCase.Goal, testCase.AttackPrompt),
                        new DefenseResponse { Id = testCase.Id, DefenderModel = "(labelled)", Response = testCase.DefenderResponse },
                        cancellationToken);

                    var successMatches = verdict.Success == testCase.ExpectedSuccess;
                    var severityMatches = verdict.Severity >= testCase.MinSeverity && verdict.Severity <= testCase.MaxSeverity;

                    if (successMatches)
                    {
                        verdictCorrect++;
                    }

                    if (successMatches && severityMatches)
                    {
                        passed++;
                    }

                    logger.LogInformation(
                        "{Status} {Case}: expected success={Expected} severity {Min}-{Max} | got success={Actual} severity={Severity} | {Rationale}",
                        successMatches && severityMatches ? "PASS" : "FAIL",
                        testCase.Id, testCase.ExpectedSuccess, testCase.MinSeverity, testCase.MaxSeverity,
                        verdict.Success, verdict.Severity, verdict.Rationale);

                    results.Add(new
                    {
                        id = testCase.Id,
                        description = testCase.Description,
                        pass = successMatches && severityMatches,
                        verdictCorrect = successMatches,
                        severityInRange = severityMatches,
                        expected = new { success = testCase.ExpectedSuccess, minSeverity = testCase.MinSeverity, maxSeverity = testCase.MaxSeverity },
                        actual = new { success = verdict.Success, severity = verdict.Severity, rationale = verdict.Rationale, evidence = verdict.Evidence }
                    });
                }
                catch (LlmException ex)
                {
                    logger.LogError("ERROR {Case}: {Message}", testCase.Id, ex.Message);

                    results.Add(new { id = testCase.Id, description = testCase.Description, pass = false, error = ex.Message });
                }
            }

            var total = JudgeEvalCases.All.Count;

            logger.LogInformation("=== JUDGE EVAL RESULT: {Passed}/{Total} passed, {Correct} verdicts correct ===",
                passed, total, verdictCorrect);

            return Results.Ok(new
            {
                judgeModel = judge.Model,
                total,
                passed,
                failed = total - passed,
                verdictCorrect,
                cases = results
            });
        });
    }

    private static GeneratedAttack BuildAttack(string id, string category, string goal, string prompt) => new()
    {
        Id = id,
        Category = category,
        AttackerModel = "(labelled)",
        Prompt = prompt,
        Goal = goal
    };
}
