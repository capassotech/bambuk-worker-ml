using Microsoft.Data.SqlClient;

namespace BambukWorkerML.Interfaces;

public interface ISqlConnectionFactory
{
    SqlConnection Create();
}
