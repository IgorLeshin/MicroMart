using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Order.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ScopeIdempotencyKeysToUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_order_idempotency_keys",
                table: "order_idempotency_keys");

            migrationBuilder.AddColumn<Guid>(
                name: "user_id",
                table: "order_idempotency_keys",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Keys recorded before this migration keep working for the user
            // who placed the order. The column default stays in the database:
            // a replica of the previous version, still running while the
            // migration is applied, inserts keys without user_id. Such a key
            // is not found by the new version, so its repeat during the
            // rollout can create a second order - accepted for one local
            // replica; docs/02 "Backlog" has the cleanup.
            migrationBuilder.Sql("""
                UPDATE order_idempotency_keys k
                SET user_id = o.user_id
                FROM orders o
                WHERE o.id = k.order_id;
                """);

            migrationBuilder.AddPrimaryKey(
                name: "pk_order_idempotency_keys",
                table: "order_idempotency_keys",
                columns: new[] { "user_id", "idempotency_key" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old primary key allows a key once: keep its earliest row.
            migrationBuilder.Sql("""
                DELETE FROM order_idempotency_keys k
                USING order_idempotency_keys earlier
                WHERE earlier.idempotency_key = k.idempotency_key
                  AND (earlier.created_at, earlier.user_id) < (k.created_at, k.user_id);
                """);

            migrationBuilder.DropPrimaryKey(
                name: "pk_order_idempotency_keys",
                table: "order_idempotency_keys");

            migrationBuilder.DropColumn(
                name: "user_id",
                table: "order_idempotency_keys");

            migrationBuilder.AddPrimaryKey(
                name: "pk_order_idempotency_keys",
                table: "order_idempotency_keys",
                column: "idempotency_key");
        }
    }
}
