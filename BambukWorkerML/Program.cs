using BambukWorkerML.Handlers;
using BambukWorkerML.Infrastructure;
using BambukWorkerML.Infrastructure.Andretich;
using BambukWorkerML.Infrastructure.Facturas;
using BambukWorkerML.Infrastructure.MercadoLibre;
using BambukWorkerML.Infrastructure.MercadoLibre.Auth;
using BambukWorkerML.Infrastructure.MercadoLibre.Ventas;
using BambukWorkerML.Infrastructure.Pedidos;
using BambukWorkerML.Interfaces;
using BambukWorkerML.Persistence;
using BambukWorkerML.Services;
using BambukWorkerML.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog(config =>
    config.ReadFrom.Configuration(builder.Configuration));

builder.Services.AddDbContext<WorkerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("BambukDB")));

builder.Services.AddScoped<ISqlConnectionFactory, SqlConnectionFactory>();

builder.Services.Configure<AndretichApiSettings>(
    builder.Configuration.GetSection("ServiciosAndretichAPI"));
builder.Services.Configure<MercadoLibreSettings>(
    builder.Configuration.GetSection("MercadoLibre"));

builder.Services.AddSingleton<IMercadoLibreTokenProvider, MercadoLibreTokenProvider>();

builder.Services.AddHttpClient<IAndretichService, AndretichService>((sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<AndretichApiSettings>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
});

builder.Services.AddHttpClient<IMercadoLibreVentasService, MercadoLibreVentasService>((sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<MercadoLibreSettings>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHttpClient<BambukApiNotifier>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["BambukApi:BaseUrl"]!);
    client.DefaultRequestHeaders.Add("X-Api-Key", builder.Configuration["BambukApi:ApiKey"]);
    client.Timeout = TimeSpan.FromSeconds(10);
});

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

builder.Services.AddScoped<JobClaimService>();

builder.Services.AddScoped<GenerarRemitoMLService>();
builder.Services.AddScoped<GenerarRemitoHandler>();

builder.Services.AddScoped<GenerarFacturaMLService>();
builder.Services.AddScoped<GenerarFacturaHandler>();

builder.Services.AddScoped<ProcesarPedidoMLService>();
builder.Services.AddScoped<ProcesarPedidoHandler>();

builder.Services.AddHostedService<RemitosWorker>();
builder.Services.AddHostedService<FacturasWorker>();
builder.Services.AddHostedService<PedidosWorker>();

var host = builder.Build();
host.Run();
