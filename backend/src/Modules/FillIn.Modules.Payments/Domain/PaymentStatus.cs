namespace FillIn.Modules.Payments.Domain;

/// <summary>Mirrors the Mercado Pago payment lifecycle we care about.</summary>
public enum PaymentStatus { Pending, Approved, Rejected, Refunded }
