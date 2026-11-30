using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class ReportesPeriodoTests
{
    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas del Reporte General por Periodo...");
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
            .UseSqlite($"Data Source=file:reportes_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var admin = new User { Nombre = "Admin", UserName = "admin", PasswordHash = "hash", Rol = "Administrador", Activo = true };
        var omegaUser = new User { Nombre = "Integrante", UserName = "omega1", PasswordHash = "hash", Rol = "Omega", Activo = true };
        context.Users.AddRange(admin, omegaUser);
        await context.SaveChangesAsync();

        var tesoreriaService = new TesoreriaService(context);
        var authService = new AuthService(context, new ConfigurationBuilder().Build());
        var ventasService = new VentasService(context, tesoreriaService);
        var deudasService = new DeudasEventosService(context);
        var reportesService = new ReportesPeriodoService(context, authService);

        // Cajas: Caja A ($1000), Caja B ($0), Caja Negativa (-$50 simulado)
        var cajaA = await tesoreriaService.CreateCajaAsync(new CreateCajaRequest("Caja A", "Principal", "General", 1000m, "EFECTIVO"), admin.Id, "admin");
        var cajaB = await tesoreriaService.CreateCajaAsync(new CreateCajaRequest("Caja Banco", "Transferencias", "Banco", 0m, "TRANSFERENCIAS"), admin.Id, "admin");
        var cajaNeg = new Caja { Nombre = "Caja Negativa", Tipo = "EFECTIVO", Activa = true, SaldoActual = -50m, CreadoPor = "admin" };
        context.Cajas.Add(cajaNeg);
        await context.SaveChangesAsync();

        // Transferencia interna de $400 de Caja A -> Caja Banco (no debe duplicar ingresos/egresos!)
        await tesoreriaService.RegistrarTransferenciaAsync(
            new TransferenciaRequest { CajaOrigenId = cajaA.Id, CajaDestinoId = cajaB.Id, Importe = 400m, Observaciones = "Depósito banco" },
            admin.Id, "admin");

        // Egreso de $200 en Caja A
        await tesoreriaService.RegistrarSalidaAsync(
            new SalidaRequest { CajaId = cajaA.Id, Importe = 200m, Concepto = "Papelería" },
            admin.Id, "admin");

        // Venta en el periodo: Total $500 ($300 efectivo, $100 transferencia, $100 pendiente)
        var venta = await ventasService.CreateVentaAsync(new CreateVentaRequest("Venta Mayo", DateTime.UtcNow), "admin");
        var prod = await ventasService.SaveProductoAsync(
            venta.Id, null,
            new CreateOrUpdateProductoRequest("Taco", null, 1, new List<CreateOrUpdatePresentacionRequest> { new(null, "Orden", 100m, 1) }),
            "admin");
        int presId = prod.Presentaciones.First().Id;
        await ventasService.CreatePedidoAsync(venta.Id, new CreatePedidoRequest("C1", null, "ENTREGADO", new List<ItemPedidoRequest> { new(presId, 3) }, new List<PagoPedidoRequest> { new("EFECTIVO", 300m, null) }), "admin");
        await ventasService.CreatePedidoAsync(venta.Id, new CreatePedidoRequest("C2", null, "ENTREGADO", new List<ItemPedidoRequest> { new(presId, 1) }, new List<PagoPedidoRequest> { new("TRANSFERENCIA", 100m, "SPEI") }), "admin");
        await ventasService.CreatePedidoAsync(venta.Id, new CreatePedidoRequest("C3", null, "PENDIENTE", new List<ItemPedidoRequest> { new(presId, 1) }, new List<PagoPedidoRequest>()), "admin");

        // Deuda en el periodo: $500 asignados, $200 pagados, $300 pendientes
        var act = await deudasService.CreateActividadAsync(new CreateActividadDeudaRequest("Retiro", 500m, DateTime.UtcNow, "Retiro anual"), "admin");
        var asig = await context.AsignacionesActividadDeuda.FirstAsync(a => a.ActividadDeudaId == act.Id && a.UsuarioId == omegaUser.Id);
        await deudasService.RegistrarPagoAsync(asig.Id, new RegistrarPagoDeudaRequest(200m, "EFECTIVO", cajaA.Id, DateTime.UtcNow), admin.Id, "admin", true);

        await AssertAsync("1. Validar rechazo cuando fechaInicio > fechaFin", async () =>
        {
            bool rejected = false;
            try
            {
                await reportesService.GenerarDatosPeriodoAsync(DateTime.UtcNow.AddDays(5), DateTime.UtcNow, admin.Id, "admin", true);
            }
            catch (ArgumentException) { rejected = true; }
            if (!rejected) throw new Exception("Debió rechazar periodo con fecha inicial mayor que la final.");
        });

        await AssertAsync("2. Verificar totales financieros, transferencias sin duplicar y caja negativa", async () =>
        {
            var hoy = DateTime.UtcNow.Date;
            var rep = await reportesService.GenerarDatosPeriodoAsync(hoy.AddDays(-1), hoy.AddDays(1), admin.Id, "admin", true);

            // Ingresos: 1000 (apertura Caja A) + 200 (pago deuda) = 1200. (Transferencia 400 NO cuenta como ingreso!)
            // Egresos: 200 (salida Caja A). Balance = 1200 - 200 = 1000.
            if (rep.InformacionFinanciera.IngresosPeriodo != 1200m)
                throw new Exception($"Ingresos esperados 1200, obtenidos {rep.InformacionFinanciera.IngresosPeriodo}");
            if (rep.InformacionFinanciera.EgresosPeriodo != 200m)
                throw new Exception($"Egresos esperados 200, obtenidos {rep.InformacionFinanciera.EgresosPeriodo}");
            if (rep.InformacionFinanciera.TransferenciasInternasPeriodo != 400m)
                throw new Exception($"Transferencias esperadas 400, obtenidas {rep.InformacionFinanciera.TransferenciasInternasPeriodo}");

            // Saldos actuales: Caja A = 1000 - 400 - 200 + 200 = 600; Caja Banco = 400; Caja Neg = -50 -> Combinado = 950
            if (rep.InformacionFinanciera.TotalesCajas.SaldoActualCombinado != 950m)
                throw new Exception($"Saldo combinado esperado 950, obtenido {rep.InformacionFinanciera.TotalesCajas.SaldoActualCombinado}");

            var cNegItem = rep.InformacionFinanciera.Cajas.First(c => c.Id == cajaNeg.Id);
            if (cNegItem.SaldoActual != -50m)
                throw new Exception($"Caja negativa debió conservar -50, tuvo {cNegItem.SaldoActual}");
        });

        await AssertAsync("3. Verificar Ventas (vendido vs recibido vs pendiente + unidades) y Deudas agrupadas", async () =>
        {
            var hoy = DateTime.UtcNow.Date;
            var rep = await reportesService.GenerarDatosPeriodoAsync(hoy.AddDays(-1), hoy.AddDays(1), admin.Id, "admin", true);

            if (rep.Ventas.ImporteTotalVendido != 500m || rep.Ventas.TotalRecibidoReal != 400m || rep.Ventas.SaldoPendienteCobro != 100m)
                throw new Exception($"Ventas incorrectas: Vendido={rep.Ventas.ImporteTotalVendido}, Recibido={rep.Ventas.TotalRecibidoReal}, Pend={rep.Ventas.SaldoPendienteCobro}");

            var taco = rep.Ventas.ProductosMasVendidos.FirstOrDefault(p => p.ProductoNombre == "Taco");
            if (taco == null || taco.CantidadVendida != 5)
                throw new Exception($"Unidades de Taco esperadas 5, obtenidas {taco?.CantidadVendida}");

            if (rep.Deudas.ImporteAsignadoPeriodo != 500m || rep.Deudas.ImportePagadoPeriodo != 200m || rep.Deudas.ImportePendientePeriodo != 300m)
                throw new Exception($"Deudas incorrectas: Asig={rep.Deudas.ImporteAsignadoPeriodo}, Pag={rep.Deudas.ImportePagadoPeriodo}, Pend={rep.Deudas.ImportePendientePeriodo}");
        });

        await AssertAsync("4. Verificar filtrado estricto fuera del periodo", async () =>
        {
            var futuro = DateTime.UtcNow.Date.AddYears(1);
            var rep = await reportesService.GenerarDatosPeriodoAsync(futuro, futuro.AddDays(10), admin.Id, "admin", true);

            if (rep.InformacionFinanciera.IngresosPeriodo != 0m || rep.Ventas.TotalVentas != 0 || rep.Deudas.ImporteAsignadoPeriodo != 0m)
                throw new Exception("Un periodo futuro sin movimientos no debe incluir datos de hoy.");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
