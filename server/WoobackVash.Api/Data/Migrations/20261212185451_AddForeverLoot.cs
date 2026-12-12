using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WoobackVash.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddForeverLoot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ForeverLootAwards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    WinnerName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    WinnerSlug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    WinnerClass = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    Disenchanted = table.Column<bool>(type: "boolean", nullable: false),
                    AwardedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EnteredByUid = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Checksum = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    OffSpec = table.Column<bool>(type: "boolean", nullable: false),
                    SoftReserve = table.Column<bool>(type: "boolean", nullable: false),
                    Tmb = table.Column<bool>(type: "boolean", nullable: false),
                    Wishlist = table.Column<bool>(type: "boolean", nullable: false),
                    PlusOne = table.Column<bool>(type: "boolean", nullable: false),
                    AwardedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForeverLootAwards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ForeverLootRolls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AwardId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PlayerSlug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Class = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    Amount = table.Column<int>(type: "integer", nullable: false),
                    Classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: true),
                    PlusOneState = table.Column<int>(type: "integer", nullable: true),
                    RolledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForeverLootRolls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ForeverLootRolls_ForeverLootAwards_AwardId",
                        column: x => x.AwardId,
                        principalTable: "ForeverLootAwards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ForeverLootAwards_AwardedAt",
                table: "ForeverLootAwards",
                column: "AwardedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ForeverLootAwards_Checksum",
                table: "ForeverLootAwards",
                column: "Checksum",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ForeverLootAwards_WinnerSlug",
                table: "ForeverLootAwards",
                column: "WinnerSlug");

            migrationBuilder.CreateIndex(
                name: "IX_ForeverLootRolls_AwardId",
                table: "ForeverLootRolls",
                column: "AwardId");

            migrationBuilder.CreateIndex(
                name: "IX_ForeverLootRolls_PlayerSlug",
                table: "ForeverLootRolls",
                column: "PlayerSlug");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ForeverLootRolls");

            migrationBuilder.DropTable(
                name: "ForeverLootAwards");
        }
    }
}
