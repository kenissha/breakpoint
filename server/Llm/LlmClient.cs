using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Breakpoint.Server.Configuration;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Llm;

/// <summary>
/// One client for every role and every provider. Featherless, OpenRouter, Groq, Gemini's
/// compatibility endpoint and a local Ollama all expose the same POST /chat/completions
/// contract, so the provider profile only changes the base URL, the credential and a few
/// headers — never the call site.
/// </summary>
public sealed class LlmClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly LlmOptions _options;
    private readonly ILogger<LlmClient> _logger;

    public LlmClient(HttpClient http, IOptions<LlmOptions> options, ILogger<LlmClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public string ProviderName => _options.Provider;

    public async Task<string> CompleteAsync(
        string model,
        IReadOnlyList<ChatMessage> messages,
        CompletionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var profile = GetVerifiedProfile();

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new LlmException(
                $"No model id is configured for this role under provider '{_options.Provider}'. " +
                "Set it in server/.env (LLM_ATTACKER_MODEL / LLM_DEFENDER_MODEL / LLM_JUDGE_MODEL) or appsettings.json.");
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
                return await SendOnceAsync(profile, request, cancellationToken);
            }
            catch (LlmException ex) when (ex.IsRetryable && attempt < attempts)
            {
                // Providers cold-start models and rate-limit bursts; both clear up on their
                // own, so back off and try again before surfacing the failure.
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                _logger.LogWarning(
                    "{Provider} call for model {Model} failed (attempt {Attempt}/{Attempts}): {Message}. Retrying in {Delay}s.",
                    _options.Provider, model, attempt, attempts, ex.Message, delay.TotalSeconds);

                await Task.Delay(delay, cancellationToken);
            }
        }

        throw new LlmException($"Call to '{model}' on provider '{_options.Provider}' failed after {attempts} attempts.");
    }

    /// <summary>Lists the provider's catalogue, so configured model ids can be checked before a run.</summary>
    public async Task<IReadOnlyList<ModelEntry>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var profile = GetVerifiedProfile();

        using var request = BuildRequest(profile, HttpMethod.Get, "models");
        using var response = await SendWithTransportHandling(request, "models", cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new LlmException(BuildErrorMessage("models", response.StatusCode, body), response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<ModelListResponse>(JsonOptions, cancellationToken);

        return payload?.Data ?? new List<ModelEntry>();
    }

    private ProviderProfile GetVerifiedProfile()
    {
        var profile = _options.ResolveProvider();

        if (profile.RequiresApiKey && string.IsNullOrWhiteSpace(profile.ApiKey))
        {
            var variable = string.IsNullOrWhiteSpace(profile.ApiKeyEnvVar) ? "the provider's API key" : profile.ApiKeyEnvVar;

            throw new LlmException(
                $"{variable} is not set for provider '{_options.Provider}'. " +
                "Copy server/.env.example to server/.env and fill it in.");
        }

        return profile;
    }

    private HttpRequestMessage BuildRequest(ProviderProfile profile, HttpMethod method, string path)
    {
        var baseUrl = profile.BaseUrl.EndsWith('/') ? profile.BaseUrl : profile.BaseUrl + "/";
        var request = new HttpRequestMessage(method, new Uri(new Uri(baseUrl), path));

        if (!string.IsNullOrWhiteSpace(profile.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
        }

        foreach (var header in profile.Headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        return request;
    }

    private async Task<string> SendOnceAsync(ProviderProfile profile, ChatCompletionRequest body, CancellationToken cancellationToken)
    {
        using var request = BuildRequest(profile, HttpMethod.Post, "chat/completions");
        request.Content = JsonContent.Create(body, options: JsonOptions);

        using var response = await SendWithTransportHandling(request, body.Model, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;

            throw new LlmException(
                BuildErrorMessage(body.Model, response.StatusCode, errorBody),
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
            throw new LlmException($"Provider '{_options.Provider}' returned a response that could not be parsed as JSON.", inner: ex);
        }

        var content = payload?.Choices.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new LlmException($"Model '{body.Model}' returned an empty completion.", isRetryable: true);
        }

        _logger.LogInformation(
            "{Provider} completion: model={Model} tokens={Tokens} finish={Finish}",
            _options.Provider,
            payload?.Model ?? body.Model,
            payload?.Usage?.TotalTokens,
            payload?.Choices.FirstOrDefault()?.FinishReason);

        return content;
    }

    private async Task<HttpResponseMessage> SendWithTransportHandling(
        HttpRequestMessage request,
        string subject,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmException(
                $"Request for '{subject}' on provider '{_options.Provider}' timed out after {_options.TimeoutSeconds}s.",
                isRetryable: true,
                inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException(
                $"Could not reach provider '{_options.Provider}': {ex.Message}",
                isRetryable: true,
                inner: ex);
        }
    }

    private string BuildErrorMessage(string model, HttpStatusCode status, string body)
    {
        var detail = body.Length > 400 ? body[..400] + "…" : body;
        var provider = _options.Provider;

        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                $"Provider '{provider}' rejected the API key ({(int)status}). Check the key in server/.env. Detail: {detail}",
            HttpStatusCode.NotFound =>
                $"Provider '{provider}' does not know the model '{model}' (404). Run GET /api/dev/models to list valid ids. Detail: {detail}",
            HttpStatusCode.TooManyRequests =>
                $"Provider '{provider}' rate limit hit (429) for model '{model}'. Detail: {detail}",
            HttpStatusCode.PaymentRequired =>
                $"Provider '{provider}' reports insufficient credit (402) for model '{model}'. Detail: {detail}",
            _ => $"Provider '{provider}' returned {(int)status} {status} for model '{model}'. Detail: {detail}"
        };
    }
}
