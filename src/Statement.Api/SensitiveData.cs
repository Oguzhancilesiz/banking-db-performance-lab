using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace Statement.Api;

/// <summary>Masks IBANs and card numbers in text, keeping just enough to correlate records.</summary>
public static partial class SensitiveData
{
    public static string Mask(string text)
    {
        var masked = Iban().Replace(text, match => $"{match.Value[..4]}****{Compact(match.Value)[^4..]}");
        return CardNumber().Replace(masked, match => $"****{Compact(match.Value)[^4..]}");
    }

    private static string Compact(string value) => value.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){2,7}(?: ?[A-Z0-9]{1,3})?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Iban();

    [GeneratedRegex(@"\b\d(?:[ -]?\d){12,18}\b")]
    private static partial Regex CardNumber();
}

/// <summary>
/// Last line of defence: masks text properties of every log event, whoever wrote it. Structured objects and exception
/// messages are not rewritten, so code must still avoid logging them with customer data.
/// </summary>
public sealed class SensitiveDataEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            if (value is ScalarValue { Value: string text } && SensitiveData.Mask(text) is var masked && masked != text)
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(masked)));
            }
        }
    }
}
