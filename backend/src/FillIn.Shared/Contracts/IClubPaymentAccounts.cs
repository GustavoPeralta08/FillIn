namespace FillIn.Shared.Contracts;

/// <summary>Implemented by the Clubs module: club data that Payments needs, and its Mercado Pago flag.</summary>
public interface IClubPaymentAccounts
{
    /// <summary>The club, or null if it doesn't exist or is archived.</summary>
    Task<ClubPaymentInfo?> GetClubAsync(Guid clubId, CancellationToken cancellationToken = default);

    Task SetMercadoPagoConnectedAsync(Guid clubId, bool connected, CancellationToken cancellationToken = default);
}

public sealed record ClubPaymentInfo(Guid ClubId, Guid OwnerUserId, string Name, bool MpAccountConnected);
