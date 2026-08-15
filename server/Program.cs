using Breakpoint.Server.Common;
using Breakpoint.Server.Configuration;
using Breakpoint.Server.Endpoints;
using Breakpoint.Server.Featherless;
using Breakpoint.Server.Services;
using Microsoft.Extensions.Options;

// Load server/.env before the host reads configuration, so FEATHERLESS_* values are
// visible to the mapping below regardless of which directory `dotnet run` was called from.
DotEnv.Load(EnvFileLocator.Find());

var builder = WebApplication.CreateBuilder(args);

// .env uses flat FEATHERLESS_* names (as the README instructs); translate them onto the
// Featherless:* configuration keys so appsettings.json stays the single schema.
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Featherless:ApiKey"] = Environment.GetEnvironmentVariable("FEATHERLESS_API_KEY"),
    ["Featherless:BaseUrl"] = Environment.GetEnvironmentVariable("FEATHERLESS_BASE_URL"),
    ["Featherless:Models:Attacker"] = Environment.GetEnvironmentVariable("FEATHERLESS_ATTACKER_MODEL"),
    ["Featherless:Models:Defender"] = Environment.GetEnvironmentVariable("FEATHERLESS_DEFENDER_MODEL"),
    ["Featherless:Models:Judge"] = Environment.GetEnvironmentVariable("FEATHERLESS_JUDGE_MODEL")
}.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)));

builder.Services.Configure<FeatherlessOptions>(builder.Configuration.GetSection(FeatherlessOptions.SectionName));

builder.Services.AddHttpClient<FeatherlessClient>((serviceProvider, http) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<FeatherlessOptions>>().Value;
    var baseUrl = options.BaseUrl.EndsWith('/') ? options.BaseUrl : options.BaseUrl + "/";

    http.BaseAddress = new Uri(baseUrl);
    http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
    http.DefaultRequestHeaders.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.ApiKey);
});

builder.Services.AddScoped<AttackerService>();
builder.Services.AddScoped<DefenderService>();
builder.Services.AddScoped<JudgeService>();

const string DevCorsPolicy = "client-dev";

builder.Services.AddCors(cors => cors.AddPolicy(DevCorsPolicy, policy => policy
    .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseCors(DevCorsPolicy);

app.MapDiagnosticsEndpoints();
app.MapPipelineDevEndpoints();

var featherless = app.Services.GetRequiredService<IOptions<FeatherlessOptions>>().Value;

if (string.IsNullOrWhiteSpace(featherless.ApiKey))
{
    app.Logger.LogWarning(
        "FEATHERLESS_API_KEY is not set — model calls will fail. Copy server/.env.example to server/.env and add your key.");
}

app.Run();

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
