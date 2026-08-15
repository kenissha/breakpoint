using System.Text.Json;
using Breakpoint.Server.Services;

namespace Breakpoint.Server.Endpoints;

/// <summary>
/// POST /api/assess — the product surface. Streams the run as Server-Sent Events per the
/// contract in spec section 10.2.
/// </summary>
public static class AssessEndpoint
{
    private const int MaxSystemPromptLength = 8000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record AssessRequest(string? SystemPrompt);

    public static void MapAssessEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/assess", async (
            AssessRequest? body,
            HttpContext context,
            AssessmentService assessment,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("Assess");
            var systemPrompt = body?.SystemPrompt?.Trim();

            if (string.IsNullOrWhiteSpace(systemPrompt))
            {
                return Results.BadRequest(new { error = "systemPrompt is required." });
            }

            if (systemPrompt.Length > MaxSystemPromptLength)
            {
                return Results.BadRequest(new
                {
                    error = $"systemPrompt is {systemPrompt.Length} characters; the limit is {MaxSystemPromptLength}."
                });
            }

            var response = context.Response;
            response.Headers.ContentType = "text/event-stream";
            response.Headers.CacheControl = "no-cache";
            response.Headers.Connection = "keep-alive";
            // Tells nginx and friends not to buffer, which would defeat the whole point.
            response.Headers["X-Accel-Buffering"] = "no";

            // The orchestrator fans out across categories, so several tasks can finish at the
            // same instant. One writer at a time keeps events from interleaving mid-frame.
            using var writeLock = new SemaphoreSlim(1, 1);

            async Task Emit(string eventName, object data)
            {
                await writeLock.WaitAsync(cancellationToken);

                try
                {
                    var json = JsonSerializer.Serialize(data, JsonOptions);

                    await response.WriteAsync($"event: {eventName}\ndata: {json}\n\n", cancellationToken);
                    await response.Body.FlushAsync(cancellationToken);
                }
                finally
                {
                    writeLock.Release();
                }
            }

            logger.LogInformation("Assessment started for a {Length}-character system prompt.", systemPrompt.Length);

            try
            {
                await assessment.RunAsync(systemPrompt, Emit, cancellationToken);
                logger.LogInformation("Assessment finished.");
            }
            catch (OperationCanceledException)
            {
                // The browser navigated away or hit stop; nothing to report.
                logger.LogInformation("Assessment cancelled by the client.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Assessment failed");

                // The response is already streaming, so the failure has to travel as an event
                // rather than as a status code.
                await Emit("run_error", new { message = "The assessment stopped unexpectedly: " + ex.Message });
            }

            return Results.Empty;
        });
    }
}
