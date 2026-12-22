namespace FillIn.Modules.Payments.Domain;

/// <summary>
/// A Mercado Pago notification that was already processed. Its id is the primary key, written in
/// the same transaction as the payment update, so a repeated notification is applied only once.
/// </summary>
public class WebhookNotification
{
    public required string Id { get; set; }
    public required string Topic { get; set; }
    public required string ResourceId { get; set; }
    public DateTime ProcessedAt { get; set; }
}
