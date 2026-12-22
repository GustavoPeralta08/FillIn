using Microsoft.AspNetCore.DataProtection;

namespace FillIn.Modules.Payments.Application;

/// <summary>Encrypts sellers' Mercado Pago tokens at rest (ASP.NET Core Data Protection).</summary>
internal sealed class SellerTokens(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("FillIn.Payments.MercadoPago.SellerTokens.v1");

    public string Protect(string token) => _protector.Protect(token);

    public string Unprotect(string protectedToken) => _protector.Unprotect(protectedToken);
}
