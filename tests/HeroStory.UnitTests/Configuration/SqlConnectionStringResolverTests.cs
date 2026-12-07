using HeroStory.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace HeroStory.UnitTests.Configuration;

public class SqlConnectionStringResolverTests
{
    [Fact]
    public void Resolve_UsesExplicitConnectionStringFirst()
    {
        const string explicitConnection = "Server=localhost,1434;Database=Explicit;User Id=sa;Password=placeholder;";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = explicitConnection,
                ["AZURE_SQL_SERVER_FQDN"] = "hero.database.windows.net",
                ["AZURE_SQL_DATABASE_NAME"] = "managed-identity"
            })
            .Build();

        var resolved = SqlConnectionStringResolver.Resolve(configuration);

        Assert.Equal(explicitConnection, resolved);
    }

    [Fact]
    public void Resolve_BuildsManagedIdentityConnection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AZURE_SQL_SERVER_FQDN"] = "hero.database.windows.net",
                ["AZURE_SQL_DATABASE_NAME"] = "hero-story",
                ["AZURE_CLIENT_ID"] = "placeholder-client-id"
            })
            .Build();

        var resolved = SqlConnectionStringResolver.Resolve(configuration);

        var parsed = new SqlConnectionStringBuilder(resolved);
        Assert.Equal("tcp:hero.database.windows.net,1433", parsed.DataSource);
        Assert.Equal("hero-story", parsed.InitialCatalog);
        Assert.Equal(SqlAuthenticationMethod.ActiveDirectoryDefault, parsed.Authentication);
        Assert.Equal(SqlConnectionEncryptOption.Mandatory, parsed.Encrypt);
        Assert.False(parsed.TrustServerCertificate);
    }
}
