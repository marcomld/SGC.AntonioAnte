using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;
using SGC.AntonioAnte.Application.Common.Interfaces;
using System;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad;
public class EmailService : IEmailService
{
    private const string MensajeErrorCliente =
        "No fue posible enviar el correo electrónico en este momento. Intente nuevamente más tarde.";
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailService> _logger;
    public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
    { _configuration = configuration; _logger = logger; }

    public async Task EnviarCorreoAsync(string paraEmail, string asunto, string cuerpoHtml)
    {
        if (string.IsNullOrWhiteSpace(paraEmail)) throw new ArgumentException("El correo de destino es obligatorio.", nameof(paraEmail));
        var servidor = _configuration["SmtpSettings:Servidor"];
        var usuario = _configuration["SmtpSettings:Usuario"];
        var clave = _configuration["SmtpSettings:Clave"];
        var remitenteEmail = _configuration["SmtpSettings:RemitenteEmail"] ?? usuario;
        var remitenteNombre = _configuration["SmtpSettings:RemitenteNombre"];
        if (string.IsNullOrWhiteSpace(servidor) || !int.TryParse(_configuration["SmtpSettings:Puerto"], out var puerto)
            || puerto < 1 || puerto > 65535 || string.IsNullOrWhiteSpace(remitenteEmail)
            || string.IsNullOrWhiteSpace(usuario) != string.IsNullOrWhiteSpace(clave))
        {
            _logger.LogError("Configuración SMTP incompleta o inválida.");
            throw new InvalidOperationException(MensajeErrorCliente);
        }

        try
        {
            var mensaje = new MimeMessage();
            mensaje.From.Add(new MailboxAddress(remitenteNombre ?? string.Empty, remitenteEmail));
            mensaje.To.Add(MailboxAddress.Parse(paraEmail));
            mensaje.Subject = asunto;
            mensaje.Body = new BodyBuilder { HtmlBody = cuerpoHtml }.ToMessageBody();
            using var smtp = new SmtpClient { Timeout = 20000 };
            // TLS obligatorio; no degradar a una transferencia sin cifrado.
            await smtp.ConnectAsync(servidor, puerto, puerto == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls);
            if (!string.IsNullOrWhiteSpace(usuario) && !string.IsNullOrWhiteSpace(clave))
                await smtp.AuthenticateAsync(usuario, clave);
            await smtp.SendAsync(mensaje);
            try { await smtp.DisconnectAsync(true); }
            catch (Exception ex)
            {
                // El servidor ya aceptó el mensaje; no marcarlo como fallo de envío por el QUIT.
                _logger.LogWarning("No se confirmó el cierre de SMTP ({Tipo}).", ex.GetType().Name);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError("Fallo en el envío SMTP ({Tipo}).", ex.GetType().Name);
            throw new InvalidOperationException(MensajeErrorCliente);
        }
    }
}
