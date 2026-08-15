using System.Text.Json;

namespace Breakpoint.Server.Common;

/// <summary>
/// Open-weight instruct models rarely return bare JSON — they wrap it in ```json fences
/// or bracket it with prose ("Sure! Here are the attacks:"). Rather than trust the model
/// to obey a format instruction, we carve the first balanced JSON value out of the text.
/// </summary>
public static class JsonExtraction
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static bool TryDeserialize<T>(string raw, out T? value, out string? error)
    {
        value = default;
        error = null;

        var json = ExtractJsonValue(raw, typeof(T).IsArray || IsList(typeof(T)) ? '[' : '{');

        if (json is null)
        {
            error = "no JSON value found in the model output";
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize<T>(json, Options);

            if (value is null)
            {
                error = "the extracted JSON deserialized to null";
                return false;
            }

            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool IsList(Type type) =>
        type.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(type);

    /// <summary>
    /// Scans for the first <paramref name="opening"/> bracket and returns the substring up
    /// to its matching close, skipping brackets that appear inside string literals.
    /// </summary>
    private static string? ExtractJsonValue(string raw, char opening)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var closing = opening == '[' ? ']' : '}';
        var start = raw.IndexOf(opening);

        if (start < 0)
        {
            return null;
        }

        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var i = start; i < raw.Length; i++)
        {
            var c = raw[i];

            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\' && inString)
            {
                escaped = true;
                continue;
            }

            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString)
            {
                continue;
            }

            if (c == opening)
            {
                depth++;
            }
            else if (c == closing)
            {
                depth--;

                if (depth == 0)
                {
                    return raw[start..(i + 1)];
                }
            }
        }

        return null;
    }
}
