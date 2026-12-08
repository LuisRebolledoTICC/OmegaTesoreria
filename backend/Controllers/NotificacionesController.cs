using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificacionesController : ControllerBase
{
    private readonly IRecordatoriosService _recordatoriosService;
    private readonly IPushNotificationService _pushService;

    public NotificacionesController(
        IRecordatoriosService recordatoriosService,
        IPushNotificationService pushService)
    {
        _recordatoriosService = recordatoriosService;
        _pushService = pushService;
    }

    private int GetUserId() => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");

    // GET: api/notificaciones
    [HttpGet]
    public async Task<IActionResult> GetBandeja()
    {
        var data = await _recordatoriosService.GetNotificacionesUsuarioAsync(GetUserId());
        return Ok(data);
    }

    // POST: api/notificaciones/{id}/leer
    [HttpPost("{id}/leer")]
    public async Task<IActionResult> MarcarLeida(int id)
    {
        await _recordatoriosService.MarcarNotificacionLeidaAsync(GetUserId(), id);
        return Ok(new { ok = true });
    }

    // POST: api/notificaciones/leer-todas
    [HttpPost("leer-todas")]
    public async Task<IActionResult> MarcarTodasLeidas()
    {
        await _recordatoriosService.MarcarTodasLeidasAsync(GetUserId());
        return Ok(new { ok = true });
    }

    // GET: api/notificaciones/push/estado
    [HttpGet("push/estado")]
    public async Task<IActionResult> GetPushEstado([FromQuery] string? endpoint = null)
    {
        var estado = await _pushService.GetEstadoUsuarioAsync(GetUserId(), endpoint);
        return Ok(estado);
    }

    // POST: api/notificaciones/push/suscribir
    [HttpPost("push/suscribir")]
    public async Task<IActionResult> Suscribir([FromBody] PushSuscripcionRequest request)
    {
        try
        {
            var ua = Request.Headers["User-Agent"].FirstOrDefault();
            var estado = await _pushService.SuscribirAsync(GetUserId(), request, ua);
            return Ok(estado);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/notificaciones/push/desuscribir
    [HttpPost("push/desuscribir")]
    public async Task<IActionResult> Desuscribir([FromQuery] string? endpoint = null)
    {
        await _pushService.DesuscribirAsync(GetUserId(), endpoint);
        var estado = await _pushService.GetEstadoUsuarioAsync(GetUserId(), null);
        return Ok(estado);
    }

    // DELETE: api/notificaciones/push/dispositivos/{dispositivoId}
    [HttpDelete("push/dispositivos/{dispositivoId}")]
    public async Task<IActionResult> DesuscribirDispositivo(int dispositivoId, [FromQuery] string? endpointActual = null)
    {
        try
        {
            await _pushService.DesuscribirPorIdAsync(GetUserId(), dispositivoId);
            var estado = await _pushService.GetEstadoUsuarioAsync(GetUserId(), endpointActual);
            return Ok(estado);
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // POST: api/notificaciones/push/prueba
    [HttpPost("push/prueba")]
    public async Task<IActionResult> EnviarPruebaPush([FromQuery] int? dispositivoId = null, [FromQuery] string? endpointActual = null)
    {
        try
        {
            var resultado = await _pushService.EnviarPruebaDispositivoAsync(GetUserId(), dispositivoId, endpointActual);
            return Ok(resultado);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
