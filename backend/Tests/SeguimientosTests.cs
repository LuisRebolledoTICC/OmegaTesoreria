using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class SeguimientosTests
{
    private static MemoryStream BuildExcelStream(params (string Nombres, string Paterno, string Materno)[] participantes)
    {
        var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Respuestas");
        ws.Cell(1, 1).Value = "Marca temporal";
        ws.Cell(1, 2).Value = "Correo";
        ws.Cell(1, 3).Value = "Teléfono";
        ws.Cell(1, 4).Value = "Nombre(s)";
        ws.Cell(1, 5).Value = "Apellido Paterno";
        ws.Cell(1, 6).Value = "Apellido Materno";
        ws.Cell(1, 7).Value = "Forma de pago";

        for (int i = 0; i < participantes.Length; i++)
        {
            ws.Cell(i + 2, 1).Value = $"1/12/2026 22:1{i}:30";
            ws.Cell(i + 2, 2).Value = $"correo{i}@test.com";
            ws.Cell(i + 2, 3).Value = "555-000-0000";
            ws.Cell(i + 2, 4).Value = participantes[i].Nombres;
            ws.Cell(i + 2, 5).Value = participantes[i].Paterno;
            ws.Cell(i + 2, 6).Value = participantes[i].Materno;
            ws.Cell(i + 2, 7).Value = "Efectivo";
        }

        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private static MemoryStream BuildInvalidExcelStream()
    {
        var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Invalido");
        ws.Cell(1, 1).Value = "Marca temporal";
        ws.Cell(1, 2).Value = "Otro dato";
        ws.Cell(2, 1).Value = "1/12/2026 22:15:30";
        ws.Cell(2, 2).Value = "Valor";
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas de Seguimiento de Retiros...");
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
            .UseSqlite($"Data Source=file:seguimientos_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var admin = new User { Nombre = "Admin Omega", UserName = "admin", PasswordHash = "hash", Rol = "Administrador", Activo = true };
        var juan = new User { Nombre = "Juan Pérez", UserName = "juan", PasswordHash = "hash", Rol = "Omega", Activo = true };
        var maria = new User { Nombre = "María López", UserName = "maria", PasswordHash = "hash", Rol = "Omega", Activo = true };
        var pedro = new User { Nombre = "Pedro Ruiz", UserName = "pedro", PasswordHash = "hash", Rol = "Omega", Activo = true };
        context.Users.AddRange(admin, juan, maria, pedro);
        await context.SaveChangesAsync();

        var tesoreriaService = new TesoreriaService(context);
        var cajaEfectivo = await tesoreriaService.CreateCajaAsync(
            new CreateCajaRequest("Caja General", "Efectivo", "General", 0m, "EFECTIVO"),
            admin.Id, admin.UserName);
        var cajaTransf = await tesoreriaService.CreateCajaAsync(
            new CreateCajaRequest("Caja Banco", "Transferencias", "Banco", 0m, "TRANSFERENCIAS"),
            admin.Id, admin.UserName);

        var deudasService = new DeudasEventosService(context);
        var actividad = await deudasService.CreateActividadAsync(
            new CreateActividadDeudaRequest("Retiro Pascua 2026", 500m, DateTime.UtcNow, "Cuota retiro"),
            admin.UserName);

        var seguimientosService = new SeguimientosService(context, deudasService);
        int seguimientoId = 0;

        await AssertAsync("1. Crear seguimiento vinculado a actividad existente en Deudas con usuarios Omega", async () =>
        {
            int actividadesAntes = await context.ActividadesDeuda.CountAsync();
            var det = await seguimientosService.CreateSeguimientoAsync(
                new CreateSeguimientoRequest("Seguimiento Retiro Pascua", actividad.Id, null),
                admin.UserName);
            seguimientoId = det.Resumen.Id;

            if (await context.ActividadesDeuda.CountAsync() != actividadesAntes)
                throw new Exception("No debió crearse una nueva actividad en Deudas.");
            if (det.Resumen.ParticipantesOmega != 3 || det.Resumen.Cuota != 500m)
                throw new Exception($"Esperado 3 usuarios Omega y cuota 500, obtenido {det.Resumen.ParticipantesOmega} y {det.Resumen.Cuota}");
        });

        await AssertAsync("2. Sincronizar Excel lee solo D+E+F desde fila 2, ignora Marca temporal/fila 1 y no duplica", async () =>
        {
            using var excel1 = BuildExcelStream(
                ("Juan", "Perez", ""),
                ("Carlos", "Externo", ""),
                ("Ana", "Externa", "Gómez"));
            var res1 = await seguimientosService.SincronizarExcelAsync(seguimientoId, excel1, admin.UserName);
            if (res1.AgregadosNuevos != 3 || res1.PosiblesCoincidenciasDetectadas < 1)
                throw new Exception($"Resultado inesperado sync 1: agregados={res1.AgregadosNuevos}, coincidencias={res1.PosiblesCoincidenciasDetectadas}");

            // Segunda sincronización con mismo contenido + uno faltante ("Ana Externa Gómez" ya no está): no duplica ni elimina
            using var excel2 = BuildExcelStream(("Juan", "Perez", ""), ("Carlos", "Externo", ""));
            var res2 = await seguimientosService.SincronizarExcelAsync(seguimientoId, excel2, admin.UserName);
            if (res2.AgregadosNuevos != 0 || res2.YaExistentesOmitidos != 2)
                throw new Exception($"Resultado inesperado sync 2: agregados={res2.AgregadosNuevos}, omitidos={res2.YaExistentesOmitidos}");

            var det = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            if (det.Participantes.Any(p => p.NombreCompleto.Contains("Marca temporal") || p.NombreCompleto.Contains("2026 22:1")))
                throw new Exception("Se importó la columna Marca temporal o la fila 1 como participante.");
            if (!det.Participantes.Any(p => p.NombreCompleto == "Ana Externa Gómez"))
                throw new Exception("No debió eliminarse Ana Externa Gómez al desaparecer del Excel.");
        });

        await AssertAsync("3. Relacionar participante de Excel con usuario Omega unifica en una sola persona", async () =>
        {
            var detAntes = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var extJuan = detAntes.Participantes.First(p => !p.EsOmega && p.NombreCompleto == "Juan Perez");
            var omJuan = detAntes.Participantes.First(p => p.EsOmega && p.UsuarioId == juan.Id);

            var detDespues = await seguimientosService.RelacionarParticipanteOmegaAsync(
                seguimientoId,
                new RelacionarParticipanteOmegaRequest(extJuan.Id, omJuan.Id),
                admin.UserName);

            if (detDespues.Participantes.Any(p => p.Id == extJuan.Id))
                throw new Exception("El registro externo redundante debió unificarse con el usuario Omega.");
            var unificado = detDespues.Participantes.First(p => p.Id == omJuan.Id);
            if (unificado.Origen != "OMEGA_VINCULADO" || unificado.NombreExcel != "Juan Perez" || unificado.UsuarioUserName != "juan")
                throw new Exception("No se conservó la relación con Excel o UsuarioUserName.");

            // Resincronizar no debe volver a agregar a "Juan Perez"
            using var excel3 = BuildExcelStream(("Juan", "Perez", ""));
            var res3 = await seguimientosService.SincronizarExcelAsync(seguimientoId, excel3, admin.UserName);
            if (res3.AgregadosNuevos != 0)
                throw new Exception("La sincronización volvió a duplicar al participante ya vinculado.");

            // Desvincular y volver a vincular sin alterar saldos ni duplicar
            var desvinculado = await seguimientosService.DesvincularParticipanteOmegaAsync(seguimientoId, omJuan.Id, admin.UserName);
            var extReaparecido = desvinculado.Participantes.First(p => !p.EsOmega && p.NombreExcel == "Juan Perez");
            var revinculado = await seguimientosService.RelacionarParticipanteOmegaAsync(
                seguimientoId,
                new RelacionarParticipanteOmegaRequest(extReaparecido.Id, omJuan.Id),
                admin.UserName);
            if (revinculado.Participantes.First(p => p.Id == omJuan.Id).Origen != "OMEGA_VINCULADO")
                throw new Exception("No se pudo revincular tras quitar relación.");
        });

        await AssertAsync("4. Pago Omega aplica a Deudas y genera una sola entrada a caja (con idempotencia)", async () =>
        {
            var det = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var omJuan = det.Participantes.First(p => p.UsuarioId == juan.Id);

            await seguimientosService.RegistrarPagoAsync(
                seguimientoId, omJuan.Id,
                new RegistrarPagoSeguimientoRequest(500m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow, "key-juan-1"),
                admin.Id, admin.UserName, isAdmin: true);

            // Reintento con misma clave idempotente no debe duplicar
            await seguimientosService.RegistrarPagoAsync(
                seguimientoId, omJuan.Id,
                new RegistrarPagoSeguimientoRequest(500m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow, "key-juan-1"),
                admin.Id, admin.UserName, isAdmin: true);

            var saldoCaja = (await context.Cajas.FirstAsync(c => c.Id == cajaEfectivo.Id)).SaldoActual;
            if (saldoCaja != 500m)
                throw new Exception($"Saldo de caja esperado 500, obtenido {saldoCaja}");

            var asigJuan = await context.AsignacionesActividadDeuda.FirstAsync(a => a.Id == omJuan.AsignacionActividadDeudaId);
            if (asigJuan.Estado != "PAGADO")
                throw new Exception($"La deuda de Juan en Deudas debía quedar PAGADO, está en {asigJuan.Estado}");
        });

        await AssertAsync("5. Pago externo genera entrada a caja sin crear deuda en Deudas", async () =>
        {
            int deudasAntes = await context.AsignacionesActividadDeuda.CountAsync();
            var det = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var extCarlos = det.Participantes.First(p => !p.EsOmega && p.NombreCompleto == "Carlos Externo");

            await seguimientosService.RegistrarPagoAsync(
                seguimientoId, extCarlos.Id,
                new RegistrarPagoSeguimientoRequest(500m, "TRANSFERENCIA", cajaTransf.Id, DateTime.UtcNow, "key-carlos-1"),
                admin.Id, admin.UserName, isAdmin: true);

            if (await context.AsignacionesActividadDeuda.CountAsync() != deudasAntes)
                throw new Exception("Un pago externo no debe crear deudas en el módulo Deudas.");

            var saldoBanco = (await context.Cajas.FirstAsync(c => c.Id == cajaTransf.Id)).SaldoActual;
            if (saldoBanco != 500m)
                throw new Exception($"Saldo banco esperado 500, obtenido {saldoBanco}");
        });

        await AssertAsync("6. Regla de No asistió (cancela deuda sin pago, conserva pago si ya pagó)", async () =>
        {
            var det = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var omJuan = det.Participantes.First(p => p.UsuarioId == juan.Id); // ya pagó
            var omMaria = det.Participantes.First(p => p.UsuarioId == maria.Id); // sin pago
            var extAna = det.Participantes.First(p => !p.EsOmega && p.NombreCompleto == "Ana Externa Gómez"); // sin pago

            // María (sin pago) -> NO_ASISTIO debe resolver su deuda en Deudas sin mover cajas
            await seguimientosService.CambiarAsistenciaAsync(
                seguimientoId, omMaria.Id, new CambiarAsistenciaRequest("NO_ASISTIO", "No pudo ir"),
                admin.Id, admin.UserName, isAdmin: true);
            var asigMaria = await context.AsignacionesActividadDeuda.FirstAsync(a => a.Id == omMaria.AsignacionActividadDeudaId);
            if (asigMaria.Estado != "NO_ASISTIO")
                throw new Exception("María debía quedar NO_ASISTIO en Deudas.");

            // Juan (ya pagó) -> NO_ASISTIO NO debe borrar ni revertir su pago real de $500
            await seguimientosService.CambiarAsistenciaAsync(
                seguimientoId, omJuan.Id, new CambiarAsistenciaRequest("NO_ASISTIO", "Canceló último momento"),
                admin.Id, admin.UserName, isAdmin: true);
            var saldoCaja = (await context.Cajas.FirstAsync(c => c.Id == cajaEfectivo.Id)).SaldoActual;
            if (saldoCaja != 500m)
                throw new Exception($"El pago previo de Juan no debió revertirse automáticamente. Caja={saldoCaja}");

            // Ana Externa -> NO_ASISTIO sin generar entrada a caja
            await seguimientosService.CambiarAsistenciaAsync(
                seguimientoId, extAna.Id, new CambiarAsistenciaRequest("NO_ASISTIO", null),
                admin.Id, admin.UserName, isAdmin: true);
        });

        await AssertAsync("7. Bloquear cierre con pendientes y permitir cerrar cuando todo está resuelto", async () =>
        {
            // Admin y Pedro aún tienen asistencia y pago pendientes -> debe rechazar cierre
            bool rechazoCierre = false;
            try
            {
                await seguimientosService.CerrarSeguimientoAsync(seguimientoId, admin.UserName);
            }
            catch (InvalidOperationException)
            {
                rechazoCierre = true;
            }
            if (!rechazoCierre)
                throw new Exception("No debió permitir cerrar el seguimiento con asistencias y pagos pendientes.");

            var det = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var pPedro = det.Participantes.First(p => p.UsuarioId == pedro.Id);
            var pCarlos = det.Participantes.First(p => !p.EsOmega && p.NombreCompleto == "Carlos Externo");

            await seguimientosService.CambiarAsistenciaAsync(seguimientoId, pPedro.Id, new CambiarAsistenciaRequest("NO_ASISTIO", null), admin.Id, admin.UserName, true);
            await seguimientosService.CambiarAsistenciaAsync(seguimientoId, pCarlos.Id, new CambiarAsistenciaRequest("ASISTIO", null), admin.Id, admin.UserName, true);

            var cerrado = await seguimientosService.CerrarSeguimientoAsync(seguimientoId, admin.UserName);
            if (cerrado.Resumen.Estado != "CERRADO")
                throw new Exception("El seguimiento debió cerrarse al no tener pendientes.");
        });

        await AssertAsync("8. Rechazar Excel sin columnas D/E/F y corregir manualmente registro con marca temporal", async () =>
        {
            await seguimientosService.ReabrirSeguimientoAsync(seguimientoId, admin.UserName);

            using var invalid = BuildInvalidExcelStream();
            bool rechazoInvalido = false;
            try
            {
                await seguimientosService.SincronizarExcelAsync(seguimientoId, invalid, admin.UserName);
            }
            catch (InvalidOperationException)
            {
                rechazoInvalido = true;
            }
            if (!rechazoInvalido)
                throw new Exception("Debió rechazar un archivo sin columnas D/E/F.");

            // Simular registro previo mal importado con marca temporal
            var malImportado = new SeguimientoParticipante
            {
                SeguimientoRetiroId = seguimientoId,
                NombreExcel = "1/12/2026 22:15:30",
                NombreNormalizado = "1/12/2026 22:15:30",
                Origen = "EXCEL_EXTERNO",
                EstadoAsistencia = "PENDIENTE",
                FechaRegistro = DateTime.UtcNow
            };
            context.SeguimientoParticipantes.Add(malImportado);
            await context.SaveChangesAsync();

            var detConFlag = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            var flagged = detConFlag.Participantes.First(p => p.Id == malImportado.Id);
            if (!flagged.EsPosibleMarcaTemporal)
                throw new Exception("Debió marcar EsPosibleMarcaTemporal = true.");

            var detCorregido = await seguimientosService.CorregirNombreParticipanteAsync(
                seguimientoId, malImportado.Id, new CorregirNombreParticipanteRequest("Lucía Méndez Torres"), admin.UserName);
            var yaCorregido = detCorregido.Participantes.First(p => p.Id == malImportado.Id);
            if (yaCorregido.NombreCompleto != "Lucía Méndez Torres" || yaCorregido.EsPosibleMarcaTemporal)
                throw new Exception("No se corrigió el nombre correctamente.");
        });

        await AssertAsync("9. Agregar participante manual (externo y Omega) sin duplicar y conservando al sincronizar Excel", async () =>
        {
            // Agregar externo manual
            var det1 = await seguimientosService.AgregarParticipanteManualAsync(
                seguimientoId,
                new AgregarParticipanteManualRequest("EXTERNO", "Sofía Manual Ramírez", null),
                admin.UserName);
            if (!det1.Participantes.Any(p => !p.EsOmega && p.NombreCompleto == "Sofía Manual Ramírez"))
                throw new Exception("No se agregó el participante externo manual.");

            // Rechazar duplicado externo
            bool rechazoDup = false;
            try
            {
                await seguimientosService.AgregarParticipanteManualAsync(
                    seguimientoId,
                    new AgregarParticipanteManualRequest("EXTERNO", "sofia manual ramirez", null),
                    admin.UserName);
            }
            catch (InvalidOperationException) { rechazoDup = true; }
            if (!rechazoDup)
                throw new Exception("Debió rechazar el participante externo duplicado.");

            // Nuevo usuario Omega creado después de la actividad -> agregarlo manualmente sin duplicar
            var nuevoOmega = new User { Nombre = "Elena Nueva", UserName = "elena", PasswordHash = "hash", Rol = "Omega", Activo = true };
            context.Users.Add(nuevoOmega);
            await context.SaveChangesAsync();

            var det2 = await seguimientosService.AgregarParticipanteManualAsync(
                seguimientoId,
                new AgregarParticipanteManualRequest("OMEGA", null, nuevoOmega.Id),
                admin.UserName);
            if (!det2.Participantes.Any(p => p.EsOmega && p.UsuarioId == nuevoOmega.Id))
                throw new Exception("No se agregó el usuario Omega manual.");

            // Rechazar duplicado Omega
            bool rechazoOmDup = false;
            try
            {
                await seguimientosService.AgregarParticipanteManualAsync(
                    seguimientoId,
                    new AgregarParticipanteManualRequest("OMEGA", null, nuevoOmega.Id),
                    admin.UserName);
            }
            catch (InvalidOperationException) { rechazoOmDup = true; }
            if (!rechazoOmDup)
                throw new Exception("Debió rechazar agregar dos veces al mismo usuario Omega.");

            // Sincronizar Excel conserva a Sofía Manual Ramírez
            using var excelKeep = BuildExcelStream(("Carlos", "Externo", ""));
            await seguimientosService.SincronizarExcelAsync(seguimientoId, excelKeep, admin.UserName);
            var det3 = await seguimientosService.GetSeguimientoDetalleAsync(seguimientoId);
            if (!det3.Participantes.Any(p => p.NombreCompleto == "Sofía Manual Ramírez"))
                throw new Exception("La sincronización de Excel eliminó al participante manual.");
        });

        await AssertAsync("10. Eliminar retiro revierte sus pagos (Cajas y Deudas) sin afectar otros movimientos ni permitir doble reversión", async () =>
        {
            // Crear una entrada ajena en Caja Efectivo para comprobar que no se toca
            var opAjena = await tesoreriaService.RegistrarEntradaAsync(
                new EntradaRequest { CajaId = cajaEfectivo.Id, Importe = 100m, Concepto = "Entrada ajena", Descripcion = "Otro módulo" },
                admin.Id, admin.UserName);

            var deudasActAntes = await context.ActividadesDeuda.CountAsync();
            var usersAntes = await context.Users.CountAsync();

            await seguimientosService.EliminarSeguimientoAsync(seguimientoId, admin.UserName);

            var listaActiva = await seguimientosService.GetSeguimientosAsync();
            if (listaActiva.Any(s => s.Id == seguimientoId))
                throw new Exception("El retiro eliminado no debe aparecer en el listado activo.");

            // Caja Efectivo tenía $500 (Juan) + $100 (opAjena) = $600 -> debe quedar en $100
            var saldoEfDespues = (await context.Cajas.FirstAsync(c => c.Id == cajaEfectivo.Id)).SaldoActual;
            if (saldoEfDespues != 100m)
                throw new Exception($"Saldo efectivo esperado 100, obtenido {saldoEfDespues}");

            // Caja Transferencias tenía $500 (Carlos externo) -> debe quedar en $0
            var saldoTrDespues = (await context.Cajas.FirstAsync(c => c.Id == cajaTransf.Id)).SaldoActual;
            if (saldoTrDespues != 0m)
                throw new Exception($"Saldo transferencias esperado 0, obtenido {saldoTrDespues}");

            // La entrada ajena debe seguir existiendo
            if (!await context.Operaciones.AnyAsync(o => o.Id == opAjena.Id))
                throw new Exception("Se eliminó una operación ajena al retiro.");

            // La actividad de Deudas y usuarios Omega deben seguir intactos
            if (await context.ActividadesDeuda.CountAsync() != deudasActAntes ||
                await context.Users.CountAsync() != usersAntes)
                throw new Exception("No debieron eliminarse actividades de Deudas ni usuarios Omega.");

            // El pago de Juan en Deudas debió revertirse (sin pagos confirmados para esa actividad)
            var asigJuan = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == actividad.Id && a.UsuarioId == juan.Id);
            if (await context.HistorialPagosDeuda.AnyAsync(h => h.AsignacionActividadDeudaId == asigJuan.Id && h.Estado == "CONFIRMADO"))
                throw new Exception("El pago Omega aplicado desde el retiro debió eliminarse de Deudas.");

            // Intentar eliminar por segunda vez debe fallar y no duplicar reversiones
            bool rechazoDoble = false;
            try
            {
                await seguimientosService.EliminarSeguimientoAsync(seguimientoId, admin.UserName);
            }
            catch (KeyNotFoundException) { rechazoDoble = true; }
            if (!rechazoDoble)
                throw new Exception("No debió permitir eliminar el mismo retiro dos veces.");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
