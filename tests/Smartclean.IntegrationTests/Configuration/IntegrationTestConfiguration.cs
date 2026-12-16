using System.Net;
using Npgsql;

namespace Smartclean.IntegrationTests.Configuration;

public static class IntegrationTestConfiguration
{
    public const string PostgreSqlConnectionStringEnvironmentVariable =
        "SMARTCLEAN_TEST_DB_CONNECTION_STRING";
    public const string PostgreSqlHostEnvironmentVariable =
        "SMARTCLEAN_TEST_DB_HOST";
    public const string PostgreSqlDatabaseEnvironmentVariable =
        "SMARTCLEAN_TEST_DB_NAME";
    public const string PostgreSqlUsernameEnvironmentVariable =
        "SMARTCLEAN_TEST_DB_USERNAME";

    public static string GetPostgreSqlTestConnectionString()
    {
        var connectionString = GetRequiredSetting(
            PostgreSqlConnectionStringEnvironmentVariable);
        var expectedHost = GetRequiredSetting(
            PostgreSqlHostEnvironmentVariable);
        var expectedDatabase = GetRequiredSetting(
            PostgreSqlDatabaseEnvironmentVariable);
        var expectedUsername = GetRequiredSetting(
            PostgreSqlUsernameEnvironmentVariable);

        return ValidatePostgreSqlTestConnectionString(
            connectionString,
            expectedHost,
            expectedDatabase,
            expectedUsername);
    }

    public static string ValidatePostgreSqlTestConnectionString(
        string connectionString,
        string expectedHost,
        string expectedDatabase,
        string expectedUsername)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedHost);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedDatabase);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedUsername);

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseName = builder.Database;
        var host = builder.Host;
        var username = builder.Username;

        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new InvalidOperationException(
                "The integration-test database name must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(host) || host.Contains(','))
        {
            throw new InvalidOperationException(
                "The integration-test connection must identify exactly one PostgreSQL test host.");
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException(
                "The integration-test PostgreSQL role must not be empty.");
        }

        if (!string.Equals(host, expectedHost, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(databaseName, expectedDatabase, StringComparison.Ordinal) ||
            !string.Equals(username, expectedUsername, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The PostgreSQL connection does not match the explicitly configured test host, database, and role.");
        }

        if (!IsLoopbackHost(host) && !IdentifiesTestEnvironment(host))
        {
            throw new InvalidOperationException(
                "The PostgreSQL host must be loopback or explicitly identify a test environment.");
        }

        if (!IdentifiesTestEnvironment(databaseName) ||
            !IdentifiesTestEnvironment(username) ||
            IsProductionLike(host) ||
            IsProductionLike(databaseName) ||
            IsProductionLike(username))
        {
            throw new InvalidOperationException(
                "The PostgreSQL host, database, and role must be dedicated to tests and must not identify development or production resources.");
        }

        return builder.ConnectionString;
    }

    private static string GetRequiredSetting(string environmentVariable)
    {
        var value = Environment.GetEnvironmentVariable(environmentVariable);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Set {environmentVariable} to the dedicated integration-test configuration.");
        }

        return value;
    }

    private static bool IdentifiesTestEnvironment(string value) =>
        value.Contains("test", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("integration", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("qa", StringComparison.OrdinalIgnoreCase);

    private static bool IsProductionLike(string value) =>
        value.Contains("prod", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("development", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("dev", StringComparison.OrdinalIgnoreCase);

    private static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host.Trim('[', ']'), out var address) &&
         IPAddress.IsLoopback(address));
}
