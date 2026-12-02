using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddSeguimientosRetiros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SeguimientosRetiro",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    ActividadDeudaId = table.Column<int>(type: "integer", nullable: false),
                    GoogleSheetsUrl = table.Column<string>(type: "text", nullable: true),
                    Estado = table.Column<string>(type: "text", nullable: false),
                    CreadoPor = table.Column<string>(type: "text", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimaSincronizacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CerradoPor = table.Column<string>(type: "text", nullable: true),
                    FechaCierre = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeguimientosRetiro", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeguimientosRetiro_ActividadesDeuda_ActividadDeudaId",
                        column: x => x.ActividadDeudaId,
                        principalTable: "ActividadesDeuda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SeguimientoParticipantes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SeguimientoRetiroId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: true),
                    AsignacionActividadDeudaId = table.Column<int>(type: "integer", nullable: true),
                    NombreExcel = table.Column<string>(type: "text", nullable: true),
                    NombreNormalizado = table.Column<string>(type: "text", nullable: false),
                    Origen = table.Column<string>(type: "text", nullable: false),
                    EstadoAsistencia = table.Column<string>(type: "text", nullable: false),
                    FechaAsistencia = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AsistenciaRegistradaPor = table.Column<string>(type: "text", nullable: true),
                    FechaRegistro = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaVinculacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VinculadoPor = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeguimientoParticipantes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeguimientoParticipantes_AsignacionesActividadDeuda_Asignac~",
                        column: x => x.AsignacionActividadDeudaId,
                        principalTable: "AsignacionesActividadDeuda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SeguimientoParticipantes_SeguimientosRetiro_SeguimientoReti~",
                        column: x => x.SeguimientoRetiroId,
                        principalTable: "SeguimientosRetiro",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SeguimientoParticipantes_Users_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SeguimientoRetiroHistorial",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SeguimientoRetiroId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: true),
                    TipoEvento = table.Column<string>(type: "text", nullable: false),
                    Descripcion = table.Column<string>(type: "text", nullable: false),
                    DetalleJson = table.Column<string>(type: "text", nullable: true),
                    UsuarioNombre = table.Column<string>(type: "text", nullable: false),
                    FechaEvento = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeguimientoRetiroHistorial", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeguimientoRetiroHistorial_SeguimientosRetiro_SeguimientoRe~",
                        column: x => x.SeguimientoRetiroId,
                        principalTable: "SeguimientosRetiro",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeguimientoRetiroPagos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SeguimientoRetiroId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: false),
                    Importe = table.Column<decimal>(type: "numeric", nullable: false),
                    FormaPago = table.Column<string>(type: "text", nullable: false),
                    CajaId = table.Column<int>(type: "integer", nullable: false),
                    CajaNombre = table.Column<string>(type: "text", nullable: false),
                    FechaPago = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RegistradoPor = table.Column<string>(type: "text", nullable: false),
                    UsuarioRegistroId = table.Column<int>(type: "integer", nullable: false),
                    OperacionTesoreriaId = table.Column<int>(type: "integer", nullable: false),
                    HistorialPagoDeudaId = table.Column<int>(type: "integer", nullable: true),
                    EsExterno = table.Column<bool>(type: "boolean", nullable: false),
                    Estado = table.Column<string>(type: "text", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "text", nullable: true),
                    FechaRegistro = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeguimientoRetiroPagos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeguimientoRetiroPagos_Cajas_CajaId",
                        column: x => x.CajaId,
                        principalTable: "Cajas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeguimientoRetiroPagos_SeguimientoParticipantes_Participant~",
                        column: x => x.ParticipanteId,
                        principalTable: "SeguimientoParticipantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SeguimientoRetiroPagos_SeguimientosRetiro_SeguimientoRetiro~",
                        column: x => x.SeguimientoRetiroId,
                        principalTable: "SeguimientosRetiro",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoParticipantes_AsignacionActividadDeudaId",
                table: "SeguimientoParticipantes",
                column: "AsignacionActividadDeudaId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoParticipantes_SeguimientoRetiroId_NombreNormaliz~",
                table: "SeguimientoParticipantes",
                columns: new[] { "SeguimientoRetiroId", "NombreNormalizado" });

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoParticipantes_SeguimientoRetiroId_UsuarioId",
                table: "SeguimientoParticipantes",
                columns: new[] { "SeguimientoRetiroId", "UsuarioId" });

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoParticipantes_UsuarioId",
                table: "SeguimientoParticipantes",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoRetiroHistorial_SeguimientoRetiroId",
                table: "SeguimientoRetiroHistorial",
                column: "SeguimientoRetiroId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoRetiroPagos_CajaId",
                table: "SeguimientoRetiroPagos",
                column: "CajaId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoRetiroPagos_IdempotencyKey",
                table: "SeguimientoRetiroPagos",
                column: "IdempotencyKey");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoRetiroPagos_ParticipanteId",
                table: "SeguimientoRetiroPagos",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoRetiroPagos_SeguimientoRetiroId",
                table: "SeguimientoRetiroPagos",
                column: "SeguimientoRetiroId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientosRetiro_ActividadDeudaId",
                table: "SeguimientosRetiro",
                column: "ActividadDeudaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeguimientoRetiroHistorial");

            migrationBuilder.DropTable(
                name: "SeguimientoRetiroPagos");

            migrationBuilder.DropTable(
                name: "SeguimientoParticipantes");

            migrationBuilder.DropTable(
                name: "SeguimientosRetiro");
        }
    }
}
