using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.Services;

var builder = WebApplication.CreateBuilder(args);

if (args.Contains("--test-deudas"))
{
    var code = await OmegaTesoreria.Api.Tests.DeudasEventosTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-ventas"))
{
    var code = await OmegaTesoreria.Api.Tests.VentasPedidosTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-cajas"))
{
    var code = await OmegaTesoreria.Api.Tests.CajasTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-presupuestos"))
{
    var code = await OmegaTesoreria.Api.Tests.PresupuestosAreasTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-reportes"))
{
    var code = await OmegaTesoreria.Api.Tests.ReportesPeriodoTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-evidencias-r2"))
{
    var code = await OmegaTesoreria.Api.Tests.EvidenciasR2Tests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-seguimientos"))
{
    var code = await OmegaTesoreria.Api.Tests.SeguimientosTests.RunAllTestsAsync();
    Environment.Exit(code);
}

if (args.Contains("--test-recordatorios"))
{
    var code = await OmegaTesoreria.Api.Tests.RecordatoriosTests.RunAllTestsAsync();
    Environment.Exit(code);
}

// Soporte para despliegue en web pública (Render, Railway, Fly.io, etc.)
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// 1. Configuración de Base de Datos (PostgreSQL en Producción / SQLite en Local)
var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
var defaultConn = builder.Configuration.GetConnectionString("DefaultConnection");

string? postgresConnString = null;

// Solo tratar como PostgreSQL si viene en DATABASE_URL o si contiene keywords de postgres / Host=
var candidateConn = !string.IsNullOrEmpty(databaseUrl) ? databaseUrl : defaultConn;

if (!string.IsNullOrEmpty(candidateConn) &&
    (candidateConn.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
     candidateConn.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) ||
     candidateConn.Contains("Host=", StringComparison.OrdinalIgnoreCase) ||
     candidateConn.Contains("Server=", StringComparison.OrdinalIgnoreCase)))
{
    if (candidateConn.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
        candidateConn.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        // Parsear URL de estilo postgres://user:pass@host:port/database común en Neon y Render
        var uri = new Uri(candidateConn);
        var userInfo = uri.UserInfo.Split(':');
        var npgsqlBuilder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Username = userInfo[0],
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            Database = uri.AbsolutePath.TrimStart('/'),
            SslMode = SslMode.Require,
            Pooling = true
        };
        postgresConnString = npgsqlBuilder.ToString();
    }
    else
    {
        postgresConnString = candidateConn;
    }
}

if (!string.IsNullOrEmpty(postgresConnString))
{
    Console.WriteLine("[Database] Configurando proveedor PostgreSQL (Neon Cloud)...");
    builder.Services.AddDbContext<AppDbContext>(options =>
    {
        options.UseNpgsql(postgresConnString);
    });

    // En producción con PostgreSQL, persistir las claves de Data Protection en la base de datos
    builder.Services.AddDataProtection()
        .SetApplicationName("OmegaTesoreria")
        .PersistKeysToDbContext<AppDbContext>();
}
else
{
    Console.WriteLine("[Database] No se detectó DATABASE_URL. Usando SQLite local...");
    var customDbDir = Environment.GetEnvironmentVariable("DATABASE_DIR");
    var dbDirectory = !string.IsNullOrEmpty(customDbDir)
        ? Path.GetFullPath(customDbDir)
        : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "../database"));

    if (!Directory.Exists(dbDirectory)) Directory.CreateDirectory(dbDirectory);

    var keysDirectory = Path.Combine(dbDirectory, "keys");
    if (!Directory.Exists(keysDirectory)) Directory.CreateDirectory(keysDirectory);

    var dbPath = Path.Combine(dbDirectory, "tesoreria.db");
    var sqliteConnString = $"Data Source={dbPath}";

    builder.Services.AddDbContext<AppDbContext>(options =>
    {
        options.UseSqlite(sqliteConnString);
    });

    builder.Services.AddDataProtection()
        .SetApplicationName("OmegaTesoreria")
        .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory));
}

