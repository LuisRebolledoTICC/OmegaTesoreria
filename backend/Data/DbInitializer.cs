using System.Data;
using BCrypt.Net;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Models;

namespace OmegaTesoreria.Api.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(AppDbContext context)
    {
        bool isSqlite = context.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;

        if (isSqlite)
        {
            // Para SQLite local
            await context.Database.EnsureCreatedAsync();
            await AddColumnIfNotExistsAsync(context, "TiposBolsas", "CajaId", "INTEGER NULL REFERENCES Cajas(Id)");
            await AddColumnIfNotExistsAsync(context, "Cajas", "Tipo", "TEXT NOT NULL DEFAULT 'EFECTIVO'");
            await EnsureSqliteAreasInventariosTablesAsync(context);
            await EnsureSqliteUsuarioRolesTableAsync(context);
            await EnsureSqlitePresupuestosTablesAsync(context);
            await EnsureSqliteDeudasEventosTablesAsync(context);
            await EnsureSqliteSeguimientosTablesAsync(context);
            await EnsureSqliteRecordatoriosTablesAsync(context);
        }
        else
        {
            // Para PostgreSQL en producción (Neon), aplicar migraciones formales de EF Core
            await context.Database.MigrateAsync();
        }

        // 0. Seed Roles Personalizados Base (Administrador, Tesorero, Consulta)
        if (!await context.RolesPersonalizados.AnyAsync())
        {
            var rolesBase = new List<RolPersonalizado>
            {
                new()
                {
                    Nombre = "Administrador",
                    Descripcion = "Control total del sistema, administración de usuarios, roles, cajas, ventas, áreas, inventarios y auditoría.",
                    EsSistema = true,
                    ModulosPermitidosJson = "[\"dashboard\",\"cajas\",\"conteo\",\"operaciones\",\"ventas\",\"reportes\",\"usuarios\",\"entradas\",\"areas\",\"inventarios\",\"areas_crear\",\"areas_editar\",\"areas_desactivar\",\"areas_coordinador\",\"areas_integrantes\",\"inventarios_ver_todos\",\"inventarios_registrar\",\"inventarios_editar\",\"inventarios_eliminar\",\"inventarios_fisico\",\"inventarios_historial\",\"inventarios_exportar\",\"presupuestos\",\"presupuestos_ver_todos\",\"presupuestos_egresos_registrar\",\"presupuestos_egresos_editar\",\"presupuestos_egresos_cancelar\",\"presupuestos_historial\",\"presupuestos_asignar\",\"presupuestos_devolver\",\"presupuestos_ajustes\",\"presupuestos_administrar\",\"recordatorios_consultar\",\"recordatorios_crear\",\"recordatorios_editar\",\"recordatorios_eliminar\",\"recordatorios_historial\"]",
                    FechaCreacion = DateTime.UtcNow
                },
                new()
                {
                    Nombre = "Tesorero",
                    Descripcion = "Gestión de cajas, arqueos físicos de efectivo, entradas, salidas, ventas, áreas e inventarios.",
                    EsSistema = true,
                    ModulosPermitidosJson = "[\"dashboard\",\"cajas\",\"conteo\",\"operaciones\",\"ventas\",\"reportes\",\"entradas\",\"areas\",\"inventarios\",\"areas_integrantes\",\"inventarios_registrar\",\"inventarios_editar\",\"inventarios_eliminar\",\"inventarios_fisico\",\"inventarios_historial\",\"inventarios_exportar\"]",
                    FechaCreacion = DateTime.UtcNow
                },
                new()
                {
                    Nombre = "Consulta",
                    Descripcion = "Solo lectura de dashboard, saldos de cajas, ventas, reportes de tesorería, áreas e inventarios.",
                    EsSistema = true,
                    ModulosPermitidosJson = "[\"dashboard\",\"cajas\",\"ventas\",\"reportes\",\"areas\",\"inventarios\",\"inventarios_historial\"]",
                    FechaCreacion = DateTime.UtcNow
                }
            };
            await context.RolesPersonalizados.AddRangeAsync(rolesBase);
            await context.SaveChangesAsync();
        }
        else
        {
            // Asegurar que los módulos nuevos estén habilitados en los roles base si no los tenían
            var roles = await context.RolesPersonalizados.ToListAsync();
            var adminExtras = new[]
            {
                "inicio", "ventas", "entradas", "areas", "inventarios", "areas_crear", "areas_editar", "areas_desactivar",
                "areas_coordinador", "areas_integrantes", "inventarios_ver_todos", "inventarios_registrar", "inventarios_editar",
                "inventarios_eliminar", "inventarios_fisico", "inventarios_historial", "inventarios_exportar",
                "presupuestos", "presupuestos_ver_todos", "presupuestos_egresos_registrar", "presupuestos_egresos_editar",
                "presupuestos_egresos_cancelar", "presupuestos_historial", "presupuestos_asignar", "presupuestos_devolver",
                "presupuestos_ajustes", "presupuestos_administrar", "presupuestos_consultar_mi_area", "presupuestos_consultar_todos",
                "cajas_editar_movimientos",
                "deudas_consultar_propias", "deudas_consultar_todos", "deudas_consultar_detalle",
                "deudas_actividades_crear", "deudas_actividades_editar", "deudas_actividades_asignar",
                "deudas_pagos_registrar", "deudas_pagos_revertir", "deudas_pagos_historial", "deudas_movimientos_bancarios",
                "eventos_consultar", "eventos_crear", "eventos_editar", "eventos_cancelar", "eventos_eliminar",
                "seguimientos_consultar", "seguimientos_crear", "seguimientos_sincronizar", "seguimientos_vincular",
                "seguimientos_pagos_registrar", "seguimientos_asistencia_editar", "seguimientos_cerrar", "seguimientos_eliminar",
                "recordatorios_consultar", "recordatorios_crear", "recordatorios_editar", "recordatorios_eliminar", "recordatorios_historial"
            };
            var tesoreroExtras = new[]
            {
                "inicio", "ventas", "entradas", "areas", "inventarios", "areas_integrantes", "inventarios_registrar",
                "inventarios_editar", "inventarios_eliminar", "inventarios_fisico", "inventarios_historial", "inventarios_exportar",
                "presupuestos_consultar_mi_area", "cajas_editar_movimientos",
                "deudas_consultar_propias", "eventos_consultar"
            };
            var consultaExtras = new[]
            {
                "inicio", "ventas", "areas", "inventarios", "inventarios_historial",
                "presupuestos_consultar_mi_area", "deudas_consultar_propias", "eventos_consultar"
            };
            var coordTesoreriaExtras = new[]
            {
                "inicio",
                "deudas_consultar_propias", "deudas_consultar_todos", "deudas_consultar_detalle",
                "deudas_actividades_crear", "deudas_actividades_editar", "deudas_actividades_asignar",
                "deudas_pagos_registrar", "deudas_pagos_revertir", "deudas_pagos_historial", "deudas_movimientos_bancarios",
                "eventos_consultar", "eventos_crear", "eventos_editar", "eventos_cancelar",
                "seguimientos_consultar", "seguimientos_crear", "seguimientos_sincronizar", "seguimientos_vincular",
                "seguimientos_pagos_registrar", "seguimientos_asistencia_editar", "seguimientos_cerrar"
            };
            var omegaExtras = new[]
            {
                "inicio", "deudas_consultar_propias", "eventos_consultar"
            };

            foreach (var r in roles)
            {
                try
                {
                    var mods = System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.ModulosPermitidosJson) ?? new();
                    bool modified = false;
                    string[] extras;
                    if (r.Nombre == "Administrador") extras = adminExtras;
                    else if (r.Nombre == "Tesorero") extras = tesoreroExtras;
                    else if (r.Nombre == "Consulta") extras = consultaExtras;
                    else if (r.Nombre.Equals("Coordinador de Tesorería", StringComparison.OrdinalIgnoreCase) ||
                             r.Nombre.Equals("Coordinador de Tesoreria", StringComparison.OrdinalIgnoreCase))
                        extras = coordTesoreriaExtras;
                    else if (r.Nombre.Equals("Omega", StringComparison.OrdinalIgnoreCase))
                        extras = omegaExtras;
                    else continue;

                    foreach (var mod in extras)
                    {
                        if (!mods.Contains(mod))
                        {
                            mods.Add(mod);
                            modified = true;
                        }
                    }
                    if (modified)
                    {
                        r.ModulosPermitidosJson = System.Text.Json.JsonSerializer.Serialize(mods);
                    }
                }
                catch { }
            }
            await context.SaveChangesAsync();
        }

        // Si no existe ninguna caja de transferencias, crearla automáticamente
        if (!await context.Cajas.AnyAsync(c => c.Tipo == "TRANSFERENCIAS"))
        {
            var cajaTransferencias = new Caja
            {
                Nombre = "Cuenta Bancaria / Transferencias",
                Descripcion = "Caja digital para transferencias bancarias, ofrendas electrónicas y pagos directos.",
                Finalidad = "Transferencias electrónicas y movimientos bancarios",
                Tipo = "TRANSFERENCIAS",
                Activa = true,
                SaldoActual = 0.00m,
                CreadoPor = "admin",
                FechaCreacion = DateTime.UtcNow,
                EstadoVerificacion = "Verificado"
            };
            context.Cajas.Add(cajaTransferencias);
            await context.SaveChangesAsync();
        }

        // 1. Seed Denominaciones
        if (!await context.Denominaciones.AnyAsync())
        {
            var denominaciones = new List<Denominacion>
            {
                new() { Tipo = "Moneda", Valor = 0.50m, Nombre = "Moneda de $0.50", Activa = true, OrdenVisualizacion = 1 },
                new() { Tipo = "Moneda", Valor = 1.00m, Nombre = "Moneda de $1.00", Activa = true, OrdenVisualizacion = 2 },
                new() { Tipo = "Moneda", Valor = 2.00m, Nombre = "Moneda de $2.00", Activa = true, OrdenVisualizacion = 3 },
                new() { Tipo = "Moneda", Valor = 5.00m, Nombre = "Moneda de $5.00", Activa = true, OrdenVisualizacion = 4 },
                new() { Tipo = "Moneda", Valor = 10.00m, Nombre = "Moneda de $10.00", Activa = true, OrdenVisualizacion = 5 },
                new() { Tipo = "Moneda", Valor = 20.00m, Nombre = "Moneda de $20.00", Activa = true, OrdenVisualizacion = 6 },

                new() { Tipo = "Billete", Valor = 20.00m, Nombre = "Billete de $20.00", Activa = true, OrdenVisualizacion = 7 },
                new() { Tipo = "Billete", Valor = 50.00m, Nombre = "Billete de $50.00", Activa = true, OrdenVisualizacion = 8 },
                new() { Tipo = "Billete", Valor = 100.00m, Nombre = "Billete de $100.00", Activa = true, OrdenVisualizacion = 9 },
                new() { Tipo = "Billete", Valor = 200.00m, Nombre = "Billete de $200.00", Activa = true, OrdenVisualizacion = 10 },
                new() { Tipo = "Billete", Valor = 500.00m, Nombre = "Billete de $500.00", Activa = true, OrdenVisualizacion = 11 },
                new() { Tipo = "Billete", Valor = 1000.00m, Nombre = "Billete de $1,000.00", Activa = true, OrdenVisualizacion = 12 }
            };

            await context.Denominaciones.AddRangeAsync(denominaciones);
            await context.SaveChangesAsync();
        }

        // 2. Seed Tipos de Bolsas
        if (!await context.TiposBolsas.AnyAsync())
        {
            var den5 = await context.Denominaciones.FirstOrDefaultAsync(d => d.Tipo == "Moneda" && d.Valor == 5.00m);
            var den10 = await context.Denominaciones.FirstOrDefaultAsync(d => d.Tipo == "Moneda" && d.Valor == 10.00m);
            var den2 = await context.Denominaciones.FirstOrDefaultAsync(d => d.Tipo == "Moneda" && d.Valor == 2.00m);

            var bolsas = new List<TipoBolsa>
            {
                new() { Nombre = "Bolsa $500 (Monedas $10)", Descripcion = "50 monedas de $10", DenominacionAsociadaId = den10?.Id, ValorUnitario = 500.00m, Activa = true },
                new() { Nombre = "Bolsa $200 (Monedas $5)", Descripcion = "40 monedas de $5", DenominacionAsociadaId = den5?.Id, ValorUnitario = 200.00m, Activa = true },
                new() { Nombre = "Bolsa $100 (Monedas $2)", Descripcion = "50 monedas de $2", DenominacionAsociadaId = den2?.Id, ValorUnitario = 100.00m, Activa = true }
            };

            await context.TiposBolsas.AddRangeAsync(bolsas);
            await context.SaveChangesAsync();
        }

        // 3. Seed Usuarios (Idempotente)
        if (!await context.Users.AnyAsync())
        {
            var users = new List<User>
            {
                new()
                {
                    UserName = "admin",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
                    Nombre = "Administrador del Sistema",
                    Rol = "Administrador",
                    Activo = true,
                    FechaCreacion = DateTime.UtcNow
                },
                new()
                {
                    UserName = "tesorero",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Tesorero123!"),
                    Nombre = "Tesorero General",
                    Rol = "Tesorero",
                    Activo = true,
                    FechaCreacion = DateTime.UtcNow
                },
                new()
                {
                    UserName = "consulta",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Consulta123!"),
                    Nombre = "Auditor de Consulta",
                    Rol = "Consulta",
                    Activo = true,
                    FechaCreacion = DateTime.UtcNow
                }
            };

            await context.Users.AddRangeAsync(users);
            await context.SaveChangesAsync();
        }

        // 3b. Backfill UsuarioRoles para conservar asignaciones existentes
        await BackfillUsuarioRolesAsync(context);

        // 4. Seed Cajas Iniciales
        if (!await context.Cajas.AnyAsync(c => c.Tipo == "EFECTIVO"))
        {
            var cajas = new List<Caja>
            {
                new()
                {
                    Nombre = "Caja Principal",
                    Descripcion = "Caja fuerte central de tesorería para custodia de fondos generales.",
                    Finalidad = "Custodia principal y concentración de ingresos",
                    Tipo = "EFECTIVO",
                    Activa = true,
                    SaldoActual = 0.00m,
                    CreadoPor = "admin",
                    FechaCreacion = DateTime.UtcNow,
                    EstadoVerificacion = "Verificado"
                },
                new()
                {
                    Nombre = "Caja Chica / Operaciones",
                    Descripcion = "Fondo rotatorio para gastos menores diarios y pagos inmediatos.",
                    Finalidad = "Gastos menores y suministros de oficina",
                    Tipo = "EFECTIVO",
                    Activa = true,
                    SaldoActual = 0.00m,
                    CreadoPor = "admin",
                    FechaCreacion = DateTime.UtcNow,
                    EstadoVerificacion = "Verificado"
                },
                new()
                {
                    Nombre = "Caja de Ofrendas",
                    Descripcion = "Caja receptora de ofrendas y colectas de servicios dominicales.",
                    Finalidad = "Recepción exclusiva de donativos y ofrendas",
                    Tipo = "EFECTIVO",
                    Activa = true,
                    SaldoActual = 0.00m,
                    CreadoPor = "admin",
                    FechaCreacion = DateTime.UtcNow,
                    EstadoVerificacion = "Verificado"
                },
                new()
                {
                    Nombre = "Caja Fondo de Emergencia",
                    Descripcion = "Reserva especial para imprevistos mayores o proyectos especiales.",
                    Finalidad = "Reserva financiera institucional",
                    Tipo = "EFECTIVO",
                    Activa = true,
                    SaldoActual = 0.00m,
                    CreadoPor = "admin",
                    FechaCreacion = DateTime.UtcNow,
                    EstadoVerificacion = "Verificado"
                }
            };

            await context.Cajas.AddRangeAsync(cajas);
            await context.SaveChangesAsync();
        }

        // 4. Reconciliar pagos de Deudas cuya operación bancaria ya fue anulada previamente
        await ReconciliarPagosDeudaConOperacionesAnuladasAsync(context);

        // 5. Reabrir ventas cerradas que todavía tienen saldo pendiente de cobro o entrada
        await ReabrirVentasCerradasConSaldoPendienteAsync(context);
    }

    public static async Task ReabrirVentasCerradasConSaldoPendienteAsync(AppDbContext context)
    {
        var ventasCerradas = await context.Ventas
            .Include(v => v.Pedidos)
                .ThenInclude(p => p.Pagos)
            .Where(v => v.Estado == "CERRADA")
            .ToListAsync();

        if (ventasCerradas.Count == 0) return;

        bool huboCambios = false;
        foreach (var venta in ventasCerradas)
        {
            var pedidosValidos = venta.Pedidos.Where(p => p.EstadoEntrega != "CANCELADO").ToList();
            decimal totalVendido = pedidosValidos.Sum(p => p.TotalPedido);
            decimal totalEfectivo = pedidosValidos
                .SelectMany(p => p.Pagos)
                .Where(pg => pg.MetodoPago == "EFECTIVO")
                .Sum(pg => pg.Importe);
            decimal totalTransferencia = pedidosValidos
                .SelectMany(p => p.Pagos)
                .Where(pg => pg.MetodoPago == "TRANSFERENCIA")
                .Sum(pg => pg.Importe);

            decimal saldoPendiente = Math.Max(0m, totalVendido - (totalEfectivo + totalTransferencia));
            bool faltaEntradaEf = totalEfectivo > venta.TotalEfectivoIngresado;
            bool faltaEntradaTr = totalTransferencia > venta.TotalTransferenciaIngresado;

            if (saldoPendiente > 0m || faltaEntradaEf || faltaEntradaTr)
            {
                venta.Estado = "ABIERTA";
                venta.FechaCierre = null;
                venta.CerradoPor = null;
                huboCambios = true;

                context.Auditoria.Add(new Auditoria
                {
                    UsuarioNombre = "Sistema",
                    Accion = "REAPERTURA_VENTA_SALDO_PENDIENTE",
                    Entidad = "Venta",
                    EntidadId = venta.Id.ToString(),
                    FechaHora = DateTime.UtcNow,
                    Descripcion = $"Reapertura automática de venta '{venta.Nombre}' (#{venta.Id}) por saldo pendiente de ${saldoPendiente:N2} MXN (conservando entradas previas: Ef=${venta.TotalEfectivoIngresado:N2}, Tr=${venta.TotalTransferenciaIngresado:N2})."
                });
            }
        }

        if (huboCambios)
        {
            await context.SaveChangesAsync();
        }
    }

    public static async Task ReconciliarPagosDeudaConOperacionesAnuladasAsync(AppDbContext context)
    {
        var pagosInconsistentes = await context.HistorialPagosDeuda
            .Where(h => h.Estado == "CONFIRMADO")
            .Join(
                context.Operaciones.Where(o => o.Estado == "ANULADA"),
                h => h.OperacionTesoreriaId,
                o => o.Id,
                (h, o) => new { Abono = h, OperacionAnulada = o }
            )
            .ToListAsync();

        if (pagosInconsistentes.Count == 0) return;

        foreach (var item in pagosInconsistentes)
        {
            var abono = item.Abono;
            var opAnulada = item.OperacionAnulada;

            var opReversa = await context.Operaciones
                .FirstOrDefaultAsync(o => o.OperacionRelacionadaId == opAnulada.Id && o.TipoOperacion == "REVERSA");

            // No se modifican saldos de cajas ni se generan nuevas operaciones porque OpAnulada ya fue revertida.
            abono.Estado = "REVERTIDO";
            abono.OperacionReversaId = opReversa?.Id;
            abono.FechaReversion = opReversa?.FechaRegistro ?? DateTime.UtcNow;
            abono.RevertidoPor = string.IsNullOrWhiteSpace(opReversa?.UsuarioNombre) ? "Sistema" : opReversa.UsuarioNombre;
            abono.MotivoReversion = string.IsNullOrWhiteSpace(opReversa?.Descripcion)
                ? $"Sincronización automática: movimiento bancario #{opAnulada.Id} ya estaba anulado."
                : opReversa.Descripcion;

            var asignacion = await context.AsignacionesActividadDeuda
                .Include(a => a.ActividadDeuda)
                .Include(a => a.HistorialPagos)
                .Include(a => a.Ajustes)
                .FirstOrDefaultAsync(a => a.Id == abono.AsignacionActividadDeudaId);

            if (asignacion != null)
            {
                decimal importeOriginal = asignacion.ActividadDeuda?.Importe ?? 0m;
                decimal abonadoRestante = asignacion.HistorialPagos
                    .Where(h => h.Id != abono.Id && h.Estado == "CONFIRMADO")
                    .Sum(h => h.Importe);
                decimal ajustesRestantes = (asignacion.Ajustes ?? Enumerable.Empty<AjusteDeuda>())
                    .Where(j => j.Estado == "CONFIRMADO")
                    .Sum(j => j.Importe);

                if (asignacion.Estado != "NO_ASISTIO" && (abonadoRestante + ajustesRestantes) < importeOriginal)
                {
                    asignacion.Estado = "PENDIENTE";
                }

                var ultimoAbonoActivo = asignacion.HistorialPagos
                    .Where(h => h.Id != abono.Id && h.Estado == "CONFIRMADO")
                    .OrderByDescending(h => h.FechaPago)
                    .ThenByDescending(h => h.Id)
                    .FirstOrDefault();

                if (ultimoAbonoActivo != null)
                {
                    asignacion.FormaPago = ultimoAbonoActivo.FormaPago;
                    asignacion.CajaId = ultimoAbonoActivo.CajaId;
                    asignacion.OperacionTesoreriaId = ultimoAbonoActivo.OperacionTesoreriaId;
                    asignacion.FechaPago = ultimoAbonoActivo.FechaPago;
                    asignacion.RegistradoPagoPor = ultimoAbonoActivo.RegistradoPor;
                }
                else
                {
                    asignacion.FormaPago = null;
                    asignacion.CajaId = null;
                    asignacion.OperacionTesoreriaId = null;
                    asignacion.FechaPago = null;
                    asignacion.RegistradoPagoPor = null;
                }

                asignacion.UltimaActualizacion = DateTime.UtcNow;
                asignacion.ActualizadoPor = "Sistema (Reconciliación)";
            }

            context.Auditoria.Add(new Auditoria
            {
                UsuarioNombre = "Sistema",
                Accion = "RECONCILIACION_PAGO_DEUDA_ANULADO",
                Entidad = "HistorialPagoDeuda",
                EntidadId = abono.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Se reconcilió abono #{abono.Id} (${abono.Importe:N2}) con Op #{opAnulada.Id} ya anulada (Reversa #{opReversa?.Id}) sin alterar saldo de caja."
            });
        }

        await context.SaveChangesAsync();
    }

    private static async Task AddColumnIfNotExistsAsync(AppDbContext context, string tableName, string columnName, string columnDefinition)
    {
        try
        {
            var connection = context.Database.GetDbConnection();
            bool wasClosed = connection.State == ConnectionState.Closed;
            if (wasClosed)
            {
                await connection.OpenAsync();
            }

            bool columnExists = false;
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA table_info({tableName});";
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    {
                        columnExists = true;
                        break;
                    }
                }
            }

            if (!columnExists)
            {
                using var alterCmd = connection.CreateCommand();
                alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
                await alterCmd.ExecuteNonQueryAsync();
            }

            if (wasClosed)
            {
                await connection.CloseAsync();
            }
        }
        catch
        {
            // Salvaguarda
        }
    }

    private static async Task EnsureSqliteAreasInventariosTablesAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS Areas (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nombre TEXT NOT NULL,
                Descripcion TEXT NULL,
                Activa INTEGER NOT NULL DEFAULT 1,
                CoordinadorId INTEGER NULL REFERENCES Users(Id) ON DELETE SET NULL,
                FechaCreacion TEXT NOT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_Areas_Nombre ON Areas(Nombre);",
            @"CREATE TABLE IF NOT EXISTS AreaIntegrantes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AreaId INTEGER NOT NULL REFERENCES Areas(Id) ON DELETE CASCADE,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                FechaAsignacion TEXT NOT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_AreaIntegrantes_UsuarioId ON AreaIntegrantes(UsuarioId);",
            @"CREATE TABLE IF NOT EXISTS Productos (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AreaId INTEGER NOT NULL REFERENCES Areas(Id) ON DELETE CASCADE,
                Nombre TEXT NOT NULL,
                UnidadMedida TEXT NOT NULL,
                CantidadActual REAL NOT NULL DEFAULT 0,
                Activo INTEGER NOT NULL DEFAULT 1,
                FechaCreacion TEXT NOT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_Productos_AreaId_Nombre ON Productos(AreaId, Nombre);",
            @"CREATE TABLE IF NOT EXISTS Inventarios (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AreaId INTEGER NOT NULL REFERENCES Areas(Id) ON DELETE CASCADE,
                FechaInventario TEXT NOT NULL,
                FechaRegistro TEXT NOT NULL,
                UsuarioId INTEGER NOT NULL,
                UsuarioNombre TEXT NOT NULL,
                Observaciones TEXT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_Inventarios_FechaInventario ON Inventarios(FechaInventario);",
            @"CREATE TABLE IF NOT EXISTS InventarioDetalles (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                InventarioId INTEGER NOT NULL REFERENCES Inventarios(Id) ON DELETE CASCADE,
                ProductoId INTEGER NULL REFERENCES Productos(Id) ON DELETE SET NULL,
                NombreProducto TEXT NOT NULL,
                UnidadMedida TEXT NOT NULL,
                Cantidad REAL NOT NULL
            );"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
        }
        catch { }
    }

    private static async Task EnsureSqlitePresupuestosTablesAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS PresupuestosArea (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AreaId INTEGER NOT NULL REFERENCES Areas(Id) ON DELETE CASCADE,
                SaldoDisponible REAL NOT NULL DEFAULT 0,
                TotalRecibido REAL NOT NULL DEFAULT 0,
                TotalGastado REAL NOT NULL DEFAULT 0,
                TotalDevuelto REAL NOT NULL DEFAULT 0,
                TotalAjustes REAL NOT NULL DEFAULT 0,
                FechaCreacion TEXT NOT NULL,
                FechaActualizacion TEXT NOT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_PresupuestosArea_AreaId ON PresupuestosArea(AreaId);",
            @"CREATE TABLE IF NOT EXISTS MovimientosPresupuesto (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PresupuestoAreaId INTEGER NOT NULL REFERENCES PresupuestosArea(Id) ON DELETE CASCADE,
                AreaId INTEGER NOT NULL REFERENCES Areas(Id) ON DELETE CASCADE,
                TipoMovimiento TEXT NOT NULL,
                Estado TEXT NOT NULL DEFAULT 'VIGENTE',
                Importe REAL NOT NULL,
                FechaMovimiento TEXT NOT NULL,
                Concepto TEXT NOT NULL,
                Descripcion TEXT NULL,
                CajaId INTEGER NULL REFERENCES Cajas(Id) ON DELETE SET NULL,
                CajaNombre TEXT NULL,
                OperacionTesoreriaId INTEGER NULL REFERENCES Operaciones(Id) ON DELETE SET NULL,
                UsuarioId INTEGER NOT NULL,
                UsuarioNombre TEXT NOT NULL,
                FechaRegistro TEXT NOT NULL,
                EditadoPor TEXT NULL,
                FechaUltimaEdicion TEXT NULL,
                CanceladoPor TEXT NULL,
                FechaCancelacion TEXT NULL,
                MotivoCancelacion TEXT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_MovimientosPresupuesto_FechaMovimiento ON MovimientosPresupuesto(FechaMovimiento);",
            @"CREATE INDEX IF NOT EXISTS IX_MovimientosPresupuesto_TipoMovimiento ON MovimientosPresupuesto(TipoMovimiento);",
            @"CREATE INDEX IF NOT EXISTS IX_MovimientosPresupuesto_Estado ON MovimientosPresupuesto(Estado);",
            @"CREATE TABLE IF NOT EXISTS PresupuestoEvidencias (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MovimientoPresupuestoId INTEGER NOT NULL REFERENCES MovimientosPresupuesto(Id) ON DELETE CASCADE,
                NombreArchivo TEXT NOT NULL,
                ContentType TEXT NOT NULL,
                DatosBase64 TEXT NULL,
                ObjectKey TEXT NULL,
                TamanoBytes INTEGER NULL,
                Almacenamiento TEXT NOT NULL DEFAULT 'BASE64',
                FechaSubida TEXT NOT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_PresupuestoEvidencias_ObjectKey ON PresupuestoEvidencias(ObjectKey);",
            @"CREATE TABLE IF NOT EXISTS PresupuestoEvidenciasPendientesR2 (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                EvidenciaIdOriginal INTEGER NOT NULL,
                MovimientoPresupuestoId INTEGER NOT NULL,
                ObjectKey TEXT NOT NULL,
                UltimoError TEXT NULL,
                Intentos INTEGER NOT NULL DEFAULT 1,
                FechaRegistro TEXT NOT NULL,
                FechaUltimoIntento TEXT NOT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_PresupuestoEvidenciasPendientesR2_ObjectKey ON PresupuestoEvidenciasPendientesR2(ObjectKey);",
            @"CREATE TABLE IF NOT EXISTS PresupuestoMovimientosHistorial (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MovimientoPresupuestoId INTEGER NOT NULL REFERENCES MovimientosPresupuesto(Id) ON DELETE CASCADE,
                Accion TEXT NOT NULL,
                UsuarioId INTEGER NOT NULL,
                UsuarioNombre TEXT NOT NULL,
                FechaCambio TEXT NOT NULL,
                ValoresAnterioresJson TEXT NULL,
                ValoresNuevosJson TEXT NULL,
                Detalle TEXT NULL
            );"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
            await AddColumnIfNotExistsAsync(context, "PresupuestoEvidencias", "ObjectKey", "TEXT NULL");
            await AddColumnIfNotExistsAsync(context, "PresupuestoEvidencias", "TamanoBytes", "INTEGER NULL");
            await AddColumnIfNotExistsAsync(context, "PresupuestoEvidencias", "Almacenamiento", "TEXT NOT NULL DEFAULT 'BASE64'");
        }
        catch { }
    }

    private static async Task EnsureSqliteUsuarioRolesTableAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS UsuarioRoles (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                RolPersonalizadoId INTEGER NOT NULL REFERENCES RolesPersonalizados(Id) ON DELETE CASCADE,
                FechaAsignacion TEXT NOT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_UsuarioRoles_UsuarioId_RolPersonalizadoId ON UsuarioRoles(UsuarioId, RolPersonalizadoId);"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
        }
        catch { }
    }

    private static async Task BackfillUsuarioRolesAsync(AppDbContext context)
    {
        var roles = await context.RolesPersonalizados.ToListAsync();
        if (roles.Count == 0) return;

        var usersWithoutRoles = await context.Users
            .Include(u => u.UsuarioRoles)
            .Where(u => !u.UsuarioRoles.Any())
            .ToListAsync();

        if (usersWithoutRoles.Count == 0) return;

        var toAdd = new List<UsuarioRol>();
        foreach (var user in usersWithoutRoles)
        {
            var roleNames = (user.Rol ?? "")
                .Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var roleName in roleNames)
            {
                var matchedRole = roles.FirstOrDefault(r => r.Nombre.Equals(roleName, StringComparison.OrdinalIgnoreCase));
                if (matchedRole != null)
                {
                    toAdd.Add(new UsuarioRol
                    {
                        UsuarioId = user.Id,
                        RolPersonalizadoId = matchedRole.Id,
                        FechaAsignacion = DateTime.UtcNow
                    });
                }
            }
        }

        if (toAdd.Count > 0)
        {
            await context.UsuarioRoles.AddRangeAsync(toAdd);
            await context.SaveChangesAsync();
        }
    }

    private static async Task EnsureSqliteDeudasEventosTablesAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS ActividadesDeuda (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nombre TEXT NOT NULL,
                Importe REAL NOT NULL,
                FechaActividad TEXT NOT NULL,
                Descripcion TEXT NULL,
                Activa INTEGER NOT NULL DEFAULT 1,
                CreadoPor TEXT NOT NULL,
                FechaCreacion TEXT NOT NULL,
                ModificadoPor TEXT NULL,
                FechaModificacion TEXT NULL
            );",
            @"CREATE TABLE IF NOT EXISTS AsignacionesActividadDeuda (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ActividadDeudaId INTEGER NOT NULL REFERENCES ActividadesDeuda(Id) ON DELETE CASCADE,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                Estado TEXT NOT NULL DEFAULT 'PENDIENTE',
                FormaPago TEXT NULL,
                CajaId INTEGER NULL REFERENCES Cajas(Id) ON DELETE SET NULL,
                OperacionTesoreriaId INTEGER NULL REFERENCES Operaciones(Id) ON DELETE SET NULL,
                FechaPago TEXT NULL,
                RegistradoPagoPor TEXT NULL,
                FechaAsignacion TEXT NOT NULL,
                UltimaActualizacion TEXT NOT NULL,
                ActualizadoPor TEXT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_AsignacionesActividadDeuda_ActividadDeudaId_UsuarioId ON AsignacionesActividadDeuda(ActividadDeudaId, UsuarioId);",
            @"CREATE TABLE IF NOT EXISTS HistorialPagosDeuda (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AsignacionActividadDeudaId INTEGER NOT NULL REFERENCES AsignacionesActividadDeuda(Id) ON DELETE CASCADE,
                ActividadDeudaId INTEGER NOT NULL REFERENCES ActividadesDeuda(Id) ON DELETE CASCADE,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                Importe REAL NOT NULL,
                FormaPago TEXT NOT NULL,
                CajaId INTEGER NOT NULL REFERENCES Cajas(Id) ON DELETE RESTRICT,
                OperacionTesoreriaId INTEGER NOT NULL,
                OperacionReversaId INTEGER NULL,
                Estado TEXT NOT NULL DEFAULT 'CONFIRMADO',
                FechaPago TEXT NOT NULL,
                RegistradoPor TEXT NOT NULL,
                FechaReversion TEXT NULL,
                RevertidoPor TEXT NULL,
                MotivoReversion TEXT NULL,
                CajaNombre TEXT NOT NULL DEFAULT ''
            );",
            @"CREATE TABLE IF NOT EXISTS EventosOmega (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nombre TEXT NOT NULL,
                FechaHora TEXT NOT NULL,
                Ubicacion TEXT NULL,
                Descripcion TEXT NULL,
                Estado TEXT NOT NULL DEFAULT 'ACTIVO',
                CreadoPor TEXT NOT NULL,
                FechaCreacion TEXT NOT NULL,
                ModificadoPor TEXT NULL,
                FechaModificacion TEXT NULL,
                CanceladoPor TEXT NULL,
                FechaCancelacion TEXT NULL,
                MotivoCancelacion TEXT NULL
            );"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
        }
        catch { }
    }

    private static async Task EnsureSqliteSeguimientosTablesAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS SeguimientosRetiro (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nombre TEXT NOT NULL,
                ActividadDeudaId INTEGER NOT NULL REFERENCES ActividadesDeuda(Id) ON DELETE RESTRICT,
                GoogleSheetsUrl TEXT NULL,
                Estado TEXT NOT NULL DEFAULT 'ABIERTO',
                CreadoPor TEXT NOT NULL,
                FechaCreacion TEXT NOT NULL,
                UltimaSincronizacion TEXT NULL,
                CerradoPor TEXT NULL,
                FechaCierre TEXT NULL,
                Eliminado INTEGER NOT NULL DEFAULT 0,
                EliminadoPor TEXT NULL,
                FechaEliminacion TEXT NULL
            );",
            @"CREATE TABLE IF NOT EXISTS SeguimientoParticipantes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SeguimientoRetiroId INTEGER NOT NULL REFERENCES SeguimientosRetiro(Id) ON DELETE CASCADE,
                UsuarioId INTEGER NULL REFERENCES Users(Id) ON DELETE SET NULL,
                AsignacionActividadDeudaId INTEGER NULL REFERENCES AsignacionesActividadDeuda(Id) ON DELETE SET NULL,
                NombreExcel TEXT NULL,
                NombreNormalizado TEXT NOT NULL,
                Origen TEXT NOT NULL DEFAULT 'OMEGA',
                EstadoAsistencia TEXT NOT NULL DEFAULT 'PENDIENTE',
                FechaAsistencia TEXT NULL,
                AsistenciaRegistradaPor TEXT NULL,
                FechaRegistro TEXT NOT NULL,
                FechaVinculacion TEXT NULL,
                VinculadoPor TEXT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_SeguimientoParticipantes_SeguimientoRetiroId_UsuarioId ON SeguimientoParticipantes(SeguimientoRetiroId, UsuarioId);",
            @"CREATE INDEX IF NOT EXISTS IX_SeguimientoParticipantes_SeguimientoRetiroId_NombreNormalizado ON SeguimientoParticipantes(SeguimientoRetiroId, NombreNormalizado);",
            @"CREATE TABLE IF NOT EXISTS SeguimientoRetiroPagos (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SeguimientoRetiroId INTEGER NOT NULL REFERENCES SeguimientosRetiro(Id) ON DELETE CASCADE,
                ParticipanteId INTEGER NOT NULL REFERENCES SeguimientoParticipantes(Id) ON DELETE CASCADE,
                Importe REAL NOT NULL,
                FormaPago TEXT NOT NULL,
                CajaId INTEGER NOT NULL REFERENCES Cajas(Id) ON DELETE RESTRICT,
                CajaNombre TEXT NOT NULL DEFAULT '',
                FechaPago TEXT NOT NULL,
                RegistradoPor TEXT NOT NULL,
                UsuarioRegistroId INTEGER NOT NULL,
                OperacionTesoreriaId INTEGER NOT NULL,
                HistorialPagoDeudaId INTEGER NULL,
                EsExterno INTEGER NOT NULL DEFAULT 0,
                Estado TEXT NOT NULL DEFAULT 'CONFIRMADO',
                IdempotencyKey TEXT NULL,
                FechaRegistro TEXT NOT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_SeguimientoRetiroPagos_IdempotencyKey ON SeguimientoRetiroPagos(IdempotencyKey);",
            @"CREATE TABLE IF NOT EXISTS SeguimientoRetiroHistorial (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SeguimientoRetiroId INTEGER NOT NULL REFERENCES SeguimientosRetiro(Id) ON DELETE CASCADE,
                ParticipanteId INTEGER NULL,
                TipoEvento TEXT NOT NULL,
                Descripcion TEXT NOT NULL,
                DetalleJson TEXT NULL,
                UsuarioNombre TEXT NOT NULL,
                FechaEvento TEXT NOT NULL
            );"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
            await AddColumnIfNotExistsAsync(context, "SeguimientosRetiro", "Eliminado", "INTEGER NOT NULL DEFAULT 0");
            await AddColumnIfNotExistsAsync(context, "SeguimientosRetiro", "EliminadoPor", "TEXT NULL");
            await AddColumnIfNotExistsAsync(context, "SeguimientosRetiro", "FechaEliminacion", "TEXT NULL");
        }
        catch { }
    }

    private static async Task EnsureSqliteRecordatoriosTablesAsync(AppDbContext context)
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS RecordatoriosProgramados (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nombre TEXT NOT NULL,
                Descripcion TEXT NULL,
                TipoRecordatorio TEXT NOT NULL DEFAULT 'DEUDAS_PENDIENTES',
                Frecuencia TEXT NOT NULL DEFAULT 'SEMANAL',
                DiaSemana INTEGER NOT NULL DEFAULT 3,
                HoraEnvio TEXT NOT NULL DEFAULT '19:00',
                ZonaHoraria TEXT NOT NULL DEFAULT 'America/Merida',
                EnviarPush INTEGER NOT NULL DEFAULT 1,
                EnviarCampanita INTEGER NOT NULL DEFAULT 1,
                TituloNotificacion TEXT NOT NULL,
                MensajeNotificacion TEXT NOT NULL,
                Activo INTEGER NOT NULL DEFAULT 1,
                UltimaEjecucionLocal TEXT NULL,
                UltimoEnvioUtc TEXT NULL,
                CreadoPor TEXT NOT NULL,
                FechaCreacion TEXT NOT NULL,
                ModificadoPor TEXT NULL,
                FechaModificacion TEXT NULL
            );",
            @"CREATE TABLE IF NOT EXISTS RecordatorioEjecuciones (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                RecordatorioId INTEGER NOT NULL REFERENCES RecordatoriosProgramados(Id) ON DELETE CASCADE,
                ClaveEjecucion TEXT NOT NULL,
                FechaEjecucionUtc TEXT NOT NULL,
                FechaProgramadaLocal TEXT NOT NULL,
                TotalDestinatarios INTEGER NOT NULL DEFAULT 0,
                EnviadasCorrectamente INTEGER NOT NULL DEFAULT 0,
                Fallidas INTEGER NOT NULL DEFAULT 0,
                CanalesUtilizados TEXT NOT NULL,
                Estado TEXT NOT NULL DEFAULT 'COMPLETADO',
                DetalleErroresJson TEXT NULL,
                DestinatariosJson TEXT NULL
            );",
            @"CREATE UNIQUE INDEX IF NOT EXISTS IX_RecordatorioEjecuciones_RecordatorioId_ClaveEjecucion ON RecordatorioEjecuciones(RecordatorioId, ClaveEjecucion);",
            @"CREATE TABLE IF NOT EXISTS NotificacionesUsuario (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                RecordatorioEjecucionId INTEGER NULL REFERENCES RecordatorioEjecuciones(Id) ON DELETE SET NULL,
                RecordatorioId INTEGER NULL,
                Titulo TEXT NOT NULL,
                Mensaje TEXT NOT NULL,
                Tipo TEXT NOT NULL DEFAULT 'RECORDATORIO_DEUDA',
                RutaDestino TEXT NOT NULL DEFAULT 'deudas',
                Leida INTEGER NOT NULL DEFAULT 0,
                FechaCreacion TEXT NOT NULL,
                FechaLectura TEXT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_NotificacionesUsuario_UsuarioId_Leida ON NotificacionesUsuario(UsuarioId, Leida);",
            @"CREATE TABLE IF NOT EXISTS PushSuscripciones (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UsuarioId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
                Endpoint TEXT NOT NULL,
                P256dh TEXT NOT NULL,
                Auth TEXT NOT NULL,
                UserAgent TEXT NULL,
                Activa INTEGER NOT NULL DEFAULT 1,
                FechaCreacion TEXT NOT NULL,
                UltimoEnvioUtc TEXT NULL,
                UltimoError TEXT NULL
            );",
            @"CREATE INDEX IF NOT EXISTS IX_PushSuscripciones_UsuarioId_Endpoint ON PushSuscripciones(UsuarioId, Endpoint);",
            @"CREATE TABLE IF NOT EXISTS VapidConfiguraciones (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PublicKey TEXT NOT NULL,
                PrivateKey TEXT NOT NULL,
                Subject TEXT NOT NULL,
                FechaCreacion TEXT NOT NULL
            );"
        };

        try
        {
            foreach (var sql in statements)
            {
                await context.Database.ExecuteSqlRawAsync(sql);
            }
        }
        catch { }
    }
}
