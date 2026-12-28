using System.Globalization;

namespace DbLab.Bench;

/// <summary>Row counts of the synthetic data set and the script placeholders derived from them.</summary>
public sealed record DataScale
{
    public DataScale(int transactions)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(transactions, 100_000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(transactions, 50_000_000);
        Transactions = transactions;
    }

    public int Transactions { get; }
    public int Customers => Transactions / 20;
    public int Accounts => Transactions / 10;
    public int Orders => Transactions / 4;

    /// <summary>Rows skipped by the deep paging scenario. Account 1 owns about 2% of all transactions.</summary>
    public int DeepOffset => Transactions / 100 * 3 / 2;

    public string SampleReference => (Transactions / 2L * 7).ToString("D16", CultureInfo.InvariantCulture);

    public IReadOnlyDictionary<string, string> Placeholders => new Dictionary<string, string>
    {
        ["transactions"] = Transactions.ToString(CultureInfo.InvariantCulture),
        ["customers"] = Customers.ToString(CultureInfo.InvariantCulture),
        ["accounts"] = Accounts.ToString(CultureInfo.InvariantCulture),
        ["orders"] = Orders.ToString(CultureInfo.InvariantCulture),
        ["deepOffset"] = DeepOffset.ToString(CultureInfo.InvariantCulture),
        ["sampleReference"] = SampleReference,
    };
}
