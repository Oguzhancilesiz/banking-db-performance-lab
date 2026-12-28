using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Statement.Api;

/// <summary>Position of the last row a client has seen. Opaque to callers, URL safe.</summary>
public sealed record StatementCursor(DateTime BookedAt, long TransactionId)
{
    private const string TimeFormat = "yyyyMMddHHmmssfff";

    public string Encode() => Base64Url.EncodeToString(
        Encoding.UTF8.GetBytes($"{BookedAt.ToString(TimeFormat, CultureInfo.InvariantCulture)}.{TransactionId.ToString(CultureInfo.InvariantCulture)}"));

    public static bool TryDecode(string text, out StatementCursor? cursor)
    {
        cursor = null;
        if (text.Length > 100 || !Base64Url.IsValid(text))
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split('.');
        if (parts.Length != 2
            || !DateTime.TryParseExact(parts[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var bookedAt)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return false;
        }

        cursor = new StatementCursor(bookedAt, id);
        return true;
    }
}
