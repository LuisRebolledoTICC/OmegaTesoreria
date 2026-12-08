namespace OmegaTesoreria.Api.Services;

/// <summary>
/// Worker en segundo plano que evalúa cada minuto los recordatorios activos configurados en BD
/// usando la zona horaria America/Merida, sin requerir sesiones de administrador abiertas.
/// </summary>
public class RecordatoriosBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RecordatoriosBackgroundService> _logger;

    public RecordatoriosBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<RecordatoriosBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Pequeña espera inicial para que DbInitializer termine migraciones al arrancar
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IRecordatoriosService>();
                await service.ProcesarRecordatoriosPendientesAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar recordatorios programados en segundo plano.");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
