using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddRecordatoriosYNotificaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PushSuscripciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Endpoint = table.Column<string>(type: "text", nullable: false),
                    P256dh = table.Column<string>(type: "text", nullable: false),
                    Auth = table.Column<string>(type: "text", nullable: false),
                    UserAgent = table.Column<string>(type: "text", nullable: true),
                    Activa = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimoEnvioUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UltimoError = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushSuscripciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PushSuscripciones_Users_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecordatoriosProgramados",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    Descripcion = table.Column<string>(type: "text", nullable: true),
                    TipoRecordatorio = table.Column<string>(type: "text", nullable: false),
                    Frecuencia = table.Column<string>(type: "text", nullable: false),
                    DiaSemana = table.Column<int>(type: "integer", nullable: false),
                    HoraEnvio = table.Column<string>(type: "text", nullable: false),
                    ZonaHoraria = table.Column<string>(type: "text", nullable: false),
                    EnviarPush = table.Column<bool>(type: "boolean", nullable: false),
                    EnviarCampanita = table.Column<bool>(type: "boolean", nullable: false),
                    TituloNotificacion = table.Column<string>(type: "text", nullable: false),
                    MensajeNotificacion = table.Column<string>(type: "text", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    UltimaEjecucionLocal = table.Column<string>(type: "text", nullable: true),
                    UltimoEnvioUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreadoPor = table.Column<string>(type: "text", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ModificadoPor = table.Column<string>(type: "text", nullable: true),
                    FechaModificacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordatoriosProgramados", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VapidConfiguraciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PublicKey = table.Column<string>(type: "text", nullable: false),
                    PrivateKey = table.Column<string>(type: "text", nullable: false),
                    Subject = table.Column<string>(type: "text", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VapidConfiguraciones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecordatorioEjecuciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RecordatorioId = table.Column<int>(type: "integer", nullable: false),
                    ClaveEjecucion = table.Column<string>(type: "text", nullable: false),
                    FechaEjecucionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaProgramadaLocal = table.Column<string>(type: "text", nullable: false),
                    TotalDestinatarios = table.Column<int>(type: "integer", nullable: false),
                    EnviadasCorrectamente = table.Column<int>(type: "integer", nullable: false),
                    Fallidas = table.Column<int>(type: "integer", nullable: false),
                    CanalesUtilizados = table.Column<string>(type: "text", nullable: false),
                    Estado = table.Column<string>(type: "text", nullable: false),
                    DetalleErroresJson = table.Column<string>(type: "text", nullable: true),
                    DestinatariosJson = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordatorioEjecuciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecordatorioEjecuciones_RecordatoriosProgramados_Recordator~",
                        column: x => x.RecordatorioId,
                        principalTable: "RecordatoriosProgramados",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NotificacionesUsuario",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    RecordatorioEjecucionId = table.Column<int>(type: "integer", nullable: true),
                    RecordatorioId = table.Column<int>(type: "integer", nullable: true),
                    Titulo = table.Column<string>(type: "text", nullable: false),
                    Mensaje = table.Column<string>(type: "text", nullable: false),
                    Tipo = table.Column<string>(type: "text", nullable: false),
                    RutaDestino = table.Column<string>(type: "text", nullable: false),
                    Leida = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaLectura = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificacionesUsuario", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificacionesUsuario_RecordatorioEjecuciones_RecordatorioE~",
                        column: x => x.RecordatorioEjecucionId,
                        principalTable: "RecordatorioEjecuciones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_NotificacionesUsuario_Users_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificacionesUsuario_RecordatorioEjecucionId",
                table: "NotificacionesUsuario",
                column: "RecordatorioEjecucionId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificacionesUsuario_UsuarioId_Leida",
                table: "NotificacionesUsuario",
                columns: new[] { "UsuarioId", "Leida" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificacionesUsuario_UsuarioId_RecordatorioEjecucionId",
                table: "NotificacionesUsuario",
                columns: new[] { "UsuarioId", "RecordatorioEjecucionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PushSuscripciones_UsuarioId_Endpoint",
                table: "PushSuscripciones",
                columns: new[] { "UsuarioId", "Endpoint" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordatorioEjecuciones_RecordatorioId_ClaveEjecucion",
                table: "RecordatorioEjecuciones",
                columns: new[] { "RecordatorioId", "ClaveEjecucion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificacionesUsuario");

            migrationBuilder.DropTable(
                name: "PushSuscripciones");

            migrationBuilder.DropTable(
                name: "VapidConfiguraciones");

            migrationBuilder.DropTable(
                name: "RecordatorioEjecuciones");

            migrationBuilder.DropTable(
                name: "RecordatoriosProgramados");
        }
    }
}
