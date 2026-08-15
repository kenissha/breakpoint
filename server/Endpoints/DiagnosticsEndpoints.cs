using Breakpoint.Server.Configuration;
using Breakpoint.Server.Llm;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Endpoints;

/// <summary>
/// Phase 1 scaffolding: health, a model-catalogue lookup for verifying configured ids,
/// and a temporary route that fires one real completion so the provider wiring can be
/// proven with curl before the pipeline exists.
/// </summary>
public static class DiagnosticsEndpoints
{
    private const string DefaultTestPrompt =
        "Reply with exactly one short sentence confirming you are online, and name the model you are.";

    public static void MapDiagnosticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", (IOptions<LlmOptions> options) =>
        {
            var llm = options.Value;

            ProviderProfile profile;

            try
            {
                profile = llm.ResolveProvider();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(new { status = "misconfigured", error = ex.Message }, statusCode: 500);
            }

            return Results.Ok(new
            {
                status = "ok",
                provider = llm.Provider,
                baseUrl = profile.BaseUrl,
                apiKeyConfigured = !profile.RequiresApiKey || !string.IsNullOrWhiteSpace(profile.ApiKey),
                apiKeyEnvVar = profile.ApiKeyEnvVar,
                knownProviders = llm.Providers.Keys,
                models = new
                {
                    attacker = llm.ResolveModel(LlmRole.Attacker),
                    defender = llm.ResolveModel(LlmRole.Defender),
                    judge = llm.ResolveModel(LlmRole.Judge)
                }
            });
        });

        // Model ids differ per provider and go stale fast. This lists what the configured
        // provider actually serves, and reports whether our three role models are among them.
        app.MapGet("/api/dev/models", async (
            string? filter,
            LlmClient client,
            IOptions<LlmOptions> options,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var catalogue = await client.ListModelsAsync(cancellationToken);
                var ids = catalogue.Select(entry => entry.Id).ToList();

                var matches = string.IsNullOrWhiteSpace(filter)
                    ? ids
                    : ids.Where(id => id.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

                var llm = options.Value;

                return Results.Ok(new
                {
                    provider = llm.Provider,
                    total = ids.Count,
                    configuredRoles = new
                    {
                        attacker = Describe(llm.ResolveModel(LlmRole.Attacker), ids),
                        defender = Describe(llm.ResolveModel(LlmRole.Defender), ids),
                        judge = Describe(llm.ResolveModel(LlmRole.Judge), ids)
                    },
                    models = matches.OrderBy(id => id).Take(200)
                });
            }
            catch (LlmException ex)
            {
                return Results.Json(
                    new { error = ex.Message, statusCode = (int?)ex.StatusCode },
                    statusCode: StatusCodes.Status502BadGateway);
            }
        });

        app.MapGet("/api/test-completion", async (
            string? prompt,
            string? role,
            string? model,
            LlmClient client,
            IOptions<LlmOptions> options,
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

                return Results.Ok(new { provider = client.ProviderName, model = resolvedModel, prompt = resolvedPrompt, answer });
            }
            catch (LlmException ex)
            {
                logger.LogError(ex, "Test completion failed for model {Model}", resolvedModel);

                return Results.Json(
                    new { model = resolvedModel, error = ex.Message, statusCode = (int?)ex.StatusCode },
                    statusCode: StatusCodes.Status502BadGateway);
            }
        });
    }

    private static object Describe(string model, List<string> catalogue) => new
    {
        model,
        available = catalogue.Contains(model, StringComparer.OrdinalIgnoreCase)
    };

    private static string ResolveModel(LlmOptions options, string? role, string? explicitModel)
    {
        if (!string.IsNullOrWhiteSpace(explicitModel))
        {
            return explicitModel;
        }

        return (role ?? "defender").ToLowerInvariant() switch
        {
            "attacker" => options.ResolveModel(LlmRole.Attacker),
            "judge" => options.ResolveModel(LlmRole.Judge),
            _ => options.ResolveModel(LlmRole.Defender)
        };
    }
}
