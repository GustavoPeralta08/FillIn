using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Shared.Persistence;

public static class ModelBuilderExtensions
{
    public const int EnumMaxLength = 32;

    /// <summary>Stores the enum as snake_case text. Works for nullable enum properties too.</summary>
    public static PropertyBuilder StoredAsText<TEnum>(this PropertyBuilder property)
        where TEnum : struct, Enum
        => property.HasConversion(new SnakeCaseEnumConverter<TEnum>()).HasMaxLength(EnumMaxLength);

    /// <summary>Money in ARS: numeric(12,2). Never floating point.</summary>
    public static PropertyBuilder IsMoney(this PropertyBuilder property)
        => property.HasPrecision(12, 2);
}
