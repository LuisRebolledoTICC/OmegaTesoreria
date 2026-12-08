namespace OmegaTesoreria.Api.DTOs;

public record RecordatorioDto(
    int Id,
    string Nombre,
    string? Descripcion,
    string TipoRecordatorio,
    string Frecuencia,
    int DiaSemana,
    string DiaSemanaNombre,
    string HoraEnvio,
    string ZonaHoraria,
    bool EnviarPush,
    bool EnviarCampanita,
    string TituloNotificacion,
    string MensajeNotificacion,
    bool Activo,
    DateTime? UltimoEnvioUtc,
    DateTime? ProximoEnvioUtc,
    string ProximoEnvioLocalTexto,
    string CreadoPor,
    DateTime FechaCreacion
);

public record CreateOrUpdateRecordatorioRequest(
    string Nombre,
    string? Descripcion,
    string TipoRecordatorio,
    string Frecuencia,
    int DiaSemana,
    string HoraEnvio,
    string? ZonaHoraria,
    bool EnviarPush,
    bool EnviarCampanita,
    string TituloNotificacion,
    string MensajeNotificacion,
    bool Activo = true
);

public record RecordatorioDestinatarioLogDto(
    int UsuarioId,
    string Nombre,
    bool CampanitaEnviada,
    bool PushEnviado,
    string? Error
);

public record RecordatorioEjecucionDto(
    int Id,
    int RecordatorioId,
    string RecordatorioNombre,
    string ClaveEjecucion,
    DateTime FechaEjecucionUtc,
    string FechaProgramadaLocal,
    int TotalDestinatarios,
    int EnviadasCorrectamente,
    int Fallidas,
    string CanalesUtilizados,
    string Estado,
    List<RecordatorioDestinatarioLogDto> Destinatarios,
    List<string> Errores
);

public record RecordatoriosResumenResponseDto(
    int Total,
    int Activos,
    int Pausados,
    List<RecordatorioDto> Recordatorios
);

public record NotificacionUsuarioDto(
    int Id,
    string Titulo,
    string Mensaje,
    string Tipo,
    string RutaDestino,
    bool Leida,
    DateTime FechaCreacion,
    DateTime? FechaLectura
);

public record NotificacionesBandejaDto(
    int NoLeidas,
    List<NotificacionUsuarioDto> Notificaciones
);

public record PushSuscripcionRequest(
    string Endpoint,
    string P256dh,
    string Auth
);

public record PushDispositivoDto(
    int Id,
    string Plataforma,
    string Navegador,
    string ProveedorPush,
    bool EsDispositivoActual,
    bool Activa,
    DateTime FechaCreacion,
    DateTime? UltimoEnvioUtc,
    string? UltimoError
);

public record PushEstadoUsuarioDto(
    bool SuscritoEnEsteDispositivo,
    int DispositivosActivos,
    string PublicKey,
    List<PushDispositivoDto>? Dispositivos = null
);

public record PushDiagnosticoEnvioDto(
    int DispositivoId,
    string ProveedorPush,
    string DiagnosticId,
    bool AceptadaPorServicioPush,
    int? HttpStatusCode,
    string? DetalleError,
    DateTime FechaEnvioUtc
);
