using System.Text.RegularExpressions;

namespace DbLab.Bench;

/// <summary>Placeholder replacement and batch splitting for the versioned SQL files.</summary>
public static partial class SqlScript
{
    /// <summary>Splits on lines that hold only the engine's batch separator (GO or /), as sqlcmd and SQL*Plus do.</summary>
    public static IReadOnlyList<string> SplitBatches(string script, string separator) =>
        [.. Regex.Split(script, $@"^[ \t]*{Regex.Escape(separator)}[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Select(batch => batch.Trim())
            .Where(batch => batch.Length > 0)];

    /// <summary>Replaces {{name}} tokens and fails on unknown ones, so a typo never reaches the database.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, string> values) =>
        Placeholder().Replace(text, match => values.TryGetValue(match.Groups[1].Value, out var value)
            ? value
            : throw new InvalidOperationException($"Unknown placeholder '{match.Value}'."));

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Placeholder();
}
