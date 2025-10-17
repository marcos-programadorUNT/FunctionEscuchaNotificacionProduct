using System;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;
using Azure.Storage.Blobs;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using Microsoft.Extensions.Configuration;
using log4net;
using System.Reflection;
namespace Company.Function;

public class EscuchaNotificacionProducto
{
    private readonly ILogger<EscuchaNotificacionProducto> _logger;
    private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod()!.DeclaringType);
    private readonly SqlConnection _connection;
    private readonly string _blobConnectionString;
    private readonly string _blobContainerName = "pdfsnotificacion"; // nombre del contenedor

    public EscuchaNotificacionProducto(ILogger<EscuchaNotificacionProducto> logger, SqlConnection connection,
        IConfiguration configuration)
    {
        _logger = logger;
        _connection = connection;
        _blobConnectionString =
            // 1) Variable de entorno (App Service / launchSettings)
            Environment.GetEnvironmentVariable("BlobStorageConnection")
            // 2) ConnectionStrings en appsettings.json (si lo guardas allí)
            ?? configuration.GetConnectionString("BlobStorageConnection")
            // 3) Clave suelta (appsettings.json)
            ?? configuration["BlobStorageConnection"]
            // 4) Azure Functions local.settings.json (está bajo "Values")
            ?? configuration["Values:BlobStorageConnection"]
            // si nada apareció, falla claramente
            ?? throw new InvalidOperationException("BlobStorageConnection no está definido.");
    }

    [Function(nameof(EscuchaNotificacionProducto))]
    public async Task Run(
        [ServiceBusTrigger("colanotificacion", Connection = "mensajeriaproducto_SERVICEBUS")]
        ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions)
    {
        _logger.LogInformation("Message ID: {id}", message.MessageId);
        _logger.LogInformation("Message Body: {body}", message.Body);
        _logger.LogInformation("Message Content-Type: {contentType}", message.ContentType);
        string contenido = message.Body.ToString();

        // Complete the message
        //await messageActions.CompleteMessageAsync(message);

        try
        {
            await _connection.OpenAsync();
            // Guardar el mensaje en la base de datos
            using var cmd = new SqlCommand("INSERT INTO dbo.Notificacion (Descripcion) VALUES (@Descripcion)", _connection);
            cmd.Parameters.AddWithValue("@Descripcion", message.Body.ToString());
            await cmd.ExecuteNonQueryAsync();
            _logger.LogInformation("✅ Mensaje guardado en la tabla Notificacion.");

            // Crear PDF temporal
            string pdfPath = Path.GetTempFileName().Replace(".tmp", ".pdf");
            CrearPdf(contenido, pdfPath);
            _logger.LogInformation("📄 PDF generado en {path}", pdfPath);

            // Subir PDF a Azure Blob Storage
            await SubirPdfABlobAsync(pdfPath);
            _logger.LogInformation("☁️ PDF subido correctamente a Azure Blob Storage.");

            // Limpieza
            if (File.Exists(pdfPath))
                File.Delete(pdfPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error al guardar el mensaje en la base de datos.");
            throw;
        }
        finally
        {
            await _connection.CloseAsync();
        }
    }

     private void CrearPdf(string contenido, string outputPath)
    {
        using var documento = new PdfDocument();
        var pagina = documento.AddPage();
        using var gfx = XGraphics.FromPdfPage(pagina);
        var fuente = new XFont("Arial", 14);
        gfx.DrawString(contenido, fuente, XBrushes.Black, new XRect(40, 60, pagina.Width - 80, pagina.Height - 100), XStringFormats.TopLeft);
        documento.Save(outputPath);
    }

    private async Task SubirPdfABlobAsync(string filePath)
    {
        var blobService = new BlobServiceClient(_blobConnectionString);
        var contenedor = blobService.GetBlobContainerClient(_blobContainerName);

        // Crear el contenedor si no existe
        await contenedor.CreateIfNotExistsAsync();

        string fileName = Path.GetFileName(filePath);
        var blobClient = contenedor.GetBlobClient(fileName);

        await using var stream = File.OpenRead(filePath);
        await blobClient.UploadAsync(stream, overwrite: true);
    }
}