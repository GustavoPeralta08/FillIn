using System.Text;

namespace FillIn.Shared.Persistence;

/// <summary>
/// Enums are stored as readable snake_case text ("manual_booking") instead of integers or
/// native PostgreSQL enum types, so values can be added later without a type migration.
/// A CHECK constraint (see <see cref="CheckIn{TEnum}"/>) keeps the column closed to known values.
/// </summary>
public static class EnumText
{
    public static string ToDb<TEnum>(TEnum value) where TEnum : struct, Enum
        => ToSnakeCase(value.ToString());

    public static TEnum FromDb<TEnum>(string value) where TEnum : struct, Enum
        => Enum.GetValues<TEnum>().First(v => ToDb(v) == value);

    /// <summary>SQL for a CHECK constraint, e.g. <c>status IN ('held', 'confirmed')</c>.</summary>
    public static string CheckIn<TEnum>(string column) where TEnum : struct, Enum
        => $"{column} IN ({string.Join(", ", Enum.GetValues<TEnum>().Select(v => $"'{ToDb(v)}'"))})";

    private static string ToSnakeCase(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && !char.IsUpper(name[i - 1]))
            {
                sb.Append('_');
            }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
