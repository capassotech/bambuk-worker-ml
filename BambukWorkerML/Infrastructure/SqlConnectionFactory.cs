using BambukWorkerML.Interfaces;
using Microsoft.Data.SqlClient;

namespace BambukWorkerML.Infrastructure;

public class SqlConnectionFactory(IConfiguration configuration) : ISqlConnectionFactory
{
    public SqlConnection Create()
    {
        var connectionString = configuration.GetConnectionString("BambukDB")
            ?? throw new InvalidOperationException("Connection string 'BambukDB' no configurada.");
        return new SqlConnection(connectionString);
    }
}
