using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class EvidenciasR2Tests
{
    private sealed class FakeR2StorageService : IR2StorageService
    {
        public Dictionary<string, (byte[] Data, string ContentType)> Objects { get; } = new();
        public bool IsConfigured { get; set; } = true;
        public string? BucketName => "omega-test-bucket";
        public bool FailNextUpload { get; set; }
        public bool FailNextDelete { get; set; }

        public async Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken cancellationToken = default)
        {
            if (FailNextUpload)
            {
                FailNextUpload = false;
                throw new IOException("Falla simulada de conexión con R2.");
            }
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            Objects[objectKey] = (ms.ToArray(), contentType);
        }

        public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Objects.ContainsKey(objectKey));

        public Task<R2ObjectResult?> GetObjectAsync(string objectKey, CancellationToken cancellationToken = default)
        {
            if (!Objects.TryGetValue(objectKey, out var entry))
                return Task.FromResult<R2ObjectResult?>(null);

            var resp = new Amazon.S3.Model.GetObjectResponse
            {
                ResponseStream = new MemoryStream(entry.Data),
                ContentLength = entry.Data.Length
            };
            resp.Headers.ContentType = entry.ContentType;
            return Task.FromResult<R2ObjectResult?>(new R2ObjectResult(resp));
        }

        public Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
        {
            if (FailNextDelete)
            {
                FailNextDelete = false;
                throw new IOException("Falla simulada al eliminar en R2.");
            }
            Objects.Remove(objectKey);
            return Task.CompletedTask;
        }
    }

    // PNG mínimo válido (magic bytes 89 50 4E 47 0D 0A 1A 0A + payload)
    private static byte[] CreateValidPngBytes() =>
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52 };

    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas de Evidencias en Cloudflare R2...");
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
            .UseSqlite($"Data Source=file:evidencias_r2_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var admin = new User { Nombre = "Admin", UserName = "admin", PasswordHash = "hash", Rol = "Administrador", Activo = true };
        var otroUsuario = new User { Nombre = "Externo", UserName = "externo", PasswordHash = "hash", Rol = "Tesorero", Activo = true };
        context.Users.AddRange(admin, otroUsuario);
        var area = new Area { Nombre = "Logística", Activa = true };
        var otraArea = new Area { Nombre = "Alabanza", Activa = true };
        context.Areas.AddRange(area, otraArea);
        await context.SaveChangesAsync();

        var tesoreriaService = new TesoreriaService(context);
        var caja = await tesoreriaService.CreateCajaAsync(
            new CreateCajaRequest("Caja General", "Principal", "General", 1000m, "EFECTIVO"),
            admin.Id, admin.UserName);

        var authService = new AuthService(context, new ConfigurationBuilder().Build());
        var fakeR2 = new FakeR2StorageService();
        var service = new PresupuestosService(context, authService, fakeR2);

        await service.AsignarPresupuestoAsync(
            new AsignarPresupuestoRequest(caja.Id, area.Id, 500m, DateTime.UtcNow, "Fondo"),
            admin.Id, admin.UserName);

        var mov = await service.RegistrarEgresoAsync(
            new RegistrarEgresoPresupuestoRequest(area.Id, "Compra ticket", 120m, DateTime.UtcNow, "Comprobante", null),
            admin.Id, admin.UserName, isAdmin: true);

        int evidenciaSubidaId = 0;

        await AssertAsync("1. Subir evidencia válida a R2 sin guardar Base64 en BD", async () =>
        {
            var png = CreateValidPngBytes();
            using var ms = new MemoryStream(png);
            var dto = await service.SubirEvidenciaAsync(mov.Id, ms, "ticket.png", "image/png", png.Length, admin.Id, admin.UserName, isAdmin: true);
            evidenciaSubidaId = dto.Id;

            var enBd = await context.PresupuestoEvidencias.FirstAsync(e => e.Id == dto.Id);
            if (enBd.DatosBase64 != null)
                throw new Exception("DatosBase64 debe ser null para nuevas evidencias.");
            if (string.IsNullOrWhiteSpace(enBd.ObjectKey) || !fakeR2.Objects.ContainsKey(enBd.ObjectKey))
                throw new Exception("El archivo no se almacenó correctamente en R2.");
            if (enBd.Almacenamiento != "R2")
                throw new Exception($"Almacenamiento esperado 'R2', obtenido '{enBd.Almacenamiento}'.");
        });

        await AssertAsync("2. Consultar movimiento no incluye contenido de imagen y visualizar valida permisos", async () =>
        {
            var det = await service.GetDetalleAreaAsync(area.Id, admin.Id, admin.UserName, isAdmin: true);
            var movDto = det.Movimientos.First(m => m.Id == mov.Id);
            if (movDto.Evidencias.Count != 1)
                throw new Exception("Debe haber 1 evidencia en el detalle.");

            using var contenido = await service.ObtenerEvidenciaContenidoAsync(evidenciaSubidaId, admin.Id, admin.UserName, isAdmin: true);
            using var readMs = new MemoryStream();
            await contenido.Stream.CopyToAsync(readMs);
            if (!readMs.ToArray().SequenceEqual(CreateValidPngBytes()))
                throw new Exception("Los bytes recuperados de R2 no coinciden con el archivo original.");

            bool bloqueado = false;
            try
            {
                await service.ObtenerEvidenciaContenidoAsync(evidenciaSubidaId, otroUsuario.Id, otroUsuario.UserName, isAdmin: false);
            }
            catch (UnauthorizedAccessException)
            {
                bloqueado = true;
            }
            if (!bloqueado)
                throw new Exception("Un usuario sin permiso en el área pudo consultar la evidencia.");
        });

        await AssertAsync("3. Rechazar archivo falso/ejecutable y no guardar evidencia si R2 falla", async () =>
        {
            var fakeExe = System.Text.Encoding.UTF8.GetBytes("MZ executable payload");
            bool rechazoExe = false;
            try
            {
                using var msExe = new MemoryStream(fakeExe);
                await service.SubirEvidenciaAsync(mov.Id, msExe, "virus.jpg", "image/jpeg", fakeExe.Length, admin.Id, admin.UserName, isAdmin: true);
            }
            catch (InvalidOperationException)
            {
                rechazoExe = true;
            }
            if (!rechazoExe)
                throw new Exception("Debió rechazar un archivo cuyo contenido no es imagen válida.");

            int countAntes = await context.PresupuestoEvidencias.CountAsync();
            fakeR2.FailNextUpload = true;
            bool falloR2 = false;
            try
            {
                var png = CreateValidPngBytes();
                using var ms = new MemoryStream(png);
                await service.SubirEvidenciaAsync(mov.Id, ms, "falla.png", "image/png", png.Length, admin.Id, admin.UserName, isAdmin: true);
            }
            catch (IOException)
            {
                falloR2 = true;
            }
            if (!falloR2)
                throw new Exception("Debió propagar el error de R2.");
            int countDespues = await context.PresupuestoEvidencias.CountAsync();
            if (countAntes != countDespues)
                throw new Exception("Se creó un registro incompleto en BD tras fallar R2.");
        });

        await AssertAsync("4. Eliminar evidencia de R2 y registrar pendiente si R2 falla sin alterar saldos", async () =>
        {
            var saldoAntes = (await context.PresupuestosArea.FirstAsync(p => p.AreaId == area.Id)).SaldoDisponible;
            fakeR2.FailNextDelete = true;
            await service.EliminarEvidenciaAsync(mov.Id, evidenciaSubidaId, admin.Id, admin.UserName, isAdmin: true);

            if (await context.PresupuestoEvidencias.AnyAsync(e => e.Id == evidenciaSubidaId))
                throw new Exception("La evidencia debió eliminarse de PresupuestoEvidencias.");

            int pendientes = await context.PresupuestoEvidenciasPendientesR2.CountAsync();
            if (pendientes != 1)
                throw new Exception($"Debió registrar 1 eliminación pendiente en R2, hay {pendientes}.");

            int reintentados = await service.ReintentarEliminacionesPendientesR2Async();
            if (reintentados != 1 || await context.PresupuestoEvidenciasPendientesR2.CountAsync() != 0)
                throw new Exception("El reintento de eliminación pendiente no limpió la cola.");

            var saldoDespues = (await context.PresupuestosArea.FirstAsync(p => p.AreaId == area.Id)).SaldoDisponible;
            if (saldoAntes != saldoDespues)
                throw new Exception("Eliminar evidencia alteró el saldo del presupuesto.");
        });

        await AssertAsync("5. Migrar evidencias Base64 existentes a R2 sin duplicar ni borrar Base64 original", async () =>
        {
            var legacyPng = CreateValidPngBytes();
            var legacyBase64 = "data:image/png;base64," + Convert.ToBase64String(legacyPng);
            var legacy = new PresupuestoEvidencia
            {
                MovimientoPresupuestoId = mov.Id,
                NombreArchivo = "legado.png",
                ContentType = "image/png",
                DatosBase64 = legacyBase64,
                Almacenamiento = "BASE64",
                FechaSubida = DateTime.UtcNow
            };
            context.PresupuestoEvidencias.Add(legacy);
            await context.SaveChangesAsync();

            var rep1 = await service.MigrarEvidenciasAR2Async(10);
            if (rep1.MigradasCorrectamente != 1 || rep1.FallidasEnLote != 0 || rep1.PendientesRestantes != 0)
                throw new Exception($"Reporte inesperado en migración 1: migradas={rep1.MigradasCorrectamente}, fallidas={rep1.FallidasEnLote}, pendientes={rep1.PendientesRestantes}");

            await context.Entry(legacy).ReloadAsync();
            if (string.IsNullOrWhiteSpace(legacy.ObjectKey) || !fakeR2.Objects.ContainsKey(legacy.ObjectKey))
                throw new Exception("La evidencia migrada no existe en R2.");
            if (string.IsNullOrWhiteSpace(legacy.DatosBase64))
                throw new Exception("No debe eliminarse DatosBase64 automáticamente tras migrar.");

            // Reejecución idempotente: no debe duplicar ni volver a migrar
            int objetosAntes = fakeR2.Objects.Count;
            var rep2 = await service.MigrarEvidenciasAR2Async(10);
            if (rep2.TotalEncontradasBase64 != 0 || fakeR2.Objects.Count != objetosAntes)
                throw new Exception("La reejecución duplicó o reprocesó evidencias ya migradas.");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
