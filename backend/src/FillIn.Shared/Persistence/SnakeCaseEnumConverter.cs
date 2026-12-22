using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FillIn.Shared.Persistence;

public sealed class SnakeCaseEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumText.ToDb(value),
    text => EnumText.FromDb<TEnum>(text))
    where TEnum : struct, Enum;
