using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmegaTesoreria.Api.Constants;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class PresupuestosController : ControllerBase
{
    private readonly IPresupuestosService _presupuestosService;
    private readonly IAuthService _authService;

    public PresupuestosController(IPresupuestosService presupuestosService, IAuthService authService)
    {
        _presupuestosService = presupuestosService;
        _authService = authService;
    }

    private string GetUserName() => User.Identity?.Name ?? "";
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

    // Verifica si el usuario SOLO tiene permiso de consulta (sin operaciones de escritura)
    private async Task<bool> HasOnlyReadPermissionAsync()
    {
        if (IsAdmin()) return false; // admin siempre puede escribir
        var userName = GetUserName();
        bool tieneConsultarTodos = await _authService.HasPermissionAsync(userName, Permissions.PresupuestosConsultarTodos);
        bool tieneConsultarMiArea = await _authService.HasPermissionAsync(userName, Permissions.PresupuestosConsultarMiArea);
        bool tieneOtrosPermisos = await _authService.HasPermissionAsync(userName, "presupuestos") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_asignar") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_devolver") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_egresos_registrar") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_egresos_editar") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_egresos_cancelar") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_ajustes") ||
                                  await _authService.HasPermissionAsync(userName, "presupuestos_administrar");
        return (tieneConsultarTodos || tieneConsultarMiArea) && !tieneOtrosPermisos;
    }

    // GET: api/presupuestos
    // Accesible con: consultar_mi_area, consultar_todos, presupuestos, presupuestos_ver_todos, presupuestos_administrar
    [HttpGet]
    public async Task<IActionResult> GetResumen()
    {
        if (!await HasAnyPermissionAsync(
            Permissions.PresupuestosConsultarMiArea,
            Permissions.PresupuestosConsultarTodos,
            "presupuestos", "presupuestos_ver_todos", "presupuestos_administrar"))
            return Forbid();

        var data = await _presupuestosService.GetResumenAreasAsync(GetUserId(), GetUserName(), IsAdmin());
        return Ok(data);
    }

    // GET: api/presupuestos/areas-activas
    // Solo para operaciones de escritura (asignar, devolver, ajustes) — no para solo-consulta
    [HttpGet("areas-activas")]
    public async Task<IActionResult> GetAreasActivas([FromServices] OmegaTesoreria.Api.Data.AppDbContext db)
    {
        if (!await HasAnyPermissionAsync("presupuestos", "presupuestos_ver_todos",
            "presupuestos_asignar", "presupuestos_devolver", "presupuestos_ajustes", "presupuestos_administrar"))
            return Forbid();

        var areas = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.Areas
                .Where(a => a.Activa)
                .OrderBy(a => a.Nombre)
                .Select(a => new { a.Id, a.Nombre })
        );
        return Ok(areas);
    }

    // GET: api/presupuestos/area/{areaId}
    // Accesible con permisos de consulta (mi area verifica que sea su área) y operativos
    [HttpGet("area/{areaId}")]
    public async Task<IActionResult> GetDetalleArea(int areaId)
    {
        if (!await HasAnyPermissionAsync(
            Permissions.PresupuestosConsultarMiArea,
            Permissions.PresupuestosConsultarTodos,
            "presupuestos", "presupuestos_ver_todos", "presupuestos_historial", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var data = await _presupuestosService.GetDetalleAreaAsync(areaId, GetUserId(), GetUserName(), IsAdmin());
            return Ok(data);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/asignar — BLOQUEADO para usuarios solo-consulta
    [HttpPost("asignar")]
    public async Task<IActionResult> Asignar([FromBody] AsignarPresupuestoRequest request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes asignar presupuesto." });

        if (!await HasAnyPermissionAsync("presupuestos_asignar", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.AsignarPresupuestoAsync(request, GetUserId(), GetUserName());
            return Ok(mov);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/egresos — BLOQUEADO para usuarios solo-consulta
    [HttpPost("egresos")]
    public async Task<IActionResult> RegistrarEgreso([FromBody] RegistrarEgresoPresupuestoRequest request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes registrar egresos." });

        if (!await HasAnyPermissionAsync("presupuestos_egresos_registrar", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.RegistrarEgresoAsync(request, GetUserId(), GetUserName(), IsAdmin());
            return Ok(mov);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // PUT: api/presupuestos/egresos/{id} — BLOQUEADO para usuarios solo-consulta
    [HttpPut("egresos/{id}")]
    public async Task<IActionResult> EditarEgreso(int id, [FromBody] EditarEgresoPresupuestoRequest request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes editar egresos." });

        if (!await HasAnyPermissionAsync("presupuestos_egresos_editar", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.EditarEgresoAsync(id, request, GetUserId(), GetUserName(), IsAdmin());
            return Ok(mov);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/egresos/{id}/cancelar — BLOQUEADO para usuarios solo-consulta
    [HttpPost("egresos/{id}/cancelar")]
    public async Task<IActionResult> CancelarEgreso(int id, [FromBody] CancelarEgresoPresupuestoRequest? request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes cancelar egresos." });

        if (!await HasAnyPermissionAsync("presupuestos_egresos_cancelar", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.CancelarEgresoAsync(
                id,
                request ?? new CancelarEgresoPresupuestoRequest(null),
                GetUserId(),
                GetUserName(),
                IsAdmin()
            );
            return Ok(mov);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/devolver — BLOQUEADO para usuarios solo-consulta
    [HttpPost("devolver")]
    public async Task<IActionResult> Devolver([FromBody] DevolverPresupuestoRequest request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes registrar devoluciones." });

        if (!await HasAnyPermissionAsync("presupuestos_devolver", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.DevolverPresupuestoAsync(request, GetUserId(), GetUserName());
            return Ok(mov);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/ajustes — BLOQUEADO para usuarios solo-consulta
    [HttpPost("ajustes")]
    public async Task<IActionResult> RegistrarAjuste([FromBody] AjustePresupuestoRequest request)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes registrar ajustes." });

        if (!await HasAnyPermissionAsync("presupuestos_ajustes", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var mov = await _presupuestosService.RegistrarAjusteAsync(request, GetUserId(), GetUserName());
            return Ok(mov);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ==================== EVIDENCIAS EN CLOUDFLARE R2 ====================

    // POST: api/presupuestos/egresos/{movimientoId}/evidencias
    [HttpPost("egresos/{movimientoId}/evidencias")]
    [RequestSizeLimit(25_000_000)]
    public async Task<IActionResult> SubirEvidencias(int movimientoId, [FromForm] List<IFormFile> archivos)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes subir evidencias." });

        if (!await HasAnyPermissionAsync("presupuestos_egresos_registrar", "presupuestos_egresos_editar", "presupuestos_administrar"))
            return Forbid();

        if (archivos == null || archivos.Count == 0)
            return BadRequest(new { message = "Debes seleccionar al menos una fotografía." });

        try
        {
            var subidas = new List<PresupuestoEvidenciaDto>();
            foreach (var archivo in archivos)
            {
                await using var stream = archivo.OpenReadStream();
                var dto = await _presupuestosService.SubirEvidenciaAsync(
                    movimientoId,
                    stream,
                    archivo.FileName,
                    archivo.ContentType,
                    archivo.Length,
                    GetUserId(),
                    GetUserName(),
                    IsAdmin());
                subidas.Add(dto);
            }
            return Ok(subidas);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // GET: api/presupuestos/evidencias/{evidenciaId}
    [HttpGet("evidencias/{evidenciaId}")]
    public async Task<IActionResult> ObtenerEvidencia(int evidenciaId)
    {
        if (!await HasAnyPermissionAsync(
            Permissions.PresupuestosConsultarMiArea,
            Permissions.PresupuestosConsultarTodos,
            "presupuestos", "presupuestos_ver_todos", "presupuestos_historial", "presupuestos_administrar"))
            return Forbid();

        try
        {
            var resultado = await _presupuestosService.ObtenerEvidenciaContenidoAsync(
                evidenciaId,
                GetUserId(),
                GetUserName(),
                IsAdmin());

            Response.RegisterForDispose(resultado);
            Response.Headers["Cache-Control"] = "private, max-age=300";
            return File(resultado.Stream, resultado.ContentType);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
    }

    // DELETE: api/presupuestos/egresos/{movimientoId}/evidencias/{evidenciaId}
    [HttpDelete("egresos/{movimientoId}/evidencias/{evidenciaId}")]
    public async Task<IActionResult> EliminarEvidencia(int movimientoId, int evidenciaId)
    {
        if (await HasOnlyReadPermissionAsync())
            return StatusCode(403, new { message = "Tu permiso es de solo consulta. No puedes eliminar evidencias." });

        if (!await HasAnyPermissionAsync("presupuestos_egresos_editar", "presupuestos_administrar"))
            return Forbid();

        try
        {
            await _presupuestosService.EliminarEvidenciaAsync(
                movimientoId,
                evidenciaId,
                GetUserId(),
                GetUserName(),
                IsAdmin());
            return Ok(new { message = "Evidencia eliminada correctamente." });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // GET: api/presupuestos/evidencias/estado-migracion-r2
    [HttpGet("evidencias/estado-migracion-r2")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> GetEstadoMigracionR2()
    {
        var estado = await _presupuestosService.GetEstadoMigracionR2Async();
        return Ok(estado);
    }

    // POST: api/presupuestos/evidencias/migrar-r2?batchSize=25
    [HttpPost("evidencias/migrar-r2")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> MigrarEvidenciasAR2([FromQuery] int batchSize = 25)
    {
        try
        {
            var reporte = await _presupuestosService.MigrarEvidenciasAR2Async(batchSize);
            return Ok(reporte);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // POST: api/presupuestos/evidencias/reintentar-eliminaciones-r2
    [HttpPost("evidencias/reintentar-eliminaciones-r2")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> ReintentarEliminacionesPendientesR2()
    {
        try
        {
            int eliminados = await _presupuestosService.ReintentarEliminacionesPendientesR2Async();
            return Ok(new { eliminados });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
