namespace FillIn.Modules.Payments.Persistence;

public static class PaymentsConstraints
{
    /// <summary>A second insert of the same notification id means it was already processed.</summary>
    public const string WebhookNotificationsPrimaryKey = "pk_webhook_notifications";
}
