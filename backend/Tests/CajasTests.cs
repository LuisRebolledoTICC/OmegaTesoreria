using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Services;

namespace OmegaTesoreria.Api.Tests;

public static class CajasTests
{
    public static async Task<int> RunAllTestsAsync()
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("Iniciando pruebas unitarias de Edición de Cajas...");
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
            .UseSqlite($"Data Source=file:cajas_test_{Guid.NewGuid()}?mode=memory&cache=shared")
            .Options;

        using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var service = new TesoreriaService(context);

        int cajaId = 0;
        await AssertAsync("1. Crear caja con saldo inicial $1,500 y verificar datos iniciales", async () =>
        {
            var creada = await service.CreateCajaAsync(
                new CreateCajaRequest("Caja Chica", "Descripción inicial", "Gastos menores", 1500m, "EFECTIVO"),
                1,
                "admin");
            cajaId = creada.Id;
            if (creada.SaldoActual != 1500m || creada.Tipo != "EFECTIVO")
                throw new Exception("Datos iniciales incorrectos.");
        });

        await AssertAsync("2. Editar nombre, descripción y finalidad mantiene intactos saldo, tipo, estado e historial", async () =>
        {
            var opsAntes = await context.Operaciones.CountAsync();

            var ok = await service.UpdateCajaAsync(
                cajaId,
                new UpdateCajaRequest("Caja Chica Actualizada", "Nueva descripción opcional", "Gastos operativos y compras"),
                "admin");

            if (!ok) throw new Exception("UpdateCajaAsync devolvió false.");

            var actualizada = await service.GetCajaByIdAsync(cajaId)
                ?? throw new Exception("No se encontró la caja.");

            if (actualizada.Nombre != "Caja Chica Actualizada")
                throw new Exception($"Nombre inesperado: {actualizada.Nombre}");
            if (actualizada.Descripcion != "Nueva descripción opcional")
                throw new Exception($"Descripción inesperada: {actualizada.Descripcion}");
            if (actualizada.Finalidad != "Gastos operativos y compras")
                throw new Exception($"Finalidad inesperada: {actualizada.Finalidad}");
            if (actualizada.SaldoActual != 1500m)
                throw new Exception($"El saldo cambió: {actualizada.SaldoActual}");
            if (actualizada.Tipo != "EFECTIVO" || !actualizada.Activa)
                throw new Exception("Se alteró el tipo o estado activa.");

            var opsDespues = await context.Operaciones.CountAsync();
            if (opsDespues != opsAntes)
                throw new Exception($"No debió crearse ningún movimiento bancario. Antes={opsAntes}, Después={opsDespues}");
        });

        await AssertAsync("3. Rechazar edición cuando el nombre está vacío", async () =>
        {
            bool rejected = false;
            try
            {
                await service.UpdateCajaAsync(cajaId, new UpdateCajaRequest("   ", "Desc"), "admin");
            }
            catch (ArgumentException) { rejected = true; }

            if (!rejected) throw new Exception("Se permitió guardar una caja con nombre vacío.");
        });

        await AssertAsync("4. Ordenar cajas alfabéticamente (A-Z, sin distinguir mayúsculas ni acentos) al crear y editar", async () =>
        {
            var cZapata = await service.CreateCajaAsync(new CreateCajaRequest("zapata", "Desc", "Fin", 10m, "EFECTIVO"), 1, "admin");
            await service.CreateCajaAsync(new CreateCajaRequest("Águilas", "Desc", "Fin", 20m, "EFECTIVO"), 1, "admin");
            await service.CreateCajaAsync(new CreateCajaRequest("bancos", "Desc", "Fin", 30m, "TRANSFERENCIAS"), 1, "admin");
            await service.CreateCajaAsync(new CreateCajaRequest("Éxito", "Desc", "Fin", 40m, "EFECTIVO"), 1, "admin");

            var lista1 = await service.GetCajasAsync(includeInactive: true);
            var nombres1 = lista1.Select(c => c.Nombre).ToList();
            var esperados1 = new[] { "Águilas", "bancos", "Caja Chica Actualizada", "Éxito", "zapata" };
            if (!nombres1.SequenceEqual(esperados1))
                throw new Exception($"Orden inesperado: [{string.Join(", ", nombres1)}]");

            // Editar nombre de "zapata" -> "Ahorro" debe actualizar el orden automáticamente
            await service.UpdateCajaAsync(cZapata.Id, new UpdateCajaRequest("Ahorro"), "admin");

            var lista2 = await service.GetCajasAsync(includeInactive: true);
            var nombres2 = lista2.Select(c => c.Nombre).ToList();
            var esperados2 = new[] { "Águilas", "Ahorro", "bancos", "Caja Chica Actualizada", "Éxito" };
            if (!nombres2.SequenceEqual(esperados2))
                throw new Exception($"Orden tras editar inesperado: [{string.Join(", ", nombres2)}]");

            var dashboard = await service.GetDashboardSummaryAsync();
            var dashNombres = dashboard.Cajas.Select(c => c.Nombre).ToList();
            if (!dashNombres.SequenceEqual(esperados2))
                throw new Exception($"Orden en dashboard inesperado: [{string.Join(", ", dashNombres)}]");
        });

        Console.WriteLine("==================================================");
        Console.WriteLine($"Resultados: {passed} superadas, {failed} fallidas.");
        Console.WriteLine("==================================================");

        return failed == 0 ? 0 : 1;
    }
}
