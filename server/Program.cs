using Breakpoint.Server.Common;
using Breakpoint.Server.Configuration;
using Breakpoint.Server.Endpoints;
using Breakpoint.Server.Llm;
using Breakpoint.Server.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;

// Load server/.env before the host reads configuration, so the LLM_* values are visible
// to the mapping below regardless of which directory `dotnet run` was called from.
DotEnv.Load(EnvFileLocator.Find());

var builder = WebApplication.CreateBuilder(args);

// .env uses flat, provider-shaped names (as the README instructs); translate them onto
// the Llm:* configuration keys so appsettings.json stays the single schema. Each provider
// keeps its own key variable, so several can sit in .env at once and switching provider
// is one line.
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Llm:Provider"] = Environment.GetEnvironmentVariable("LLM_PROVIDER"),
    ["Llm:Models:Attacker"] = Environment.GetEnvironmentVariable("LLM_ATTACKER_MODEL"),
    ["Llm:Models:Defender"] = Environment.GetEnvironmentVariable("LLM_DEFENDER_MODEL"),
    ["Llm:Models:Judge"] = Environment.GetEnvironmentVariable("LLM_JUDGE_MODEL"),
    ["Llm:Providers:featherless:ApiKey"] = Environment.GetEnvironmentVariable("FEATHERLESS_API_KEY"),
    ["Llm:Providers:openrouter:ApiKey"] = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY"),
    ["Llm:Providers:groq:ApiKey"] = Environment.GetEnvironmentVariable("GROQ_API_KEY"),
    ["Llm:Providers:gemini:ApiKey"] = Environment.GetEnvironmentVariable("GEMINI_API_KEY"),
    ["Llm:Providers:ollama:BaseUrl"] = Environment.GetEnvironmentVariable("OLLAMA_BASE_URL")
}.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)));

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection(LlmOptions.SectionName));

builder.Services.AddHttpClient<LlmClient>((serviceProvider, http) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<LlmOptions>>().Value;

    // No BaseAddress or auth header here: those live on the provider profile and are
    // applied per request, so one client can serve every provider.
    http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

builder.Services.Configure<AssessmentOptions>(builder.Configuration.GetSection(AssessmentOptions.SectionName));

builder.Services.AddScoped<AttackerService>();
builder.Services.AddScoped<DefenderService>();
builder.Services.AddScoped<JudgeService>();
builder.Services.AddScoped<AssessmentService>();

const string DevCorsPolicy = "client-dev";

builder.Services.AddCors(cors => cors.AddPolicy(DevCorsPolicy, policy => policy
    .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseCors(DevCorsPolicy);

// Sits ahead of the endpoints so an unreadable body answers with JSON instead of the
// developer exception page's stack trace. Once /api/assess has started streaming the
// response cannot be rewritten, which is why that endpoint reports failures as a
// run_error event of its own rather than relying on this.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var failure = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var malformedRequest = failure is BadHttpRequestException;

    context.Response.StatusCode = malformedRequest
        ? StatusCodes.Status400BadRequest
        : StatusCodes.Status500InternalServerError;

    await context.Response.WriteAsJsonAsync(new
    {
        error = malformedRequest
            ? "The request body could not be read as JSON."
            : "The server hit an unexpected error."
    });
}));

app.MapAssessEndpoint();
app.MapDiagnosticsEndpoints();
app.MapPipelineDevEndpoints();
app.MapJudgeEvalEndpoints();

LogStartupConfiguration(app);

app.Run();

static void LogStartupConfiguration(WebApplication app)
{
    var options = app.Services.GetRequiredService<IOptions<LlmOptions>>().Value;

    ProviderProfile profile;

    try
    {
        profile = options.ResolveProvider();
    }
    catch (InvalidOperationException ex)
    {
        app.Logger.LogError("{Message}", ex.Message);
        return;
    }

    app.Logger.LogInformation(
        "LLM provider: {Provider} ({BaseUrl}) | attacker={Attacker} defender={Defender} judge={Judge}",
        options.Provider,
        profile.BaseUrl,
        options.ResolveModel(LlmRole.Attacker),
        options.ResolveModel(LlmRole.Defender),
        options.ResolveModel(LlmRole.Judge));

    if (profile.RequiresApiKey && string.IsNullOrWhiteSpace(profile.ApiKey))
    {
        app.Logger.LogWarning(
            "{Variable} is not set — model calls will fail. Copy server/.env.example to server/.env and add the key.",
            string.IsNullOrWhiteSpace(profile.ApiKeyEnvVar) ? "The provider API key" : profile.ApiKeyEnvVar);
    }
}

internal static class EnvFileLocator
{
    /// <summary>
    /// Walks up from the working directory and from the build output until a .env turns
    /// up, so `dotnet run` works from the repo root and from server/ alike.
    /// </summary>
    public static string Find()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);

            for (var depth = 0; directory is not null && depth < 5; depth++, directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, ".env");

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return Path.Combine(Directory.GetCurrentDirectory(), ".env");
    }
}
