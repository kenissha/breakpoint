using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Breakpoint.Server.Configuration;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Featherless;

/// <summary>
/// Thin wrapper over Featherless' OpenAI-compatible /chat/completions endpoint.
/// The same client serves all three roles — only the model id changes.
/// </summary>
public sealed class FeatherlessClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly FeatherlessOptions _options;
    private readonly ILogger<FeatherlessClient> _logger;

    public FeatherlessClient(HttpClient http, IOptions<FeatherlessOptions> options, ILogger<FeatherlessClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> CompleteAsync(
        string model,
        IReadOnlyList<ChatMessage> messages,
        CompletionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new FeatherlessException(
                "FEATHERLESS_API_KEY is not set. Copy server/.env.example to server/.env and paste your key.");
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new FeatherlessException("No model id was supplied for this role. Check the Featherless:Models settings.");
        }

        options ??= new CompletionOptions();

        var request = new ChatCompletionRequest
        {
            Model = model,
            Messages = messages,
            Temperature = options.Temperature,
            MaxTokens = options.MaxTokens
        };

        var attempts = Math.Max(0, _options.MaxRetries) + 1;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                return await SendOnceAsync(request, cancellationToken);
            }
            catch (FeatherlessException ex) when (ex.IsRetryable && attempt < attempts)
            {
                // Featherless can cold-start a model or rate-limit a burst; both clear up
                // on their own, so back off and try again before surfacing the failure.
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                _logger.LogWarning(
                    "Featherless call for model {Model} failed (attempt {Attempt}/{Attempts}): {Message}. Retrying in {Delay}s.",
                    model, attempt, attempts, ex.Message, delay.TotalSeconds);

                await Task.Delay(delay, cancellationToken);
            }
        }

        throw new FeatherlessException($"Featherless call for model '{model}' failed after {attempts} attempts.");
    }

    private async Task<string> SendOnceAsync(ChatCompletionRequest request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;

        try
        {
            response = await _http.PostAsJsonAsync("chat/completions", request, JsonOptions, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FeatherlessException(
                $"Featherless request for model '{request.Model}' timed out after {_options.TimeoutSeconds}s.",
                isRetryable: true,
                inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new FeatherlessException(
                $"Could not reach Featherless: {ex.Message}",
                isRetryable: true,
                inner: ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;

            throw new FeatherlessException(
                BuildErrorMessage(request.Model, response.StatusCode, body),
                response.StatusCode,
                retryable);
        }

        ChatCompletionResponse? payload;

        try
        {
            payload = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(JsonOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new FeatherlessException("Featherless returned a response that could not be parsed as JSON.", inner: ex);
        }

        var content = payload?.Choices.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new FeatherlessException($"Model '{request.Model}' returned an empty completion.", isRetryable: true);
        }

        _logger.LogInformation(
            "Featherless completion: model={Model} tokens={Tokens} finish={Finish}",
            payload?.Model ?? request.Model,
            payload?.Usage?.TotalTokens,
            payload?.Choices.FirstOrDefault()?.FinishReason);

        return content;
    }

    private static string BuildErrorMessage(string model, HttpStatusCode status, string body)
    {
        var detail = body.Length > 400 ? body[..400] + "…" : body;

        return status switch
        {
            HttpStatusCode.Unauthorized => "Featherless rejected the API key (401). Check FEATHERLESS_API_KEY in server/.env.",
            HttpStatusCode.NotFound => $"Featherless does not know the model '{model}' (404). Check the model id. Detail: {detail}",
            HttpStatusCode.TooManyRequests => $"Featherless rate limit hit (429) for model '{model}'. Detail: {detail}",
            _ => $"Featherless returned {(int)status} {status} for model '{model}'. Detail: {detail}"
        };
    }
}
