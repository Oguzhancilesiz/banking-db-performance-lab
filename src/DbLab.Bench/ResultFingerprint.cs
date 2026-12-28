using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DbLab.Bench;

/// <summary>
/// Hashes a result set in an engine-neutral text form. Equal fingerprints prove that a tuned query still returns the
/// same rows in the same order, and that SQL Server and Oracle hold the same data.
/// </summary>
public static class ResultFingerprint
{
    public static string Compute(IEnumerable<object[]> rows)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var row in rows)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(string.Join('|', row.Select(Normalize)) + "\n"));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    private static string Normalize(object value) => value switch
    {
        DBNull => "<null>",
        string text => text.TrimEnd(),
        DateTime time => time.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
        IFormattable number => Convert.ToDecimal(number, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException($"Unexpected column type {value.GetType()}."),
    };
}
