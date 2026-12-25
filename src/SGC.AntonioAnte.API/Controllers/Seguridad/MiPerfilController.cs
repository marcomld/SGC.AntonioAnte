using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[Authorize]
[Route("api/v1/seguridad/mi-perfil")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MiPerfilController : ControllerBase
{
    private readonly IMediator _mediator;
    public MiPerfilController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<IActionResult> Consultar(CancellationToken ct) =>
        Ok(await _mediator.Send(new MiPerfilQuery(), ct));

    // JWT obligatorio: no utiliza la cookie de refresh como autorización.
    [HttpPost("mfa/preparar-cambio")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Preparar(MfaReautenticarDto dto, CancellationToken ct)
    {
        var config = await _mediator.Send(new PrepararCambioMfaCommand(dto.Password, dto.Codigo,
            dto.UsarCodigoRecuperacion), ct);
        using var generador = new QRCodeGenerator();
        using var data = generador.CreateQrCode(config.UriOtpauth, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        return Ok(new MfaCambioConfiguracionDto
        {
            CambioId = config.CambioId, ClaveManual = config.ClaveManual,
            QrPngBase64 = Convert.ToBase64String(qr.GetGraphic(6)), ExpiraUtc = config.ExpiraUtc
        });
    }

    [HttpPost("mfa/confirmar-cambio")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Confirmar(MfaConfirmarCambioDto dto, CancellationToken ct) =>
        Ok(await _mediator.Send(new ConfirmarCambioMfaCommand(dto.CambioId, dto.Codigo), ct));

    [HttpPost("mfa/cancelar-cambio")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Cancelar(MfaCancelarCambioDto dto, CancellationToken ct) =>
        Ok(await _mediator.Send(new CancelarCambioMfaCommand(dto.CambioId), ct));

    [HttpPost("mfa/renovar-codigos")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Renovar(MfaReautenticarDto dto, CancellationToken ct)
    {
        if (dto.UsarCodigoRecuperacion)
            return BadRequest(new ErrorApiDto { Status = 400, Codigo = "MFA_CODIGO_INVALIDO",
                Mensaje = "Utilice el código de su autenticador.", TraceId = HttpContext.TraceIdentifier });
        return Ok(await _mediator.Send(new RenovarCodigosMfaCommand(dto.Password, dto.Codigo), ct));
    }
}
