using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class RecordatoriosTests
{
    private class FakePushNotificationService : IPushNotificationService
    {
        public List<(int UserId, string Titulo, string Mensaje, string Ruta)> SentPushes { get; } = new();

        public Task<(string PublicKey, string PrivateKey, string Subject)> GetOrCreateVapidKeysAsync()
            => Task.FromResult(("pub", "priv", "mailto:test@omega.local"));

        public Task<string> GetPublicKeyAsync()
            => Task.FromResult("pub");

        public Task<PushEstadoUsuarioDto> GetEstadoUsuarioAsync(int userId, string? endpointActual)
            => Task.FromResult(new PushEstadoUsuarioDto(true, 1, "pub"));

        public Task<PushEstadoUsuarioDto> SuscribirAsync(int userId, PushSuscripcionRequest request, string? userAgent)
            => Task.FromResult(new PushEstadoUsuarioDto(true, 1, "pub"));

        public Task DesuscribirAsync(int userId, string? endpoint)
            => Task.CompletedTask;

        public Task<PushEnvioResultado> EnviarPushAUsuarioAsync(int userId, string titulo, string mensaje, string rutaDestino)
        {
            SentPushes.Add((userId, titulo, mensaje, rutaDestino));
            return Task.FromResult(new PushEnvioResultado(1, 1, 0, null));
        }
    }

    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas de Recordatorios y Notificaciones...");
        Console.WriteLine("==================================================");

        int passed = 0;
        int failed = 0;

        async Task AssertAsync(string testName, Func<Task> test)
        {
            try
            {
                await test();
                Console.WriteLine($"[PASS] {testName}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] {testName}: {ex.Message}");
                failed++;
            }
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source=file:recordatorios_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await DbInitializer.InitializeAsync(context);

        var admin = await context.Users.FirstAsync(u => u.Rol == "Administrador");
        var juan = new User { Nombre = "Juan Deudor", UserName = "juan_r", PasswordHash = "hash", Rol = "Omega", Activo = true };
        var maria = new User { Nombre = "María Al Corriente", UserName = "maria_r", PasswordHash = "hash", Rol = "Omega", Activo = true };
        var pedro = new User { Nombre = "Pedro No Asistió", UserName = "pedro_r", PasswordHash = "hash", Rol = "Omega", Activo = true };
        context.Users.AddRange(juan, maria, pedro);
        await context.SaveChangesAsync();

        var tesoreriaService = new TesoreriaService(context);
        var caja = await tesoreriaService.CreateCajaAsync(
            new CreateCajaRequest("Caja Test", "Efectivo", "General", 0m, "EFECTIVO"),
            admin.Id, admin.UserName);

        var deudasService = new DeudasEventosService(context);
        await deudasService.CreateActividadAsync(
            new CreateActividadDeudaRequest("Cuota Mensual", 200m, DateTime.UtcNow, "Mensualidad"),
            admin.UserName);
        await deudasService.CreateActividadAsync(
            new CreateActividadDeudaRequest("Retiro Especial", 300m, DateTime.UtcNow, "Retiro"),
            admin.UserName);

        // María paga ambas deudas -> saldo $0
        var deudasMaria = await context.AsignacionesActividadDeuda
            .Include(d => d.ActividadDeuda)
            .Where(d => d.UsuarioId == maria.Id)
            .ToListAsync();
        foreach (var d in deudasMaria)
        {
            await deudasService.RegistrarPagoAsync(
                d.Id,
                new RegistrarPagoDeudaRequest(d.ActividadDeuda!.Importe, "EFECTIVO", caja.Id, DateTime.UtcNow),
                admin.Id, admin.UserName, true);
        }

        // Pedro queda marcado como NO_ASISTIO en ambas -> saldo $0 pendiente
        var deudasPedro = await context.AsignacionesActividadDeuda.Where(d => d.UsuarioId == pedro.Id).ToListAsync();
        foreach (var d in deudasPedro)
        {
            d.Estado = "NO_ASISTIO";
        }
        await context.SaveChangesAsync();

        var fakePush = new FakePushNotificationService();
        var recordatoriosService = new RecordatoriosService(context, deudasService, fakePush);

        await AssertAsync("1. Permisos exclusivos para Administrador en DbInitializer", async () =>
        {
            var roles = await context.RolesPersonalizados.ToListAsync();
            var adminRol = roles.First(r => r.Nombre == "Administrador");
            var adminMods = JsonSerializer.Deserialize<List<string>>(adminRol.ModulosPermitidosJson) ?? new();
            var adminRecPerms = adminMods.Where(m => m.StartsWith("recordatorios_")).ToList();

            if (adminRecPerms.Count != 5)
                throw new Exception($"Se esperaban 5 permisos para Administrador, encontrados {adminRecPerms.Count}.");

            foreach (var rol in roles.Where(r => r.Nombre != "Administrador"))
            {
                var mods = JsonSerializer.Deserialize<List<string>>(rol.ModulosPermitidosJson) ?? new();
                if (mods.Any(m => m.StartsWith("recordatorios_")))
                    throw new Exception($"El rol '{rol.Nombre}' no debe tener permisos de recordatorios.");
            }
        });

        int recCampanitaId = 0;
        int recPushId = 0;

        await AssertAsync("2. Crear múltiples recordatorios semanales y editar/pausar", async () =>
        {
            var r1 = await recordatoriosService.CreateRecordatorioAsync(
                new CreateOrUpdateRecordatorioRequest(
                    "Recordatorio Semanal Campanita",
                    "Aviso de adeudos",
                    "DEUDAS_PENDIENTES",
                    "SEMANAL",
                    3, // Miércoles
                    "19:00",
                    "America/Merida",
                    false,
                    true,
                    "Aviso de adeudos",
                    "Tienes adeudos pendientes en Omega Tesorería.",
                    true),
                admin.UserName);
            recCampanitaId = r1.Id;

            var r2 = await recordatoriosService.CreateRecordatorioAsync(
                new CreateOrUpdateRecordatorioRequest(
                    "Recordatorio Semanal Push",
                    "Push semanal",
                    "DEUDAS_PENDIENTES",
                    "SEMANAL",
                    5, // Viernes
                    "09:30",
                    "America/Merida",
                    true,
                    false,
                    "Omega Tesorería",
                    "Tienes adeudos pendientes registrados. Revisa tu detalle en la app.",
                    true),
                admin.UserName);
            recPushId = r2.Id;

            var summary = await recordatoriosService.GetRecordatoriosAsync();
            if (summary.Total != 2 || summary.Activos != 2)
                throw new Exception("Deben existir 2 recordatorios activos.");

            await recordatoriosService.ToggleEstadoAsync(recPushId, admin.UserName);
            var toggled = (await recordatoriosService.GetRecordatoriosAsync()).Recordatorios.First(r => r.Id == recPushId);
            if (toggled.Activo)
                throw new Exception("El recordatorio 2 debió quedar pausado.");

            await recordatoriosService.ToggleEstadoAsync(recPushId, admin.UserName);
        });

        await AssertAsync("3. Ejecución programada notifica solo a deudores activos (1 por usuario aunque tenga 2 deudas)", async () =>
        {
            // Miércoles 2026-12-09 19:05 America/Merida (UTC-6)
            var tz = RecordatoriosService.ResolveTimeZone("America/Merida");
            var localWed = new DateTime(2026, 12, 9, 19, 5, 0, DateTimeKind.Unspecified);
            var utcWed = TimeZoneInfo.ConvertTimeToUtc(localWed, tz);

            int ejecutados = await recordatoriosService.ProcesarRecordatoriosPendientesAsync(utcWed);
            if (ejecutados != 1)
                throw new Exception($"Debió ejecutarse exactamente 1 recordatorio (recCampanitaId), ejecutados={ejecutados}.");

            var notifsJuan = await context.NotificacionesUsuario.Where(n => n.UsuarioId == juan.Id).ToListAsync();
            var notifsMaria = await context.NotificacionesUsuario.Where(n => n.UsuarioId == maria.Id).ToListAsync();
            var notifsPedro = await context.NotificacionesUsuario.Where(n => n.UsuarioId == pedro.Id).ToListAsync();

            if (notifsJuan.Count != 1)
                throw new Exception($"Juan tiene 2 deudas pero debe recibir 1 notificación, recibió {notifsJuan.Count}.");
            if (notifsMaria.Count != 0)
                throw new Exception("María pagó todo, no debe recibir notificación.");
            if (notifsPedro.Count != 0)
                throw new Exception("Pedro marcó NO_ASISTIO, no debe recibir notificación.");
            if (fakePush.SentPushes.Count != 0)
                throw new Exception("El recordatorio 1 solo tenía Campanita habilitada, no Push.");
        });

        await AssertAsync("4. Idempotencia: re-ejecutar en la misma ventana (incluso tras reinicio) no duplica", async () =>
        {
            var tz = RecordatoriosService.ResolveTimeZone("America/Merida");
            var localWed2 = new DateTime(2026, 12, 9, 19, 10, 0, DateTimeKind.Unspecified);
            var utcWed2 = TimeZoneInfo.ConvertTimeToUtc(localWed2, tz);

            var restartedService = new RecordatoriosService(context, deudasService, fakePush);
            int ejecutados2 = await restartedService.ProcesarRecordatoriosPendientesAsync(utcWed2);
            if (ejecutados2 != 0)
                throw new Exception($"No debió volver a ejecutarse en la misma ventana, ejecutados={ejecutados2}.");

            int totalEjecuciones = await context.RecordatorioEjecuciones.CountAsync(e => e.RecordatorioId == recCampanitaId);
            if (totalEjecuciones != 1)
                throw new Exception($"Se esperaba 1 ejecución en historial, encontradas {totalEjecuciones}.");
        });

        await AssertAsync("5. Independencia de canales: Push sin Campanita envía solo Push", async () =>
        {
            var tz = RecordatoriosService.ResolveTimeZone("America/Merida");
            // Viernes 2026-12-11 09:35 America/Merida
            var localFri = new DateTime(2026, 12, 11, 9, 35, 0, DateTimeKind.Unspecified);
            var utcFri = TimeZoneInfo.ConvertTimeToUtc(localFri, tz);

            int ejecutados = await recordatoriosService.ProcesarRecordatoriosPendientesAsync(utcFri);
            if (ejecutados != 1)
                throw new Exception($"Debió ejecutarse recPushId, ejecutados={ejecutados}.");

            if (fakePush.SentPushes.Count != 1 || fakePush.SentPushes[0].UserId != juan.Id)
                throw new Exception("Debió enviarse 1 notificación Push únicamente a Juan.");

            int notifsJuan = await context.NotificacionesUsuario.CountAsync(n => n.UsuarioId == juan.Id);
            if (notifsJuan != 1)
                throw new Exception("El recordatorio 2 tenía EnviarCampanita=false, no debió agregar notificación en campanita.");
        });

        await AssertAsync("6. Bandeja de campanita: leer y marcar como leídas", async () =>
        {
            var bandeja = await recordatoriosService.GetNotificacionesUsuarioAsync(juan.Id);
            if (bandeja.NoLeidas != 1 || bandeja.Notificaciones.Count != 1)
                throw new Exception("Juan debe tener 1 notificación no leída.");

            await recordatoriosService.MarcarNotificacionLeidaAsync(juan.Id, bandeja.Notificaciones[0].Id);
            var bandejaDespues = await recordatoriosService.GetNotificacionesUsuarioAsync(juan.Id);
            if (bandejaDespues.NoLeidas != 0)
                throw new Exception("La notificación debió quedar marcada como leída.");
        });

        await AssertAsync("7. Eliminar recordatorio", async () =>
        {
            await recordatoriosService.DeleteRecordatorioAsync(recPushId, admin.UserName);
            var summary = await recordatoriosService.GetRecordatoriosAsync();
            if (summary.Total != 1)
                throw new Exception("Debió quedar 1 recordatorio tras eliminar.");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resumen pruebas Recordatorios: {passed} aprobadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed > 0 ? 1 : 0;
    }
}
