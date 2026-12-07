using Microsoft.Data.SqlClient;

namespace BambukWorkerML.Interfaces;

/// <summary>
/// Fábrica de conexiones SQL Server. Se inyecta en lugar de IAppDbContext en los servicios
/// que necesitan acceso directo a la base de datos sin pasar por EF Core.
/// </summary>
public interface ISqlConnectionFactory
{
    SqlConnection Create();
}
