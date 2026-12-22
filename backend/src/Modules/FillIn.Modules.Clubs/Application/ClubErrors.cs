using FillIn.Shared.Results;

namespace FillIn.Modules.Clubs.Application;

/// <summary>Every expected Clubs failure, with the message the user sees (es-AR).</summary>
internal static class ClubErrors
{
    public static readonly Error ClubNotFound = Error.NotFound("club_not_found", "No encontramos el club.");

    public static readonly Error NotYourClub =
        new("not_your_club", "No tenés permiso para administrar este club.", 403);

    public static readonly Error InvalidClubName =
        Error.Validation("invalid_club_name", "Ingresá el nombre del club (entre 2 y 120 caracteres).");

    public static readonly Error InvalidAddress =
        Error.Validation("invalid_address", "Ingresá la dirección (entre 5 y 200 caracteres).");

    public static readonly Error InvalidArea =
        Error.Validation("invalid_area", "Ingresá el barrio o la zona (entre 2 y 80 caracteres).");

    public static readonly Error InvalidDeposit =
        Error.Validation("invalid_deposit", "La seña tiene que ser un porcentaje entre 0 y 100.");

    public static readonly Error InvalidCancellationNotice =
        Error.Validation("invalid_cancellation_notice", "La anticipación para cancelar tiene que estar entre 0 y 720 horas.");

    public static readonly Error InvalidStatus =
        Error.Validation("invalid_status", "Elegí un estado válido: pending, verified o rejected.");

    public static readonly Error RejectionReasonRequired =
        Error.Validation("rejection_reason_required", "Contale al club qué tiene que corregir (entre 5 y 500 caracteres).");

    public static readonly Error CourtNotFound = Error.NotFound("court_not_found", "No encontramos la cancha.");

    public static readonly Error ImageRequired =
        Error.Validation("image_required", "Elegí una foto para subir (campo \"file\").");

    public static Error ImageTooLarge(int maxBytes) =>
        Error.Validation("image_too_large", $"La foto es demasiado pesada. El máximo es {maxBytes / (1024 * 1024)} MB.");

    public static readonly Error InvalidImageType =
        Error.Validation("invalid_image_type", "La foto tiene que ser JPG, PNG o WebP.");

    public static Error TooManyImages(int max) =>
        Error.Conflict("too_many_images", $"Una cancha puede tener hasta {max} fotos. Borrá alguna para subir otra.");

    public static readonly Error ImageNotFound = Error.NotFound("image_not_found", "No encontramos la foto.");

    public static readonly Error InvalidCourtName =
        Error.Validation("invalid_court_name", "Ingresá el nombre de la cancha (hasta 60 caracteres).");

    public static readonly Error CourtNameTaken =
        Error.Conflict("court_name_taken", "Ya tenés una cancha con ese nombre en este club.");

    public static readonly Error SportRequired =
        Error.Validation("sport_required", "Elegí el deporte: pádel o fútbol.");

    public static readonly Error InvalidCourtFormat =
        Error.Validation("invalid_court_format",
            "Las canchas de fútbol necesitan un formato (f5, f7 o f11) y las de pádel no llevan formato.");

    public static readonly Error ScheduleRequired =
        Error.Validation("schedule_required", "Mandá la lista de franjas (vacía para cerrar la cancha).");

    public static Error InvalidPriceSlot(int position) =>
        Error.Validation("invalid_price_slot",
            $"La franja {position} está incompleta o el horario no es válido (tiene que terminar después de empezar).");

    public static Error InvalidPrice(int position) =>
        Error.Validation("invalid_price", $"El precio de la franja {position} tiene que estar entre $0 y $10.000.000.");

    public static Error PriceSlotsOverlap(DayOfWeek day, string first, string second) =>
        Error.Validation("price_slots_overlap", $"Las franjas del {SpanishDay(day)} se superponen ({first} y {second}).");

    public static readonly Error ScheduleChangedConcurrently =
        Error.Conflict("schedule_changed", "Alguien cambió este horario al mismo tiempo. Recargá y probá de nuevo.");


    public static string SpanishDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "lunes",
        DayOfWeek.Tuesday => "martes",
        DayOfWeek.Wednesday => "miércoles",
        DayOfWeek.Thursday => "jueves",
        DayOfWeek.Friday => "viernes",
        DayOfWeek.Saturday => "sábado",
        _ => "domingo",
    };
}
