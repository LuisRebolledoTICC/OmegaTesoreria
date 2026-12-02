namespace OmegaTesoreria.Api.Models;

/// <summary>
/// Seguimiento de un retiro o actividad vinculado a una ActividadDeuda existente.
/// </summary>
public class SeguimientoRetiro
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int ActividadDeudaId { get; set; }
    public string? GoogleSheetsUrl { get; set; }

    /// <summary>ABIERTO | CERRADO</summary>
    public string Estado { get; set; } = "ABIERTO";

    public string CreadoPor { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime? UltimaSincronizacion { get; set; }
    public string? CerradoPor { get; set; }
    public DateTime? FechaCierre { get; set; }
    public bool Eliminado { get; set; } = false;
    public string? EliminadoPor { get; set; }
    public DateTime? FechaEliminacion { get; set; }

    public ActividadDeuda? ActividadDeuda { get; set; }
    public ICollection<SeguimientoParticipante> Participantes { get; set; } = new List<SeguimientoParticipante>();
    public ICollection<SeguimientoRetiroPago> Pagos { get; set; } = new List<SeguimientoRetiroPago>();
    public ICollection<SeguimientoRetiroHistorial> Historial { get; set; } = new List<SeguimientoRetiroHistorial>();
}

/// <summary>
/// Participante dentro de un seguimiento: usuario Omega, participante externo de Excel o ambos vinculados.
/// </summary>
public class SeguimientoParticipante
{
    public int Id { get; set; }
    public int SeguimientoRetiroId { get; set; }

    public int? UsuarioId { get; set; }
    public int? AsignacionActividadDeudaId { get; set; }

    public string? NombreExcel { get; set; }
    public string NombreNormalizado { get; set; } = string.Empty;

    /// <summary>OMEGA | EXCEL_EXTERNO | OMEGA_VINCULADO</summary>
    public string Origen { get; set; } = "OMEGA";

    /// <summary>PENDIENTE | ASISTIO | NO_ASISTIO</summary>
    public string EstadoAsistencia { get; set; } = "PENDIENTE";
    public DateTime? FechaAsistencia { get; set; }
    public string? AsistenciaRegistradaPor { get; set; }

    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;
    public DateTime? FechaVinculacion { get; set; }
    public string? VinculadoPor { get; set; }

    public SeguimientoRetiro? SeguimientoRetiro { get; set; }
    public User? Usuario { get; set; }
    public AsignacionActividadDeuda? AsignacionActividadDeuda { get; set; }
    public ICollection<SeguimientoRetiroPago> Pagos { get; set; } = new List<SeguimientoRetiroPago>();
}

/// <summary>
/// Registro de pago asociado al seguimiento (vinculado a Deudas para Omega o directo a Caja para externos).
/// </summary>
public class SeguimientoRetiroPago
{
    public int Id { get; set; }
    public int SeguimientoRetiroId { get; set; }
    public int ParticipanteId { get; set; }

    public decimal Importe { get; set; }

    /// <summary>EFECTIVO | TRANSFERENCIA</summary>
    public string FormaPago { get; set; } = string.Empty;
    public int CajaId { get; set; }
    public string CajaNombre { get; set; } = string.Empty;
    public DateTime FechaPago { get; set; } = DateTime.UtcNow;
    public string RegistradoPor { get; set; } = string.Empty;
    public int UsuarioRegistroId { get; set; }

    public int OperacionTesoreriaId { get; set; }
    public int? HistorialPagoDeudaId { get; set; }
    public bool EsExterno { get; set; }

    /// <summary>CONFIRMADO | REVERTIDO</summary>
    public string Estado { get; set; } = "CONFIRMADO";
    public string? IdempotencyKey { get; set; }
    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;

    public SeguimientoRetiro? SeguimientoRetiro { get; set; }
    public SeguimientoParticipante? Participante { get; set; }
    public Caja? Caja { get; set; }
}

/// <summary>
/// Bitácora de auditoría propia del seguimiento de retiro o actividad.
/// </summary>
public class SeguimientoRetiroHistorial
{
    public int Id { get; set; }
    public int SeguimientoRetiroId { get; set; }
    public int? ParticipanteId { get; set; }

    /// <summary>CREACION | SINCRONIZACION_EXCEL | VINCULACION_OMEGA | PAGO | ASISTENCIA | CIERRE | REAPERTURA</summary>
    public string TipoEvento { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string? DetalleJson { get; set; }
    public string UsuarioNombre { get; set; } = string.Empty;
    public DateTime FechaEvento { get; set; } = DateTime.UtcNow;

    public SeguimientoRetiro? SeguimientoRetiro { get; set; }
}
