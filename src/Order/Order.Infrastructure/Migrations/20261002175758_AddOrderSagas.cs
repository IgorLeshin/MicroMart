using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Order.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderSagas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_orders_status_created_at",
                table: "orders");

            migrationBuilder.CreateTable(
                name: "order_sagas",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    release_pending = table.Column<bool>(type: "boolean", nullable: false),
                    refund_pending = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)

                    // No xmin column: it is the PostgreSQL system column the
                    // row-version token maps to, it cannot be created (same
                    // manual fix as AddSagaStateAndProcessedMessages).
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_sagas", x => x.order_id);
                    table.ForeignKey(
                        name: "fk_order_sagas_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_sagas_state_created_at",
                table: "order_sagas",
                columns: new[] { "state", "created_at" });

            // docs/07 "Transition from choreography": orders still in flight get the saga the
            // orchestrator would have given them. The deadline counts from
            // the order's own created_at. Cancelled/Completed orders get no
            // row - no transition leaves those statuses.
            migrationBuilder.Sql("""
                INSERT INTO order_sagas (order_id, state, release_pending, refund_pending, created_at, updated_at)
                SELECT id,
                       CASE status WHEN 'Created' THEN 'Reserving' WHEN 'Confirmed' THEN 'Charging' ELSE 'Paid' END,
                       false, false, created_at, now()
                FROM orders
                WHERE status IN ('Created', 'Confirmed', 'Paid');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_sagas");

            migrationBuilder.CreateIndex(
                name: "ix_orders_status_created_at",
                table: "orders",
                columns: new[] { "status", "created_at" });
        }
    }
}
