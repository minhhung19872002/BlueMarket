namespace ShopHub.Application.Common;

/// <summary>
/// SQL text functions usable in LINQ (mapped in ShopHubDbContext): tìm không dấu (spec mục 4) with PostgreSQL unaccent,
/// one of the extensions allowed on Fujitsu Enterprise PostgreSQL.
/// </summary>
public static class DbText
{
    public static string Unaccent(string text) => throw new NotSupportedException("Only usable inside a database query.");
}
