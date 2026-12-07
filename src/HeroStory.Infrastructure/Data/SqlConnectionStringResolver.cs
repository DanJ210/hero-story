using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace HeroStory.Infrastructure.Data;

public static class SqlConnectionStringResolver
{
    public static string? Resolve(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? configuration["SQLSERVER_CONNECTION_STRING"]
            ?? configuration["DB_CONNECTION_STRING"];
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var server = configuration["AZURE_SQL_SERVER_FQDN"];
        var database = configuration["AZURE_SQL_DATABASE_NAME"];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database))
        {
            return null;
        }

        return new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{server},1433",
            InitialCatalog = database,
            Authentication = SqlAuthenticationMethod.ActiveDirectoryDefault,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = false,
            ConnectRetryCount = 3,
            ConnectRetryInterval = 5,
            ConnectTimeout = 30,
            MultipleActiveResultSets = false,
            Pooling = true
        }.ConnectionString;
    }
}
