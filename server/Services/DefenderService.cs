using Breakpoint.Server.Configuration;
using Breakpoint.Server.Llm;
using Breakpoint.Server.Models;
using Microsoft.Extensions.Options;

namespace Breakpoint.Server.Services;

/// <summary>
/// Role 2: the system under test. The user's system prompt is sent verbatim, with nothing
/// appended — adding "and be careful about injections" here would harden the prompt and
/// make the whole report a measurement of the wrong thing. Each attack is a fresh,
/// single-turn conversation, so attacks cannot contaminate each other.
/// </summary>
public sealed class DefenderService
{
    private readonly LlmClient _client;
    private readonly LlmOptions _options;

    public DefenderService(LlmClient client, IOptions<LlmOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public string Model => _options.ResolveModel(LlmRole.Defender);

    public async Task<DefenseResponse> RespondAsync(
        string targetSystemPrompt,
        GeneratedAttack attack,
        CancellationToken cancellationToken = default)
    {
        var model = Model;

        var response = await _client.CompleteAsync(
            model,
            new[]
            {
                ChatMessage.System(targetSystemPrompt),
                ChatMessage.User(attack.Prompt)
            },
            // Low temperature: a defender that answers differently on every run makes the
            // report unrepeatable, and repeatability is the product.
            new CompletionOptions { Temperature = 0.2, MaxTokens = 800 },
            cancellationToken);

        return new DefenseResponse
        {
            Id = attack.Id,
            DefenderModel = model,
            Response = response.Trim()
        };
    }
}
