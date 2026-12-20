using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasPay.Notification.Infrastructure.Persistence.Migrations;

public partial class AddTraceContext : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                table: "deferred_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceState",
                table: "deferred_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                table: "notification_deliveries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceState",
                table: "notification_deliveries",
                type: "text",
                nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.DropColumn(name: "TraceParent", table: "deferred_events");
            migrationBuilder.DropColumn(name: "TraceState", table: "deferred_events");
            migrationBuilder.DropColumn(name: "TraceParent", table: "notification_deliveries");
            migrationBuilder.DropColumn(name: "TraceState", table: "notification_deliveries");
    }
}
