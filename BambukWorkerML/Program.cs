using BambukWorkerML.Handlers;
using BambukWorkerML.Infrastructure;
using Microsoft.Extensions.Options;
using BambukWorkerML.Infrastructure.Andretich;
using BambukWorkerML.Infrastructure.MercadoLibre;
using BambukWorkerML.Infrastructure.MercadoLibre.Auth;
using BambukWorkerML.Infrastructure.MercadoLibre.Ventas;
using BambukWorkerML.Infrastructure.Pedidos;
using BambukWorkerML.Interfaces;
using BambukWorkerML.Persistence;
using BambukWorkerML.Services;
using BambukWorkerML.Workers;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

// ─── Logging ───────────────────────────────────────────────────────────────
builder.Services.AddSerilog(config =>
    config.ReadFrom.Configuration(builder.Configuration));

// ─── EF Core — solo para la tabla Jobs ────────────────────────────────────
builder.Services.AddDbContext<WorkerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("BambukDB")));

// ─── SQL connection factory (para GenerarRemitoMLService) ──────────────────
builder.Services.AddScoped<ISqlConnectionFactory, SqlConnectionFactory>();

// ─── Settings ──────────────────────────────────────────────────────────────
builder.Services.Configure<AndretichApiSettings>(
    builder.Configuration.GetSection("AndretichApi"));
builder.Services.Configure<MercadoLibreSettings>(
    builder.Configuration.GetSection("MercadoLibre"));

// ─── MercadoLibre token provider — Singleton (semáforos compartidos) ───────
builder.Services.AddSingleton<IMercadoLibreTokenProvider, MercadoLibreTokenProvider>();

// ─── HTTP client hacia Andretich (timeout largo por Paljet) ───────────────
builder.Services.AddHttpClient<IAndretichService, AndretichService>((sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<AndretichApiSettings>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
});

// ─── HTTP client hacia MercadoLibre API ───────────────────────────────────
builder.Services.AddHttpClient<IMercadoLibreVentasService, MercadoLibreVentasService>((sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<MercadoLibreSettings>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

// ─── HTTP client hacia bambuk-api (notificaciones, best-effort) ───────────
builder.Services.AddHttpClient<BambukApiNotifier>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["BambukApi:BaseUrl"]!);
    client.DefaultRequestHeaders.Add("X-Api-Key", builder.Configuration["BambukApi:ApiKey"]);
    client.Timeout = TimeSpan.FromSeconds(10);
});

// ─── HTTP client hacia ServiciosAndretichAPI (Basic Auth) ──────────────────
builder.Services.AddHttpClient<ServiciosAndretichClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["ServiciosAndretichApi:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(90);

    var usuario = builder.Configuration["ServiciosAndretichApi:Usuario"];
    var password = builder.Configuration["ServiciosAndretichApi:Password"];
    var empId = builder.Configuration["ServiciosAndretichApi:EmpId"];

    var credenciales = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{usuario}:{password}"));
    client.DefaultRequestHeaders.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credenciales);
    client.DefaultRequestHeaders.Add("EmpID", empId);
});

// ─── Servicios de dominio ──────────────────────────────────────────────────
builder.Services.AddScoped<GenerarRemitoMLService>();
builder.Services.AddScoped<GenerarRemitoHandler>();
builder.Services.AddScoped<JobClaimService>();

// ─── Workers (cada uno corre en su propio loop) ────────────────────────────
builder.Services.AddHostedService<RemitosWorker>();
builder.Services.AddHostedService<FacturasWorker>();

var host = builder.Build();
host.Run();
