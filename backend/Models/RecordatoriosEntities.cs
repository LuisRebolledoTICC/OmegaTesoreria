namespace OmegaTesoreria.Api.Models;

/// <summary>
/// Configuración de recordatorio automático programable (ej. Deudas pendientes semanal).
/// </summary>
public class RecordatorioProgramado
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }

    /// <summary>DEUDAS_PENDIENTES (extensible a otros tipos)</summary>
    public string TipoRecordatorio { get; set; } = "DEUDAS_PENDIENTES";

    /// <summary>SEMANAL (extensible a otras frecuencias)</summary>
    public string Frecuencia { get; set; } = "SEMANAL";

    /// <summary>0=Domingo, 1=Lunes, 2=Martes, 3=Miércoles, 4=Jueves, 5=Viernes, 6=Sábado</summary>
    public int DiaSemana { get; set; } = 3;

    /// <summary>Hora local en formato HH:mm (ej. 19:00)</summary>
    public string HoraEnvio { get; set; } = "19:00";

    public string ZonaHoraria { get; set; } = "America/Merida";

    public bool EnviarPush { get; set; } = true;
    public bool EnviarCampanita { get; set; } = true;

    public string TituloNotificacion { get; set; } = "Recordatorio de deuda pendiente";
    public string MensajeNotificacion { get; set; } = "Hola, recuerda que tienes un saldo pendiente en Omega. Ingresa a la plataforma para consultar los detalles de tu deuda.";

    public bool Activo { get; set; } = true;
    public string? UltimaEjecucionLocal { get; set; }
    public DateTime? UltimoEnvioUtc { get; set; }

    public string CreadoPor { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public string? ModificadoPor { get; set; }
    public DateTime? FechaModificacion { get; set; }

    public ICollection<RecordatorioEjecucion> Ejecuciones { get; set; } = new List<RecordatorioEjecucion>();
}

/// <summary>
/// Registro de ejecución de un recordatorio con clave única para garantizar idempotencia.
/// </summary>
public class RecordatorioEjecucion
{
    public int Id { get; set; }
    public int RecordatorioId { get; set; }

    /// <summary>Clave de slot local (ej. 2026-12-09T19:00) única por recordatorio.</summary>
    public string ClaveEjecucion { get; set; } = string.Empty;

    public DateTime FechaEjecucionUtc { get; set; } = DateTime.UtcNow;
    public string FechaProgramadaLocal { get; set; } = string.Empty;

    public int TotalDestinatarios { get; set; }
    public int EnviadasCorrectamente { get; set; }
    public int Fallidas { get; set; }

    public string CanalesUtilizados { get; set; } = string.Empty;

    /// <summary>COMPLETADO | CON_ERRORES | SIN_DESTINATARIOS</summary>
    public string Estado { get; set; } = "COMPLETADO";

    public string? DetalleErroresJson { get; set; }
    public string? DestinatariosJson { get; set; }

    public RecordatorioProgramado? Recordatorio { get; set; }
}

/// <summary>
/// Notificación interna mostrada en la campanita de Omega por usuario.
/// </summary>
public class NotificacionUsuario
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public int? RecordatorioEjecucionId { get; set; }
    public int? RecordatorioId { get; set; }

    public string Titulo { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    public string Tipo { get; set; } = "RECORDATORIO_DEUDA";
    public string RutaDestino { get; set; } = "deudas";

    public bool Leida { get; set; } = false;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime? FechaLectura { get; set; }

    public User? Usuario { get; set; }
    public RecordatorioEjecucion? RecordatorioEjecucion { get; set; }
}

/// <summary>
/// Suscripción Web Push (VAPID) asociada a un dispositivo del usuario.
/// </summary>
public class PushSuscripcion
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public string? UserAgent { get; set; }
    public bool Activa { get; set; } = true;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime? UltimoEnvioUtc { get; set; }
    public string? UltimoError { get; set; }

    public User? Usuario { get; set; }
}

/// <summary>
/// Claves VAPID persistidas automáticamente si no se proporcionan por variables de entorno.
/// </summary>
public class VapidConfiguracion
{
    public int Id { get; set; }
    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;
    public string Subject { get; set; } = "mailto:tesoreria@omega.local";
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
}
