using Xunit;

namespace Smartclean.IntegrationTests.Fixtures;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealEmailIntegrationCollection
    : ICollectionFixture<PostgreSqlDatabaseFixture>,
      ICollectionFixture<RealRedisFixture>,
      ICollectionFixture<LocalSmtpServerFixture>
{
    public const string Name = "Real email workflow integration tests";
}
