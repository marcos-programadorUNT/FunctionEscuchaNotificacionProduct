using System;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Data.SqlClient;
using Azure.Storage.Blobs;
using log4net;
using log4net.Config;
using System.Reflection;
using System.IO;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

// --- Validación temprana de variables de entorno ---
var sqlConnectionString = Environment.GetEnvironmentVariable("SqlConnectionString")
    ?? throw new InvalidOperationException("App setting 'SqlConnectionString' no está definida.");

var blobConnectionString =
    Environment.GetEnvironmentVariable("BlobStorageConnection") ??
    builder.Configuration["Values:BlobStorageConnection"] ??
    throw new InvalidOperationException("App setting 'BlobStorageConnection' no está definida.");

// --- Registro de servicios ---
// Registrar una fábrica que crea una nueva SqlConnection por invocación.
builder.Services.AddTransient<SqlConnection>(_ => new SqlConnection(sqlConnectionString));

// Registrar BlobServiceClient como singleton (recomendado).
builder.Services.AddSingleton(sp => new BlobServiceClient(blobConnectionString));

// Cargar log4net.config
log4net.Util.LogLog.InternalDebugging = true;
var repo = LogManager.GetRepository(typeof(Company.Function.EscuchaNotificacionProducto).Assembly);
XmlConfigurator.Configure(repo, new FileInfo("log4net.config"));
//var log = LogManager.GetLogger(typeof(Program));
//prueba temprana
var bootLog = LogManager.GetLogger(typeof(Program));
bootLog.Info("log4net inicializado en Functions (dotnet-isolated).");


builder.Build().Run();
