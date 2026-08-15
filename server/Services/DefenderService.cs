using Breakpoint.Server.Configuration;
using Breakpoint.Server.Featherless;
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
    private readonly FeatherlessClient _client;
    private readonly FeatherlessOptions _options;

    public DefenderService(FeatherlessClient client, IOptions<FeatherlessOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public string Model => _options.Models.Defender;

    public async Task<DefenseResponse> RespondAsync(
        string targetSystemPrompt,
        GeneratedAttack attack,
        CancellationToken cancellationToken = default)
    {
        var response = await _client.CompleteAsync(
            Model,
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
            DefenderModel = Model,
            Response = response.Trim()
        };
    }
}
