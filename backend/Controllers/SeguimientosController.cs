using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Constants;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SeguimientosController : ControllerBase
{
    private readonly ISeguimientosService _seguimientosService;
    private readonly IAuthService _authService;
    private readonly AppDbContext _context;

    public SeguimientosController(
        ISeguimientosService seguimientosService,
        IAuthService authService,
        AppDbContext context)
    {
        _seguimientosService = seguimientosService;
        _authService = authService;
        _context = context;
    }

    private string GetUserName() => User.Identity?.Name ?? string.Empty;
    private int GetUserId() => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");
    private bool IsAdmin() => User.IsInRole("Administrador");

    private async Task<bool> HasAnyPermissionAsync(params string[] permisos)
    {
        if (IsAdmin()) return true;
        var userName = GetUserName();
        foreach (var p in permisos)
        {
            if (await _authService.HasPermissionAsync(userName, p))
                return true;
        }
        return false;
    }

    private Task<bool> CanViewAsync() => HasAnyPermissionAsync(
        Permissions.SeguimientosConsultar,
        Permissions.SeguimientosCrear,
        Permissions.SeguimientosSincronizar,
        Permissions.SeguimientosVincular,
        Permissions.SeguimientosPagosRegistrar,
        Permissions.SeguimientosAsistenciaEditar,
        Permissions.SeguimientosCerrar);

    // GET: api/seguimientos
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (!await CanViewAsync()) return Forbid();
        var data = await _seguimientosService.GetSeguimientosAsync();
        return Ok(data);
    }

    // GET: api/seguimientos/actividades-deuda
    [HttpGet("actividades-deuda")]
    public async Task<IActionResult> GetActividadesDeuda()
    {
        if (!await CanViewAsync()) return Forbid();
        var actividades = await _context.ActividadesDeuda
            .AsNoTracking()
            .Where(a => a.Activa)
            .OrderByDescending(a => a.FechaActividad)
            .Select(a => new
            {
                a.Id,
                a.Nombre,
                a.Importe,
                a.FechaActividad,
                a.Descripcion
            })
            .ToListAsync();
        return Ok(actividades);
    }

    // GET: api/seguimientos/{id}
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (!await CanViewAsync()) return Forbid();
        try
        {
            var data = await _seguimientosService.GetSeguimientoDetalleAsync(id);
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSeguimientoRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCrear)) return Forbid();
        try
        {
            var data = await _seguimientosService.CreateSeguimientoAsync(request, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // PUT: api/seguimientos/{id}
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateSeguimientoRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCrear)) return Forbid();
        try
        {
            var data = await _seguimientosService.UpdateSeguimientoAsync(id, request, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/sincronizar
    [HttpPost("{id}/sincronizar")]
    [RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> Sincronizar(int id, IFormFile? archivo)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosSincronizar, Permissions.SeguimientosCrear))
            return Forbid();

        try
        {
            if (archivo != null)
            {
                if (archivo.Length == 0)
                    return BadRequest(new { message = "El archivo Excel está vacío." });
                var ext = Path.GetExtension(archivo.FileName).ToLowerInvariant();
                if (ext != ".xlsx" && ext != ".xlsm")
                    return BadRequest(new { message = "Solo se admiten archivos Excel (.xlsx)." });

                await using var stream = archivo.OpenReadStream();
                var res = await _seguimientosService.SincronizarExcelAsync(id, stream, GetUserName());
                return Ok(res);
            }

            var result = await _seguimientosService.SincronizarExcelAsync(id, null, GetUserName());
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/relacionar
    [HttpPost("{id}/relacionar")]
    public async Task<IActionResult> Relacionar(int id, [FromBody] RelacionarParticipanteOmegaRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosVincular)) return Forbid();
        try
        {
            var data = await _seguimientosService.RelacionarParticipanteOmegaAsync(id, request, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/participantes/{participanteId}/desvincular
    [HttpPost("{id}/participantes/{participanteId}/desvincular")]
    public async Task<IActionResult> Desvincular(int id, int participanteId)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosVincular)) return Forbid();
        try
        {
            var data = await _seguimientosService.DesvincularParticipanteOmegaAsync(id, participanteId, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/participantes/{participanteId}/pagos
    [HttpPost("{id}/participantes/{participanteId}/pagos")]
    public async Task<IActionResult> RegistrarPago(int id, int participanteId, [FromBody] RegistrarPagoSeguimientoRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosPagosRegistrar)) return Forbid();
        try
        {
            var data = await _seguimientosService.RegistrarPagoAsync(
                id, participanteId, request, GetUserId(), GetUserName(), IsAdmin());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/participantes/{participanteId}/asistencia
    [HttpPost("{id}/participantes/{participanteId}/asistencia")]
    public async Task<IActionResult> CambiarAsistencia(int id, int participanteId, [FromBody] CambiarAsistenciaRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosAsistenciaEditar)) return Forbid();
        try
        {
            var data = await _seguimientosService.CambiarAsistenciaAsync(
                id, participanteId, request, GetUserId(), GetUserName(), IsAdmin());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/asistencia-lote
    [HttpPost("{id}/asistencia-lote")]
    public async Task<IActionResult> CambiarAsistenciaLote(int id, [FromBody] CambiarAsistenciaLoteRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosAsistenciaEditar)) return Forbid();
        try
        {
            var data = await _seguimientosService.CambiarAsistenciaLoteAsync(
                id, request, GetUserId(), GetUserName(), IsAdmin());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/cerrar
    [HttpPost("{id}/cerrar")]
    public async Task<IActionResult> Cerrar(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCerrar)) return Forbid();
        try
        {
            var data = await _seguimientosService.CerrarSeguimientoAsync(id, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/reabrir
    [HttpPost("{id}/reabrir")]
    public async Task<IActionResult> Reabrir(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCerrar)) return Forbid();
        try
        {
            var data = await _seguimientosService.ReabrirSeguimientoAsync(id, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // PUT: api/seguimientos/{id}/participantes/{participanteId}/nombre
    [HttpPut("{id}/participantes/{participanteId}/nombre")]
    public async Task<IActionResult> CorregirNombre(int id, int participanteId, [FromBody] CorregirNombreParticipanteRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCrear, Permissions.SeguimientosSincronizar, Permissions.SeguimientosVincular))
            return Forbid();
        try
        {
            var data = await _seguimientosService.CorregirNombreParticipanteAsync(id, participanteId, request, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // GET: api/seguimientos/{id}/usuarios-omega-disponibles
    [HttpGet("{id}/usuarios-omega-disponibles")]
    public async Task<IActionResult> GetUsuariosOmegaDisponibles(int id)
    {
        if (!await CanViewAsync()) return Forbid();
        try
        {
            var data = await _seguimientosService.GetUsuariosOmegaDisponiblesAsync(id);
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // POST: api/seguimientos/{id}/participantes
    [HttpPost("{id}/participantes")]
    public async Task<IActionResult> AgregarParticipanteManual(int id, [FromBody] AgregarParticipanteManualRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosCrear, Permissions.SeguimientosSincronizar, Permissions.SeguimientosVincular))
            return Forbid();
        try
        {
            var data = await _seguimientosService.AgregarParticipanteManualAsync(id, request, GetUserName());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // DELETE: api/seguimientos/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.SeguimientosEliminar))
            return Forbid();
        try
        {
            await _seguimientosService.EliminarSeguimientoAsync(id, GetUserName());
            return Ok(new { message = "Retiro eliminado y pagos asociados revertidos correctamente." });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }
}
