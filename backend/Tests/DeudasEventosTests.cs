using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class DeudasEventosTests
{
    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas unitarias de Deudas y Abonos...");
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
            .UseSqlite($"Data Source=file:deudas_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        // Seed inicial
        var cajaEfectivo = new Caja { Nombre = "Caja Principal", Tipo = "EFECTIVO", Activa = true, SaldoActual = 0m, Finalidad = "Operacion", Descripcion = "Test" };
        var cajaTransf = new Caja { Nombre = "Caja Transferencias", Tipo = "TRANSFERENCIAS", Activa = true, SaldoActual = 0m, Finalidad = "Banco", Descripcion = "Test" };
        context.Cajas.AddRange(cajaEfectivo, cajaTransf);

        var userOmega = new User { UserName = "juan_omega", Nombre = "Juan Perez", Rol = "Omega", Activo = true, PasswordHash = "hash" };
        var userAdmin = new User { UserName = "admin_user", Nombre = "Admin Master", Rol = "Administrador", Activo = true, PasswordHash = "hash" };
        context.Users.AddRange(userOmega, userAdmin);
        await context.SaveChangesAsync();

        var service = new DeudasEventosService(context);

        // Test 1: Crear actividad y verificar asignación a Omega excluyendo Admin
        int actId = 0;
        int asignacionId = 0;
        await AssertAsync("1. Crear actividad y asignar automáticamente", async () =>
        {
            var act = await service.CreateActividadAsync(new CreateActividadDeudaRequest("Retiro Anual", 500m, DateTime.UtcNow, "Retiro"), "admin");
            actId = act.Id;
            if (act.TotalAsignados != 1) throw new Exception($"Total asignados esperado 1, obtenido {act.TotalAsignados}");
            var asig = await context.AsignacionesActividadDeuda.FirstOrDefaultAsync(a => a.ActividadDeudaId == actId && a.UsuarioId == userOmega.Id);
            if (asig == null) throw new Exception("No se encontró la asignación para el usuario Omega");
            asignacionId = asig.Id;
        });

        // Test 2: Abono parcial de $200 en Efectivo -> Estado PENDIENTE, Saldo $300
        await AssertAsync("2. Abono parcial de $200 en efectivo: estado Pendiente y saldo $300", async () =>
        {
            var res = await service.RegistrarPagoAsync(asignacionId, new RegistrarPagoDeudaRequest(200m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            if (res.Estado != "PENDIENTE") throw new Exception($"Estado esperado PENDIENTE, obtenido {res.Estado}");
            if (res.TotalAbonado != 200m) throw new Exception($"Total abonado esperado 200, obtenido {res.TotalAbonado}");
            if (res.SaldoPendiente != 300m) throw new Exception($"Saldo pendiente esperado 300, obtenido {res.SaldoPendiente}");
            if (res.DeudaCorrespondiente != 300m) throw new Exception($"Deuda correspondiente esperada 300, obtenido {res.DeudaCorrespondiente}");
            
            // Verificar saldo de caja y movimiento bancario
            var c = await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id);
            if (c.SaldoActual != 200m) throw new Exception($"Saldo caja esperado 200, obtenido {c.SaldoActual}");

            var op = await context.Operaciones.FirstOrDefaultAsync(o => o.TipoOperacion == "ENTRADA" && o.Importe == 200m);
            if (op == null) throw new Exception("No se generó el movimiento bancario ENTRADA de $200");
        });

        // Test 3: Rechazar abono mayor al saldo pendiente
        await AssertAsync("3. Rechazar abono superior al saldo pendiente ($350 > $300)", async () =>
        {
            bool rejected = false;
            try
            {
                await service.RegistrarPagoAsync(asignacionId, new RegistrarPagoDeudaRequest(350m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            if (!rejected) throw new Exception("No se rechazó el abono mayor al saldo pendiente");
        });

        // Test 4: Reglas estrictas de compatibilidad de cajas
        await AssertAsync("4. Rechazar efectivo en caja de transferencias y transferencia en caja de efectivo", async () =>
        {
            bool rej1 = false;
            try
            {
                await service.RegistrarPagoAsync(asignacionId, new RegistrarPagoDeudaRequest(100m, "EFECTIVO", cajaTransf.Id, DateTime.UtcNow), 1, "admin", true);
            }
            catch (InvalidOperationException) { rej1 = true; }

            bool rej2 = false;
            try
            {
                await service.RegistrarPagoAsync(asignacionId, new RegistrarPagoDeudaRequest(100m, "TRANSFERENCIA", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            }
            catch (InvalidOperationException) { rej2 = true; }

            if (!rej1 || !rej2) throw new Exception($"Fallo validación de cajas: rej1={rej1}, rej2={rej2}");
        });

        // Test 5: Abono complementario de $300 en Transferencia -> Estado PAGADO, Saldo $0
        int abonoTransfId = 0;
        await AssertAsync("5. Registrar abono de $300 por transferencia y verificar cambio a PAGADO", async () =>
        {
            var res = await service.RegistrarPagoAsync(asignacionId, new RegistrarPagoDeudaRequest(300m, "TRANSFERENCIA", cajaTransf.Id, DateTime.UtcNow), 1, "admin", true);
            if (res.Estado != "PAGADO") throw new Exception($"Estado esperado PAGADO, obtenido {res.Estado}");
            if (res.TotalAbonado != 500m) throw new Exception($"Total abonado esperado 500, obtenido {res.TotalAbonado}");
            if (res.SaldoPendiente != 0m) throw new Exception($"Saldo pendiente esperado 0, obtenido {res.SaldoPendiente}");
            if (res.DeudaCorrespondiente != 0m) throw new Exception($"Deuda correspondiente esperada 0, obtenido {res.DeudaCorrespondiente}");
            if (res.Abonos?.Count != 2) throw new Exception($"Esperados 2 abonos, encontrados {res.Abonos?.Count}");

            var cTransf = await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id);
            if (cTransf.SaldoActual != 300m) throw new Exception($"Saldo caja transferencia esperado 300, obtenido {cTransf.SaldoActual}");

            var abono = res.Abonos.First(a => a.FormaPago == "TRANSFERENCIA");
            abonoTransfId = abono.Id;
        });

        // Test 6: Reversión de un abono específico -> vuelve a PENDIENTE con saldo recalculado
        await AssertAsync("6. Revertir abono de $300: estado vuelve a PENDIENTE con saldo $300", async () =>
        {
            var res = await service.RevertirPagoAsync(asignacionId, new RevertirPagoDeudaRequest("Error de registro", abonoTransfId), 1, "admin", true);
            if (res.Estado != "PENDIENTE") throw new Exception($"Estado esperado PENDIENTE, obtenido {res.Estado}");
            if (res.TotalAbonado != 200m) throw new Exception($"Total abonado esperado 200, obtenido {res.TotalAbonado}");
            if (res.SaldoPendiente != 300m) throw new Exception($"Saldo pendiente esperado 300, obtenido {res.SaldoPendiente}");

            var cTransf = await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id);
            if (cTransf.SaldoActual != 0m) throw new Exception($"Saldo caja transferencia revertida esperado 0, obtenido {cTransf.SaldoActual}");

            var opReversa = await context.Operaciones.FirstOrDefaultAsync(o => o.TipoOperacion == "REVERSA" && o.Importe == 300m);
            if (opReversa == null) throw new Exception("No se generó el movimiento bancario REVERSA de $300");
        });

        // Test 7: Marcar NO_ASISTIO revirtiendo ingresos existentes (deuda $0, recaudación neta $0)
        await AssertAsync("7. Marcar No asistió con abonos previos revierte ingresos automáticamente", async () =>
        {
            var res = await service.CambiarEstadoAsync(asignacionId, new CambiarEstadoAsignacionRequest("NO_ASISTIO", "No pudo asistir"), 1, "admin", true);
            if (res.Estado != "NO_ASISTIO") throw new Exception($"Estado esperado NO_ASISTIO, obtenido {res.Estado}");
            if (res.SaldoPendiente != 0m) throw new Exception($"Saldo pendiente esperado 0, obtenido {res.SaldoPendiente}");
            if (res.TotalAbonado != 0m) throw new Exception($"Total abonado activo esperado 0, obtenido {res.TotalAbonado}");

            // Caja de efectivo de donde salieron los $200 originales debe quedar en 0
            var cEf = await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id);
            if (cEf.SaldoActual != 0m) throw new Exception($"Saldo caja efectivo tras reversion total esperado 0, obtenido {cEf.SaldoActual}");

            // Historial debe tener ambos abonos en REVERTIDO
            var historial = await context.HistorialPagosDeuda.Where(h => h.AsignacionActividadDeudaId == asignacionId).ToListAsync();
            if (historial.Any(h => h.Estado == "CONFIRMADO")) throw new Exception("Quedaron abonos sin revertir en historial");
        });

        // Test 8: Resumen global y cálculo de deuda de múltiples actividades
        await AssertAsync("8. Cálculo de deuda total en resumen global y detalle de usuario", async () =>
        {
            var act2 = await service.CreateActividadAsync(new CreateActividadDeudaRequest("Playera", 300m, DateTime.UtcNow, "Uniforme"), "admin");
            var act3 = await service.CreateActividadAsync(new CreateActividadDeudaRequest("Convivencia", 200m, DateTime.UtcNow, "Comida"), "admin");

            var asig2 = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == act2.Id && a.UsuarioId == userOmega.Id);
            var asig3 = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == act3.Id && a.UsuarioId == userOmega.Id);

            // Abono de $100 a Playera (saldo 200)
            await service.RegistrarPagoAsync(asig2.Id, new RegistrarPagoDeudaRequest(100m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            // Pago completo de $200 a Convivencia (saldo 0)
            await service.RegistrarPagoAsync(asig3.Id, new RegistrarPagoDeudaRequest(200m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);

            var global = await service.GetResumenGlobalAsync();
            var userResumen = global.Usuarios.First(u => u.UsuarioId == userOmega.Id);

            // Deuda esperada: Act1(NO_ASISTIO)=$0 + Act2(300-100)=$200 + Act3(PAGADO)=$0 -> Total Deuda = $200
            if (userResumen.DeudaTotal != 200m)
                throw new Exception($"Deuda total esperada 200, obtenida {userResumen.DeudaTotal}");

            if (userResumen.TotalPagado != 300m) // 100 de Playera + 200 de Convivencia
                throw new Exception($"Total pagado esperado 300, obtenido {userResumen.TotalPagado}");
        });

        // Test 9: Ajuste SALDO_PREVIO de $150 a actividad de $200 -> Saldo $50, Cajas intactas, 0 Operaciones nuevas
        int asigHistoricaId = 0;
        int ajustePerdonId = 0;
        await AssertAsync("9. Ajuste Saldo Previo ($150 sobre $200) reduce deuda a $50 sin afectar cajas ni bancos", async () =>
        {
            var saldoCajaEfAntes = (await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id)).SaldoActual;
            var saldoCajaTrAntes = (await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id)).SaldoActual;
            var opsAntes = await context.Operaciones.CountAsync();

            var actHist = await service.CreateActividadAsync(new CreateActividadDeudaRequest("Evento Histórico", 200m, DateTime.UtcNow.AddMonths(-2), "Carga inicial"), "admin");
            var asigHist = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == actHist.Id && a.UsuarioId == userOmega.Id);
            asigHistoricaId = asigHist.Id;

            var res = await service.RegistrarAjusteAsync(
                asigHistoricaId,
                new RegistrarAjusteDeudaRequest(150m, "SALDO_PREVIO", "Abono previo antes de usar Omega", DateTime.UtcNow),
                1, "admin", true);

            if (res.Estado != "PENDIENTE") throw new Exception($"Estado esperado PENDIENTE, obtenido {res.Estado}");
            if (res.TotalAjustes != 150m) throw new Exception($"TotalAjustes esperado 150, obtenido {res.TotalAjustes}");
            if (res.TotalAbonado != 0m) throw new Exception($"TotalAbonado esperado 0, obtenido {res.TotalAbonado}");
            if (res.SaldoPendiente != 50m) throw new Exception($"SaldoPendiente esperado 50, obtenido {res.SaldoPendiente}");

            var saldoCajaEfDespues = (await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id)).SaldoActual;
            var saldoCajaTrDespues = (await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id)).SaldoActual;
            var opsDespues = await context.Operaciones.CountAsync();

            if (saldoCajaEfDespues != saldoCajaEfAntes || saldoCajaTrDespues != saldoCajaTrAntes)
                throw new Exception("Las cajas no debieron modificarse por un ajuste de deuda.");
            if (opsDespues != opsAntes)
                throw new Exception($"No debió generarse ningún movimiento bancario. Ops antes={opsAntes}, después={opsDespues}");
        });

        // Test 10: Perdonar los $50 restantes -> Estado PAGADO, Saldo $0, Cajas intactas
        await AssertAsync("10. Perdonar deuda restante ($50) liquida la actividad a $0 sin afectar cajas", async () =>
        {
            var opsAntes = await context.Operaciones.CountAsync();
            var res = await service.RegistrarAjusteAsync(
                asigHistoricaId,
                new RegistrarAjusteDeudaRequest(50m, "PERDONAR_DEUDA", "Condonación aprobada", DateTime.UtcNow),
                1, "admin", true);

            if (res.Estado != "PAGADO") throw new Exception($"Estado esperado PAGADO, obtenido {res.Estado}");
            if (res.TotalAjustes != 200m) throw new Exception($"TotalAjustes esperado 200, obtenido {res.TotalAjustes}");
            if (res.TotalAbonado != 0m) throw new Exception($"TotalAbonado esperado 0, obtenido {res.TotalAbonado}");
            if (res.SaldoPendiente != 0m) throw new Exception($"SaldoPendiente esperado 0, obtenido {res.SaldoPendiente}");

            var opsDespues = await context.Operaciones.CountAsync();
            if (opsDespues != opsAntes) throw new Exception("No debió generarse ningún movimiento bancario al perdonar deuda.");

            ajustePerdonId = res.Ajustes!.First(a => a.TipoAjuste == "PERDONAR_DEUDA").Id;
        });

        // Test 11: Revertir ajuste de perdón -> Vuelve a PENDIENTE con saldo $50, historial queda REVERTIDO
        await AssertAsync("11. Revertir ajuste de deuda vuelve actividad a PENDIENTE con saldo $50 sin afectar cajas", async () =>
        {
            var opsAntes = await context.Operaciones.CountAsync();
            var res = await service.RevertirAjusteAsync(
                ajustePerdonId,
                new RevertirAjusteDeudaRequest("Se revierte condonación por error"),
                1, "admin", true);

            if (res.Estado != "PENDIENTE") throw new Exception($"Estado esperado PENDIENTE, obtenido {res.Estado}");
            if (res.TotalAjustes != 150m) throw new Exception($"TotalAjustes esperado 150, obtenido {res.TotalAjustes}");
            if (res.SaldoPendiente != 50m) throw new Exception($"SaldoPendiente esperado 50, obtenido {res.SaldoPendiente}");

            var ajRev = res.Ajustes!.First(a => a.Id == ajustePerdonId);
            if (ajRev.Estado != "REVERTIDO") throw new Exception($"El ajuste debió quedar REVERTIDO, está {ajRev.Estado}");

            var opsDespues = await context.Operaciones.CountAsync();
            if (opsDespues != opsAntes) throw new Exception("Revertir ajuste no debe generar operaciones bancarias.");
        });

        // Test 12: Rechazar ajuste mayor al saldo pendiente ($60 sobre $50)
        await AssertAsync("12. Rechazar ajuste superior al saldo pendiente para evitar saldos negativos", async () =>
        {
            bool rejected = false;
            try
            {
                await service.RegistrarAjusteAsync(
                    asigHistoricaId,
                    new RegistrarAjusteDeudaRequest(60m, "CORRECCION", "Intento excedido", DateTime.UtcNow),
                    1, "admin", true);
            }
            catch (InvalidOperationException) { rejected = true; }

            if (!rejected) throw new Exception("Se permitió un ajuste superior al saldo pendiente.");
        });

        // Test 13: Anular movimiento bancario desde TesoreriaService sincroniza Deudas (abonos parciales múltiples)
        var tesoreriaService = new TesoreriaService(context);
        int actSyncId = 0;
        int asigSyncId = 0;
        int abono1OpId = 0;
        await AssertAsync("13. Anular movimiento bancario desde TesoreriaService revierte abono específico en Deudas (pagos parciales)", async () =>
        {
            var saldoEfAntes = (await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id)).SaldoActual;
            var saldoTrAntes = (await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id)).SaldoActual;

            var actSync = await service.CreateActividadAsync(new CreateActividadDeudaRequest("Actividad Sync", 1000m, DateTime.UtcNow, "Sync test"), "admin");
            actSyncId = actSync.Id;
            var asigSync = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == actSyncId && a.UsuarioId == userOmega.Id);
            asigSyncId = asigSync.Id;

            var r1 = await service.RegistrarPagoAsync(asigSyncId, new RegistrarPagoDeudaRequest(300m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            abono1OpId = r1.Abonos!.First().OperacionTesoreriaId;
            await service.RegistrarPagoAsync(asigSyncId, new RegistrarPagoDeudaRequest(200m, "TRANSFERENCIA", cajaTransf.Id, DateTime.UtcNow), 1, "admin", true);

            // Anular el primer pago ($300) directamente desde Movimientos Bancarios (TesoreriaService)
            await tesoreriaService.AnularOperacionAsync(abono1OpId, "Caja equivocada", 1, "admin");

            var det = await service.GetDetalleUsuarioAsync(userOmega.Id);
            var asigActual = det!.Actividades.First(a => a.Id == asigSyncId);

            if (asigActual.SaldoPendiente != 800m)
                throw new Exception($"Saldo pendiente esperado 800, obtenido {asigActual.SaldoPendiente}");
            if (asigActual.TotalAbonado != 200m)
                throw new Exception($"Total abonado esperado 200, obtenido {asigActual.TotalAbonado}");

            var ab1 = asigActual.Abonos!.First(x => x.OperacionTesoreriaId == abono1OpId);
            if (ab1.Estado != "REVERTIDO")
                throw new Exception($"El abono #1 debió quedar REVERTIDO, está {ab1.Estado}");

            var saldoEfDespues = (await context.Cajas.FirstAsync(x => x.Id == cajaEfectivo.Id)).SaldoActual;
            var saldoTrDespues = (await context.Cajas.FirstAsync(x => x.Id == cajaTransf.Id)).SaldoActual;
            if (saldoEfDespues != saldoEfAntes)
                throw new Exception($"Caja efectivo debió quedar en {saldoEfAntes}, quedó {saldoEfDespues}");
            if (saldoTrDespues != saldoTrAntes + 200m)
                throw new Exception($"Caja transferencia debió conservar los +200");

            // Idempotencia: intentar anular de nuevo falla
            bool dupBlocked = false;
            try { await tesoreriaService.AnularOperacionAsync(abono1OpId, "Intento doble", 1, "admin"); }
            catch (InvalidOperationException) { dupBlocked = true; }
            if (!dupBlocked) throw new Exception("Se permitió anular dos veces la misma operación.");
        });

        // Test 14: Reconciliación automática del caso ya ocurrido en producción (Op anulada + abono aún CONFIRMADO)
        await AssertAsync("14. Reconciliación corrige pago inconsistente con operación ya anulada sin duplicar devolución en caja", async () =>
        {
            var rNuevo = await service.RegistrarPagoAsync(asigSyncId, new RegistrarPagoDeudaRequest(300m, "EFECTIVO", cajaEfectivo.Id, DateTime.UtcNow), 1, "admin", true);
            var abonoNuevo = rNuevo.Abonos!.First(x => x.Estado == "CONFIRMADO" && x.FormaPago == "EFECTIVO");

            // Simular estado inconsistente previo: operación marcada ANULADA, caja ya restada, pero HistorialPagoDeuda quedó CONFIRMADO
            var op = await context.Operaciones.FirstAsync(o => o.Id == abonoNuevo.OperacionTesoreriaId);
            op.Estado = "ANULADA";
            var cEf = await context.Cajas.FirstAsync(c => c.Id == cajaEfectivo.Id);
            cEf.SaldoActual -= 300m;
            var opRevSimulada = new Operacion
            {
                TipoOperacion = "REVERSA",
                OperacionRelacionadaId = op.Id,
                CajaOrigenId = cEf.Id,
                Importe = 300m,
                Concepto = "Reversa previa",
                Descripcion = "Anulado previamente en prod",
                Estado = "CONFIRMADA",
                UsuarioId = 1,
                UsuarioNombre = "admin",
                FechaOperacion = DateTime.UtcNow,
                FechaRegistro = DateTime.UtcNow
            };
            context.Operaciones.Add(opRevSimulada);
            await context.SaveChangesAsync();

            var saldoEfAntesReconciliar = cEf.SaldoActual;
            var opsAntesReconciliar = await context.Operaciones.CountAsync();

            await DbInitializer.ReconciliarPagosDeudaConOperacionesAnuladasAsync(context);
            // Segunda llamada debe ser 100% idempotente
            await DbInitializer.ReconciliarPagosDeudaConOperacionesAnuladasAsync(context);

            var abonoCorregido = await context.HistorialPagosDeuda.FirstAsync(h => h.Id == abonoNuevo.Id);
            if (abonoCorregido.Estado != "REVERTIDO")
                throw new Exception($"El abono debió quedar REVERTIDO tras reconciliación, está {abonoCorregido.Estado}");

            var saldoEfDespuesReconciliar = (await context.Cajas.FirstAsync(c => c.Id == cajaEfectivo.Id)).SaldoActual;
            var opsDespuesReconciliar = await context.Operaciones.CountAsync();
            if (saldoEfDespuesReconciliar != saldoEfAntesReconciliar || opsDespuesReconciliar != opsAntesReconciliar)
                throw new Exception("La reconciliación no debía alterar cajas ni crear nuevas operaciones.");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
