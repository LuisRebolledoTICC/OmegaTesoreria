using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddEvidenciasR2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "DatosBase64",
                table: "PresupuestoEvidencias",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "Almacenamiento",
                table: "PresupuestoEvidencias",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ObjectKey",
                table: "PresupuestoEvidencias",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TamanoBytes",
                table: "PresupuestoEvidencias",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PresupuestoEvidenciasPendientesR2",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EvidenciaIdOriginal = table.Column<int>(type: "integer", nullable: false),
                    MovimientoPresupuestoId = table.Column<int>(type: "integer", nullable: false),
                    ObjectKey = table.Column<string>(type: "text", nullable: false),
                    UltimoError = table.Column<string>(type: "text", nullable: true),
                    Intentos = table.Column<int>(type: "integer", nullable: false),
                    FechaRegistro = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaUltimoIntento = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoEvidenciasPendientesR2", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoEvidencias_ObjectKey",
                table: "PresupuestoEvidencias",
                column: "ObjectKey");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoEvidenciasPendientesR2_ObjectKey",
                table: "PresupuestoEvidenciasPendientesR2",
                column: "ObjectKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PresupuestoEvidenciasPendientesR2");

            migrationBuilder.DropIndex(
                name: "IX_PresupuestoEvidencias_ObjectKey",
                table: "PresupuestoEvidencias");

            migrationBuilder.DropColumn(
                name: "Almacenamiento",
                table: "PresupuestoEvidencias");

            migrationBuilder.DropColumn(
                name: "ObjectKey",
                table: "PresupuestoEvidencias");

            migrationBuilder.DropColumn(
                name: "TamanoBytes",
                table: "PresupuestoEvidencias");

            migrationBuilder.AlterColumn<string>(
                name: "DatosBase64",
                table: "PresupuestoEvidencias",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
        }
    }
}
