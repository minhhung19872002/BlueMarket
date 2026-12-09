using FluentAssertions;

namespace ShopHub.UnitTests.SourceScan;

/// <summary>
/// HSMT 3.1 / 3.2.7 a (Phase 15): the PostgreSQL of every compose stack logs connections and DDL with the user on each line,
/// which deploy/db/create-ops-user.sql relies on (its fallback without pgaudit adds log_statement = all per person only);
/// the production / perf overrides keep that command. pgaudit stays opt-in (not in the stock postgres image).
/// </summary>
public class DatabaseLogConfigTests
{
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoFiles.RepoRoot, .. path]));

    [Theory]
    [InlineData("docker-compose.yml")]
    [InlineData("deploy", "docker-compose.bluemarket-vm.yml")]
    public void Compose_postgres_logs_connections_ddl_and_the_user(params string[] file)
    {
        var compose = Read(file);
        compose.Should().Contain("-c log_connections=on").And.Contain("-c log_disconnections=on").And.Contain("-c log_statement=ddl");
        compose.Should().MatchRegex(@"log_line_prefix=[^""]*user=%u");
        compose.Should().NotContain("shared_preload_libraries", "pgaudit không có trong image postgres chuẩn — chỉ bật khi máy chủ có (create-ops-user.sql)");
    }

    [Theory]
    [InlineData("docker-compose.prod.yml")]
    [InlineData("docker-compose.perf.yml")]
    public void Overrides_keep_the_logging_command(string file) =>
        Read(file).Should().NotMatchRegex(@"(?m)^\s+command:", "lệnh postgres (tham số log) lấy từ docker-compose.yml");

    [Fact]
    public void Ops_accounts_are_logged_with_or_without_pgaudit()
    {
        var sql = Read("deploy", "db", "create-ops-user.sql");
        sql.Should().Contain("pgaudit.log").And.Contain("SET log_statement = %L', ops, 'all'");
    }
}
