using FillIn.Shared.Results;

namespace FillIn.Modules.Matches.Application;

internal static class MatchErrors
{
    public static readonly Error CourtRequired = Error.Validation("court_required", "Elegí una cancha.");

    public static readonly Error StartRequired = Error.Validation("start_required", "Elegí el horario.");

    public static readonly Error FreeSlotsRequired =
        Error.Validation("free_slots_required", "Indicá cuántos jugadores te faltan.");

    public static readonly Error CourtNotFound =
        Error.NotFound("court_not_found", "No encontramos la cancha o todavía no acepta reservas.");

    public static readonly Error MatchNotFound =
        Error.NotFound("match_not_found", "No encontramos el partido o ya no está publicado.");

    public static readonly Error CategoryRequired = Error.Validation("category_required",
        "Elegí tu categoría de pádel en tu perfil para sumarte a partidos abiertos.");

    public static readonly Error InvalidSport = Error.Validation("invalid_sport", "El deporte tiene que ser padel o football.");

    public static readonly Error InvalidCategory =
        Error.Validation("invalid_category", "La categoría tiene que ser una de: seventh, sixth, fifth, fourth, third, second.");

    public static readonly Error InvalidTimeWindow =
        Error.Validation("invalid_time_window", "El horario \"desde\" tiene que ser anterior al \"hasta\".");
}
