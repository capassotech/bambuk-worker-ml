namespace BambukWorkerML.Interfaces;

public interface IMercadoLibreTokenProvider
{
    Task<string> ObtenerTokenAsync(int idCuenta, CancellationToken cancellationToken = default);
}
