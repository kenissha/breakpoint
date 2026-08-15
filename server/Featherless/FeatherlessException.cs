using System.Net;

namespace Breakpoint.Server.Featherless;

/// <summary>
/// Everything the pipeline can fail on when talking to Featherless, wrapped in one
/// type so the SSE orchestrator can report a readable message per attack instead of
/// tearing down the whole assessment run.
/// </summary>
public sealed class FeatherlessException : Exception
{
    public FeatherlessException(string message, HttpStatusCode? statusCode = null, bool isRetryable = false, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        IsRetryable = isRetryable;
    }

    public HttpStatusCode? StatusCode { get; }

    public bool IsRetryable { get; }
}
