using Smartclean.IntegrationTests.Configuration;

namespace Smartclean.IntegrationTests.Configuration;

public sealed class IntegrationTestConfigurationTests
{
    [Fact]
    public void ValidatePostgreSqlTestConnectionString_AcceptsExplicitTestEndpoint()
    {
        const string connectionString =
            "Host=localhost;Database=smartclean_test;Username=smartclean_test;Pooling=false";

        var validated = IntegrationTestConfiguration
            .ValidatePostgreSqlTestConnectionString(
                connectionString,
                "localhost",
                "smartclean_test",
                "smartclean_test");

        Assert.Contains("Database=smartclean_test", validated);
    }

    [Theory]
    [InlineData("Host=prod-db;Database=smartclean_test;Username=smartclean_test", "prod-db", "smartclean_test", "smartclean_test")]
    [InlineData("Host=localhost;Database=smartclean_test;Username=app_user", "localhost", "smartclean_test", "app_user")]
    [InlineData("Host=localhost;Database=smartclean_test;Username=smartclean_test", "localhost", "smartclean_prod", "smartclean_test")]
    [InlineData("Host=localhost,localhost2;Database=smartclean_test;Username=smartclean_test", "localhost,localhost2", "smartclean_test", "smartclean_test")]
    public void ValidatePostgreSqlTestConnectionString_RejectsUnsafeOrMismatchedEndpoint(
        string connectionString,
        string expectedHost,
        string expectedDatabase,
        string expectedUsername)
    {
        Assert.Throws<InvalidOperationException>(() =>
            IntegrationTestConfiguration.ValidatePostgreSqlTestConnectionString(
                connectionString,
                expectedHost,
                expectedDatabase,
                expectedUsername));
    }

    [Fact]
    public void ValidatePostgreSqlTestConnectionString_RejectsMissingDatabaseName()
    {
        const string connectionString =
            "Host=localhost;Database=;Username=smartclean_test";

        Assert.Throws<InvalidOperationException>(() =>
            IntegrationTestConfiguration.ValidatePostgreSqlTestConnectionString(
                connectionString,
                "localhost",
                "smartclean_test",
                "smartclean_test"));
    }
}
