using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmegaTesoreria.Api.Constants;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RecordatoriosController : ControllerBase
{
    private readonly IRecordatoriosService _recordatoriosService;
    private readonly IAuthService _authService;

    public RecordatoriosController(IRecordatoriosService recordatoriosService, IAuthService authService)
    {
        _recordatoriosService = recordatoriosService;
        _authService = authService;
    }

    private string GetUserName() => User.Identity?.Name ?? string.Empty;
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

    // GET: api/recordatorios
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (!await HasAnyPermissionAsync(
            Permissions.RecordatoriosConsultar,
            Permissions.RecordatoriosCrear,
            Permissions.RecordatoriosEditar,
            Permissions.RecordatoriosEliminar,
            Permissions.RecordatoriosHistorial))
            return Forbid();

        var data = await _recordatoriosService.GetRecordatoriosAsync();
        return Ok(data);
    }

    // POST: api/recordatorios
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrUpdateRecordatorioRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosCrear))
            return Forbid();

        try
        {
            var created = await _recordatoriosService.CreateRecordatorioAsync(request, GetUserName());
            return Ok(created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // PUT: api/recordatorios/{id}
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] CreateOrUpdateRecordatorioRequest request)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosEditar))
            return Forbid();

        try
        {
            var updated = await _recordatoriosService.UpdateRecordatorioAsync(id, request, GetUserName());
            return Ok(updated);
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

    // POST: api/recordatorios/{id}/toggle
    [HttpPost("{id}/toggle")]
    public async Task<IActionResult> Toggle(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosEditar))
            return Forbid();

        try
        {
            var updated = await _recordatoriosService.ToggleEstadoAsync(id, GetUserName());
            return Ok(updated);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // DELETE: api/recordatorios/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosEliminar))
            return Forbid();

        try
        {
            await _recordatoriosService.DeleteRecordatorioAsync(id, GetUserName());
            return Ok(new { message = "Recordatorio eliminado correctamente." });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    // GET: api/recordatorios/historial
    [HttpGet("historial")]
    public async Task<IActionResult> GetHistorial([FromQuery] int? recordatorioId = null)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosHistorial, Permissions.RecordatoriosConsultar))
            return Forbid();

        var data = await _recordatoriosService.GetHistorialEjecucionesAsync(recordatorioId);
        return Ok(data);
    }

    // POST: api/recordatorios/{id}/ejecutar-ahora
    [HttpPost("{id}/ejecutar-ahora")]
    public async Task<IActionResult> EjecutarAhora(int id)
    {
        if (!await HasAnyPermissionAsync(Permissions.RecordatoriosEditar, Permissions.RecordatoriosCrear))
            return Forbid();

        try
        {
            var ej = await _recordatoriosService.EjecutarRecordatorioPorIdAsync(id);
            return Ok(ej);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }
}
