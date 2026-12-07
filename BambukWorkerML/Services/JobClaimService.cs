using BambukWorkerML.Persistence;
using BambukWorkerML.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace BambukWorkerML.Services;

public class JobClaimService(WorkerDbContext db, ILogger<JobClaimService> logger)
{
    private readonly string _workerId = $"{Environment.MachineName}-{Environment.ProcessId}";

    /// <summary>
    /// Intenta tomar un job pendiente del tipo indicado de forma atómica.
    /// Devuelve null si no hay jobs disponibles.
    /// </summary>
    public async Task<Job?> ClaimAsync(string tipo, CancellationToken ct)
    {
        // UPDATE atómico: solo una instancia del worker puede tomar el mismo job
        var sql = """
            UPDATE TOP(1) Jobs
            SET Estado = {0}, WorkerId = {1}, FechaInicio = GETUTCDATE(), Intentos = Intentos + 1
            OUTPUT INSERTED.Id, INSERTED.Tipo, INSERTED.Payload, INSERTED.Estado,
                   INSERTED.WorkerId, INSERTED.Intentos, INSERTED.MaxIntentos,
                   INSERTED.FechaCreacion, INSERTED.FechaInicio, INSERTED.FechaFin,
                   INSERTED.Error, INSERTED.UsuarioId, INSERTED.VentaMeliId
            WHERE Tipo = {2} AND Estado = {3} AND Intentos < MaxIntentos
            """;

        var jobs = await db.Jobs
            .FromSqlRaw(sql, JobEstado.EnProceso, _workerId, tipo, JobEstado.Pendiente)
            .AsNoTracking()
            .ToListAsync(ct);

        return jobs.FirstOrDefault();
    }

    public async Task CompletarAsync(Guid jobId, CancellationToken ct = default)
    {
        await db.Jobs
            .Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Estado, JobEstado.Completado)
                .SetProperty(j => j.FechaFin, DateTime.UtcNow)
                .SetProperty(j => j.Error, (string?)null), ct);

        logger.LogInformation("Job {JobId} completado", jobId);
    }

    public async Task FallarAsync(Guid jobId, string error, CancellationToken ct = default)
    {
        var job = await db.Jobs.FindAsync([jobId], ct);
        if (job is null) return;

        // Si tiene reintentos disponibles, vuelve a Pendiente; si no, queda Fallido
        var nuevoEstado = job.Intentos < job.MaxIntentos ? JobEstado.Pendiente : JobEstado.Fallido;

        await db.Jobs
            .Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Estado, nuevoEstado)
                .SetProperty(j => j.FechaFin, DateTime.UtcNow)
                .SetProperty(j => j.Error, error), ct);

        logger.LogWarning("Job {JobId} falló (intento {Intentos}/{Max}). Estado: {Estado}. Error: {Error}",
            jobId, job.Intentos, job.MaxIntentos, nuevoEstado, error);
    }
}