// 2. Dependency Injection
builder.Services.AddHttpClient();
builder.Services.AddSingleton<IR2StorageService, R2StorageService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ITesoreriaService, TesoreriaService>();
builder.Services.AddScoped<IVentasService, VentasService>();
builder.Services.AddScoped<IPresupuestosService, PresupuestosService>();
builder.Services.AddScoped<IDeudasEventosService, DeudasEventosService>();
builder.Services.AddScoped<IReportesPeriodoService, ReportesPeriodoService>();
builder.Services.AddScoped<ISeguimientosService, SeguimientosService>();
builder.Services.AddScoped<IPushNotificationService, PushNotificationService>();
builder.Services.AddScoped<IRecordatoriosService, RecordatoriosService>();
builder.Services.AddHostedService<RecordatoriosBackgroundService>();

// 3. JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? Environment.GetEnvironmentVariable("Jwt__Key")
    ?? "OmegaSecretKeyForTreasuryManagementApplicationLocalSecure2026!";

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? Environment.GetEnvironmentVariable("Jwt__Issuer")
    ?? "OmegaTesoreria";

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? Environment.GetEnvironmentVariable("Jwt__Audience")
    ?? "OmegaTesoreriaClients";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// 4. CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowLocalAndLAN", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("Content-Disposition");
    });
});

// 5. Controllers y JSON options
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });

builder.Services.AddOpenApi();

var app = builder.Build();

// 6. Migraciones automáticas e inicialización de datos
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbInitializer.InitializeAsync(context);

    if (args.Contains("--migrar-evidencias-r2"))
    {
        var presupuestos = scope.ServiceProvider.GetRequiredService<IPresupuestosService>();
        int batchSize = 25;
        var batchArg = args.FirstOrDefault(a => a.StartsWith("--batch=", StringComparison.OrdinalIgnoreCase));
        if (batchArg != null && int.TryParse(batchArg.Split('=')[1], out var parsed))
            batchSize = parsed;

        Console.WriteLine("==================================================");
        Console.WriteLine("Migración segura de evidencias hacia Cloudflare R2");
        Console.WriteLine("==================================================");

        int totalMigradas = 0;
        int totalFallidas = 0;
        OmegaTesoreria.Api.DTOs.EvidenciaMigracionReporteDto? ultimoReporte = null;

        while (true)
        {
            var reporte = await presupuestos.MigrarEvidenciasAR2Async(batchSize);
            ultimoReporte = reporte;
            totalMigradas += reporte.MigradasCorrectamente;
            totalFallidas += reporte.FallidasEnLote;

            Console.WriteLine($"Lote procesado: {reporte.ProcesadasEnLote} | Migradas: {reporte.MigradasCorrectamente} | Fallidas: {reporte.FallidasEnLote} | Pendientes: {reporte.PendientesRestantes}");
            foreach (var err in reporte.Errores)
                Console.WriteLine($"  [ERROR] Evidencia #{err.EvidenciaId} (Mov #{err.MovimientoPresupuestoId}, {err.NombreArchivo}): {err.Error}");

            if (reporte.ProcesadasEnLote == 0 || reporte.PendientesRestantes == 0 || reporte.MigradasCorrectamente == 0)
                break;
        }

        var estado = await presupuestos.GetEstadoMigracionR2Async();
        Console.WriteLine("==================================================");
        Console.WriteLine($"Total evidencias en BD: {estado.TotalEvidencias}");
        Console.WriteLine($"Migradas en esta ejecución: {totalMigradas}");
        Console.WriteLine($"Fallidas en esta ejecución: {totalFallidas}");
        Console.WriteLine($"Pendientes restantes: {estado.PendientesDeMigrar}");
        Console.WriteLine($"Espacio aprox. liberable en Neon (Base64 conservado hasta autorización): {estado.EspacioAproximadoLiberableMb:N2} MB ({estado.EspacioAproximadoLiberableBytes:N0} bytes)");
        Console.WriteLine("==================================================");
        Environment.Exit(totalFallidas > 0 ? 1 : 0);
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var path = ctx.Context.Request.Path.Value ?? string.Empty;
        if (path.Equals("/sw.js", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/manifest.webmanifest", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/index.html", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers["Pragma"] = "no-cache";
            ctx.Context.Response.Headers["Expires"] = "0";
        }
    }
});

app.UseCors("AllowLocalAndLAN");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();
