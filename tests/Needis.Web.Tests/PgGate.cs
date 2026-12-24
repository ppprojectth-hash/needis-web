namespace Needis.Web.Tests;

/// <summary>
/// Real-PostgreSQL tests need NEEDIS_TEST_PG (a LOCAL TEST server connection string, user may CREATE DATABASE).
/// Without it they used to return early and show as PASSED, hiding the fact that nothing ran (QA-003).
/// Now a missing variable FAILS the test run loudly, unless NEEDIS_ALLOW_PG_SKIP=1 is set on purpose
/// (then the tests are no-ops and must be reported as NOT_RUN, never as passed).
/// </summary>
internal static class PgGate
{
    public static string? Server()
    {
        var s = Environment.GetEnvironmentVariable("NEEDIS_TEST_PG");
        if (!string.IsNullOrWhiteSpace(s)) return s;
        if (Environment.GetEnvironmentVariable("NEEDIS_ALLOW_PG_SKIP") == "1") return null;
        throw new InvalidOperationException("NEEDIS_TEST_PG is not set: PostgreSQL integration tests cannot run. Set it to a local test server, or set NEEDIS_ALLOW_PG_SKIP=1 to knowingly skip (report as NOT_RUN).");
    }
}
