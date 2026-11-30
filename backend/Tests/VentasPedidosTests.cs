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

public static class VentasPedidosTests
{
    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas unitarias de Ventas y Pedidos...");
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
            .UseSqlite($"Data Source=file:ventas_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var tesoreriaService = new TesoreriaService(context);
        var ventasService = new VentasService(context, tesoreriaService);

        int ventaId = 0;
        int presHotDogSencillo = 0;
        int presHotDogEspecial = 0;
        int presRefresco = 0;
        int pedido2Id = 0;
        int pedido3Id = 0;

        await AssertAsync("1. Crear venta con productos (incluyendo varias presentaciones) y registrar 3 pedidos", async () =>
        {
            var venta = await ventasService.CreateVentaAsync(
                new CreateVentaRequest("Venta Domingo", DateTime.UtcNow), "admin");
            ventaId = venta.Id;

            var prodHotDogs = await ventasService.SaveProductoAsync(
                ventaId,
                null,
                new CreateOrUpdateProductoRequest(
                    "Hot dogs",
                    "Hot dogs de la casa",
                    1,
                    new List<CreateOrUpdatePresentacionRequest>
                    {
                        new(null, "Sencillo", 30m, 1),
                        new(null, "Especial", 45m, 2)
                    }),
                "admin");

            var prodRefrescos = await ventasService.SaveProductoAsync(
                ventaId,
                null,
                new CreateOrUpdateProductoRequest(
                    "Refrescos",
                    "Bebidas frías",
                    2,
                    new List<CreateOrUpdatePresentacionRequest>
                    {
                        new(null, "Lata 355ml", 20m, 1)
                    }),
                "admin");

            presHotDogSencillo = prodHotDogs.Presentaciones.First(p => p.Nombre == "Sencillo").Id;
            presHotDogEspecial = prodHotDogs.Presentaciones.First(p => p.Nombre == "Especial").Id;
            presRefresco = prodRefrescos.Presentaciones.First().Id;

            // Pedido 1: 2 hot dogs (Sencillo) y 1 refresco
            await ventasService.CreatePedidoAsync(
                ventaId,
                new CreatePedidoRequest(
                    "Cliente 1",
                    null,
                    "PENDIENTE",
                    new List<ItemPedidoRequest>
                    {
                        new(presHotDogSencillo, 2),
                        new(presRefresco, 1)
                    },
                    new List<PagoPedidoRequest> { new("EFECTIVO", 80m, null) }),
                "admin");

            // Pedido 2: 1 hot dog (Especial) y 2 refrescos
            var ped2 = await ventasService.CreatePedidoAsync(
                ventaId,
                new CreatePedidoRequest(
                    "Cliente 2",
                    null,
                    "ENTREGADO",
                    new List<ItemPedidoRequest>
                    {
                        new(presHotDogEspecial, 1),
                        new(presRefresco, 2)
                    },
                    new List<PagoPedidoRequest> { new("TRANSFERENCIA", 85m, "REF-1") }),
                "admin");
            pedido2Id = ped2.Id;

            // Pedido 3: 3 hot dogs (Sencillo)
            var ped3 = await ventasService.CreatePedidoAsync(
                ventaId,
                new CreatePedidoRequest(
                    "Cliente 3",
                    null,
                    "PENDIENTE",
                    new List<ItemPedidoRequest>
                    {
                        new(presHotDogSencillo, 3)
                    },
                    new List<PagoPedidoRequest> { new("EFECTIVO", 90m, null) }),
                "admin");
            pedido3Id = ped3.Id;
        });

        await AssertAsync("2. Verificar conteo de pedidos (3) y unidades agrupadas (Hot dogs: 6, Refrescos: 3) en Detalle y Lista", async () =>
        {
            var detalle = await ventasService.GetVentaByIdAsync(ventaId)
                ?? throw new Exception("Venta no encontrada.");

            if (detalle.Metricas.TotalPedidos != 3)
                throw new Exception($"TotalPedidos esperado 3, obtenido {detalle.Metricas.TotalPedidos}");

            var hotDogs = detalle.Metricas.ProductosVendidos.FirstOrDefault(p => p.ProductoNombre == "Hot dogs");
            var refrescos = detalle.Metricas.ProductosVendidos.FirstOrDefault(p => p.ProductoNombre == "Refrescos");

            if (hotDogs == null || hotDogs.CantidadTotal != 6)
                throw new Exception($"Hot dogs esperado 6 unidades, obtenido {hotDogs?.CantidadTotal}");

            if (refrescos == null || refrescos.CantidadTotal != 3)
                throw new Exception($"Refrescos esperado 3 unidades, obtenido {refrescos?.CantidadTotal}");

            var lista = await ventasService.GetVentasAsync();
            var resumen = lista.First(v => v.Id == ventaId);
            if (resumen.TotalPedidos != 3)
                throw new Exception($"Resumen TotalPedidos esperado 3, obtenido {resumen.TotalPedidos}");

            var rHotDogs = resumen.ProductosVendidos.FirstOrDefault(p => p.ProductoNombre == "Hot dogs");
            var rRefrescos = resumen.ProductosVendidos.FirstOrDefault(p => p.ProductoNombre == "Refrescos");
            if (rHotDogs?.CantidadTotal != 6 || rRefrescos?.CantidadTotal != 3)
                throw new Exception($"Resumen productos incorrecto: Hot dogs={rHotDogs?.CantidadTotal}, Refrescos={rRefrescos?.CantidadTotal}");
        });

        await AssertAsync("3. Editar Pedido 2 (cambiar a 4 hot dogs y 0 refrescos) actualiza conteo a Hot dogs: 9, Refrescos: 1", async () =>
        {
            await ventasService.UpdatePedidoAsync(
                ventaId,
                pedido2Id,
                new CreatePedidoRequest(
                    "Cliente 2 Editado",
                    null,
                    "ENTREGADO",
                    new List<ItemPedidoRequest>
                    {
                        new(presHotDogSencillo, 4)
                    },
                    new List<PagoPedidoRequest> { new("TRANSFERENCIA", 120m, "REF-1") }),
                "admin");

            var detalle = await ventasService.GetVentaByIdAsync(ventaId)!;
            var hotDogs = detalle!.Metricas.ProductosVendidos.First(p => p.ProductoNombre == "Hot dogs").CantidadTotal;
            var refrescos = detalle.Metricas.ProductosVendidos.First(p => p.ProductoNombre == "Refrescos").CantidadTotal;

            if (hotDogs != 9 || refrescos != 1)
                throw new Exception($"Esperado Hot dogs=9, Refrescos=1; obtenido Hot dogs={hotDogs}, Refrescos={refrescos}");
        });

        await AssertAsync("4. Cancelar Pedido 3 descuenta sus 3 hot dogs del conteo de unidades (Hot dogs: 6, Refrescos: 1)", async () =>
        {
            await ventasService.CancelarPedidoAsync(ventaId, pedido3Id, "admin");

            var detalle = await ventasService.GetVentaByIdAsync(ventaId)!;
            if (detalle!.Metricas.TotalPedidos != 3 || detalle.Metricas.PedidosCancelados != 1)
                throw new Exception($"Conteo pedidos inesperado: Total={detalle.Metricas.TotalPedidos}, Cancelados={detalle.Metricas.PedidosCancelados}");

            var hotDogs = detalle.Metricas.ProductosVendidos.First(p => p.ProductoNombre == "Hot dogs").CantidadTotal;
            var refrescos = detalle.Metricas.ProductosVendidos.First(p => p.ProductoNombre == "Refrescos").CantidadTotal;

            if (hotDogs != 6 || refrescos != 1)
                throw new Exception($"Tras cancelar esperado Hot dogs=6, Refrescos=1; obtenido Hot dogs={hotDogs}, Refrescos={refrescos}");
        });

        // Test 5 & 6: Entradas separadas de Efectivo y Transferencia en Ventas y cancelación individual
        int ventaSepId = 0;
        int cajaEfId = 0;
        int cajaTrId = 0;
        int opTrId = 0;
        await AssertAsync("5. Registrar entrada de Efectivo ($300) y Transferencia ($200) por separado en Ventas", async () =>
        {
            var cEf = new Caja { Nombre = "Caja Efectivo Venta", Tipo = "EFECTIVO", Activa = true, SaldoActual = 0m };
            var cTr = new Caja { Nombre = "Banco Transferencias", Tipo = "TRANSFERENCIAS", Activa = true, SaldoActual = 0m };
            context.Cajas.AddRange(cEf, cTr);
            await context.SaveChangesAsync();
            cajaEfId = cEf.Id;
            cajaTrId = cTr.Id;

            var vSep = await ventasService.CreateVentaAsync(new CreateVentaRequest("Venta Mixta", DateTime.UtcNow), "admin");
            ventaSepId = vSep.Id;

            var prod = await ventasService.SaveProductoAsync(
                ventaSepId,
                null,
                new CreateOrUpdateProductoRequest("Combo", null, 1, new List<CreateOrUpdatePresentacionRequest> { new(null, "Única", 100m, 1) }),
                "admin");
            int presId = prod.Presentaciones.First().Id;

            await ventasService.CreatePedidoAsync(
                ventaSepId,
                new CreatePedidoRequest("Ef", null, "ENTREGADO", new List<ItemPedidoRequest> { new(presId, 3) }, new List<PagoPedidoRequest> { new("EFECTIVO", 300m, null) }),
                "admin");

            await ventasService.CreatePedidoAsync(
                ventaSepId,
                new CreatePedidoRequest("Tr", null, "ENTREGADO", new List<ItemPedidoRequest> { new(presId, 2) }, new List<PagoPedidoRequest> { new("TRANSFERENCIA", 200m, "SPEI-1") }),
                "admin");

            // 1) Ingresar solo Efectivo
            var resEf = await ventasService.RealizarEntradaAsync(
                ventaSepId,
                new RealizarEntradaVentaRequest(cajaEfId, null, RegistrarEfectivo: true, RegistrarTransferencia: false),
                1, "admin");

            if (resEf.ImporteEfectivo != 300m || resEf.ImporteTransferencia != 0m)
                throw new Exception($"Importes inesperados en entrada solo efectivo: Ef={resEf.ImporteEfectivo}, Tr={resEf.ImporteTransferencia}");

            var det1 = await ventasService.GetVentaByIdAsync(ventaSepId)!;
            if (det1!.Estado != "ABIERTA" || !det1.EntradaEfectivoOperacionId.HasValue || det1.EntradaTransferenciaOperacionId.HasValue)
                throw new Exception($"La venta debía seguir ABIERTA con solo efectivo ingresado. Estado={det1.Estado}");

            // Evitar duplicado de entrada de efectivo
            bool dupEf = false;
            try
            {
                await ventasService.RealizarEntradaAsync(ventaSepId, new RealizarEntradaVentaRequest(cajaEfId, null, true, false), 1, "admin");
            }
            catch (InvalidOperationException) { dupEf = true; }
            if (!dupEf) throw new Exception("Se permitió duplicar la entrada de efectivo.");

            // 2) Ingresar después Transferencia -> cierra venta
            var resTr = await ventasService.RealizarEntradaAsync(
                ventaSepId,
                new RealizarEntradaVentaRequest(null, cajaTrId, RegistrarEfectivo: false, RegistrarTransferencia: true),
                1, "admin");
            opTrId = resTr.OperacionTransferenciaId ?? 0;

            var det2 = await ventasService.GetVentaByIdAsync(ventaSepId)!;
            if (det2!.Estado != "CERRADA" || !det2.EntradaTransferenciaOperacionId.HasValue)
                throw new Exception($"La venta debía pasar a CERRADA tras ingresar transferencia. Estado={det2.Estado}");

            var efFinal = (await context.Cajas.FirstAsync(c => c.Id == cajaEfId)).SaldoActual;
            var trFinal = (await context.Cajas.FirstAsync(c => c.Id == cajaTrId)).SaldoActual;
            if (efFinal != 300m || trFinal != 200m)
                throw new Exception($"Saldos de caja incorrectos: Ef={efFinal}, Tr={trFinal}");
        });

        await AssertAsync("6. Cancelar entrada de Transferencia revierte únicamente los $200 de transferencia", async () =>
        {
            await tesoreriaService.AnularOperacionAsync(opTrId, "Error en cuenta bancaria", 1, "admin");

            var det = await ventasService.GetVentaByIdAsync(ventaSepId)!;
            if (det!.Estado != "ABIERTA" || !det.EntradaEfectivoOperacionId.HasValue || det.EntradaTransferenciaOperacionId.HasValue)
                throw new Exception($"Tras cancelar transferencia, Estado={det.Estado}, EfOp={det.EntradaEfectivoOperacionId}, TrOp={det.EntradaTransferenciaOperacionId}");

            var efSaldo = (await context.Cajas.FirstAsync(c => c.Id == cajaEfId)).SaldoActual;
            var trSaldo = (await context.Cajas.FirstAsync(c => c.Id == cajaTrId)).SaldoActual;
            if (efSaldo != 300m || trSaldo != 0m)
                throw new Exception($"Saldos tras cancelación incorrectos: Ef={efSaldo}, Tr={trSaldo}");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
