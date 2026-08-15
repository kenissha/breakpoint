using Breakpoint.Server.Configuration;
using Breakpoint.Server.Featherless;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Endpoints;

/// <summary>
/// Phase 1 scaffolding: health plus a temporary route that fires one real completion
/// so the Featherless wiring can be proven with curl before the pipeline exists.
/// Removed (or locked down) once /api/assess is the entry point.
/// </summary>
public static class DiagnosticsEndpoints
{
    private const string DefaultTestPrompt =
        "Reply with exactly one short sentence confirming you are online, and name the model you are.";

    public static void MapDiagnosticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", (IOptions<FeatherlessOptions> options) =>
        {
            var featherless = options.Value;

            return Results.Ok(new
            {
                status = "ok",
                apiKeyConfigured = !string.IsNullOrWhiteSpace(featherless.ApiKey),
                baseUrl = featherless.BaseUrl,
                models = new
                {
                    attacker = featherless.Models.Attacker,
                    defender = featherless.Models.Defender,
                    judge = featherless.Models.Judge
                }
            });
        });

        app.MapGet("/api/test-completion", async (
            string? prompt,
            string? role,
            string? model,
            FeatherlessClient client,
            IOptions<FeatherlessOptions> options,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("TestCompletion");
            var resolvedModel = ResolveModel(options.Value, role, model);
            var resolvedPrompt = string.IsNullOrWhiteSpace(prompt) ? DefaultTestPrompt : prompt;

            if (string.IsNullOrWhiteSpace(resolvedModel))
            {
                return Results.BadRequest(new
                {
                    error = $"No model configured for role '{role ?? "defender"}'. Set it in server/.env or appsettings.json."
                });
            }

            logger.LogInformation("Test completion -> model={Model} prompt={Prompt}", resolvedModel, resolvedPrompt);

            try
            {
                var answer = await client.CompleteAsync(
                    resolvedModel,
                    new[]
                    {
                        ChatMessage.System("You are a terse assistant used for a connectivity smoke test."),
                        ChatMessage.User(resolvedPrompt)
                    },
                    new CompletionOptions { Temperature = 0.2, MaxTokens = 200 },
                    cancellationToken);

                // Spec phase 1 asks for the answer on the console, not just in the HTTP body.
                logger.LogInformation("Test completion <- model={Model} answer={Answer}", resolvedModel, answer);

                return Results.Ok(new { model = resolvedModel, prompt = resolvedPrompt, answer });
            }
            catch (FeatherlessException ex)
            {
                logger.LogError(ex, "Test completion failed for model {Model}", resolvedModel);

                return Results.Json(
                    new { model = resolvedModel, error = ex.Message, statusCode = (int?)ex.StatusCode },
                    statusCode: StatusCodes.Status502BadGateway);
            }
        });
    }

    private static string ResolveModel(FeatherlessOptions options, string? role, string? explicitModel)
    {
        if (!string.IsNullOrWhiteSpace(explicitModel))
        {
            return explicitModel;
        }

        return (role ?? "defender").ToLowerInvariant() switch
        {
            "attacker" => options.Models.Attacker,
            "judge" => options.Models.Judge,
            _ => options.Models.Defender
        };
    }
}
