using FillIn.Modules.Payments.Domain;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Payments.Persistence;

public class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string Schema = "payments";

    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<MercadoPagoConnection> MercadoPagoConnections => Set<MercadoPagoConnection>();
    public DbSet<WebhookNotification> WebhookNotifications => Set<WebhookNotification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentsDbContext).Assembly);
    }

    /// <summary>Reads a payment and locks its row until the transaction ends (serializes webhook deliveries).</summary>
    /// <summary>The club's connection, locked until the transaction ends (null if there is none).</summary>
    internal async Task<MercadoPagoConnection?> LockConnectionAsync(Guid clubId, CancellationToken ct)
    {
        var rows = await MercadoPagoConnections
            .FromSql($"SELECT * FROM payments.mercado_pago_connections WHERE club_id = {clubId} FOR UPDATE")
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    internal async Task<Payment?> LockPaymentAsync(Guid paymentId, CancellationToken ct)
    {
        var rows = await Payments
            .FromSql($"SELECT *, xmin FROM payments.payments WHERE id = {paymentId} FOR UPDATE")
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }
}
