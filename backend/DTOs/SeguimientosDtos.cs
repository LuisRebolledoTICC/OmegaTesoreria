namespace OmegaTesoreria.Api.DTOs;

public record SeguimientoResumenDto(
    int Id,
    string Nombre,
    int ActividadDeudaId,
    string ActividadDeudaNombre,
    decimal Cuota,
    string? GoogleSheetsUrl,
    string Estado,
    string CreadoPor,
    DateTime FechaCreacion,
    DateTime? UltimaSincronizacion,
    string? CerradoPor,
    DateTime? FechaCierre,
    int TotalParticipantes,
    int ParticipantesOmega,
    int ParticipantesExternos,
    int CantidadPagosSeguimiento,
    decimal MontoPagosSeguimiento,
    decimal TotalPagosRegistrados,
    decimal TotalPendientePago,
    int Asistentes,
    int NoAsistentes,
    int AsistenciasPendientes
);

public record SeguimientoParticipanteDto(
    int Id,
    int SeguimientoRetiroId,
    string NombreCompleto,
    string? NombreExcel,
    int? UsuarioId,
    string? UsuarioNombre,
    string? UsuarioUserName,
    int? AsignacionActividadDeudaId,
    string Origen,
    bool EsOmega,
    decimal Cuota,
    decimal TotalPagado,
    decimal TotalAjustado,
    decimal SaldoPendiente,
    string EstadoPago,
    string EstadoAsistencia,
    DateTime? FechaAsistencia,
    string? AsistenciaRegistradaPor,
    int? PosibleCoincidenciaParticipanteId,
    string? PosibleCoincidenciaNombre,
    bool EsPosibleMarcaTemporal
);

public record SeguimientoPagoDto(
    int Id,
    int ParticipanteId,
    string ParticipanteNombre,
    bool EsExterno,
    decimal Importe,
    string FormaPago,
    int CajaId,
    string CajaNombre,
    DateTime FechaPago,
    string RegistradoPor,
    int OperacionTesoreriaId,
    int? HistorialPagoDeudaId,
    string Estado
);

public record SeguimientoHistorialDto(
    int Id,
    int? ParticipanteId,
    string TipoEvento,
    string Descripcion,
    string UsuarioNombre,
    DateTime FechaEvento
);

public record SeguimientoDetalleDto(
    SeguimientoResumenDto Resumen,
    List<SeguimientoParticipanteDto> Participantes,
    List<SeguimientoPagoDto> Pagos,
    List<SeguimientoHistorialDto> Historial
);

public record CreateSeguimientoRequest(
    string Nombre,
    int ActividadDeudaId,
    string? GoogleSheetsUrl
);

public record UpdateSeguimientoRequest(
    string Nombre,
    string? GoogleSheetsUrl
);

public record CorregirNombreParticipanteRequest(
    string NombreCompleto
);

public record UsuarioOmegaDisponibleDto(
    int UsuarioId,
    string NombreCompleto,
    string UserName,
    string Rol,
    bool YaEnSeguimiento
);

public record AgregarParticipanteManualRequest(
    string Tipo, // OMEGA | EXTERNO
    string? NombreCompleto,
    int? UsuarioId
);

public record SincronizarSeguimientoResultDto(
    int TotalLeidosExcel,
    int AgregadosNuevos,
    int YaExistentesOmitidos,
    int PosiblesCoincidenciasDetectadas,
    DateTime FechaSincronizacion,
    string Mensaje
);

public record RelacionarParticipanteOmegaRequest(
    int ParticipanteExternoId,
    int ParticipanteOmegaId
);

public record RegistrarPagoSeguimientoRequest(
    decimal? Importe,
    string FormaPago,
    int CajaId,
    DateTime? FechaPago,
    string? IdempotencyKey
);

public record CambiarAsistenciaRequest(
    string EstadoAsistencia, // PENDIENTE | ASISTIO | NO_ASISTIO
    string? Motivo
);

public record CambioAsistenciaLoteItem(
    int ParticipanteId,
    string EstadoAsistencia
);

public record CambiarAsistenciaLoteRequest(
    List<CambioAsistenciaLoteItem> Cambios,
    string? Motivo
);
