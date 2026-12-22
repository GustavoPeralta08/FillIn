using FillIn.Shared.Results;

namespace FillIn.Modules.Bookings.Application;

/// <summary>Every expected Bookings failure, with the message the user sees (es-AR).</summary>
internal static class BookingErrors
{
    public static readonly Error CourtNotFound =
        Error.NotFound("court_not_found", "No encontramos la cancha o todavía no acepta reservas.");

    public static readonly Error NotYourClub =
        new("not_your_club", "No tenés permiso para cargar reservas en esta cancha.", 403);

    public static readonly Error InvalidSport =
        Error.Validation("invalid_sport", "El deporte tiene que ser padel o football.");

    public static readonly Error InvalidTimeWindow =
        Error.Validation("invalid_time_window", "El horario «desde» tiene que ser anterior al «hasta».");

    public static readonly Error DateInThePast =
        Error.Validation("date_in_the_past", "Ese día ya pasó. Elegí hoy o un día más adelante.");

    public static readonly Error ClubNotFound = Error.NotFound("club_not_found", "No encontramos el club.");

    public static readonly Error NotYourClubAgenda =
        new("not_your_club", "No tenés permiso para ver la agenda de este club.", 403);

    public static readonly Error InvalidAgendaRange =
        Error.Validation("invalid_agenda_range", "La agenda se puede ver de a 1 a 7 días, hasta un año atrás o adelante.");

    public static readonly Error NotPaidAtClub =
        Error.Validation("not_paid_at_club", "Solo las reservas que se pagan en el club se marcan como cobradas. Las de la app se pagan por Mercado Pago.");

    public static readonly Error OnlyOrganizerCancelsBooking =
        Error.Forbidden("only_organizer_cancels", "Solo quien hizo la reserva puede cancelarla.");

    public static readonly Error OnlyOrganizerCancelsMatch =
        Error.Forbidden("only_organizer_cancels", "Solo quien organizó el partido puede cancelarlo. Si no podés ir, salite del partido.");

    public static readonly Error IsOpenMatch =
        Error.Conflict("is_open_match", "Es un partido abierto: cancelalo desde el partido.");

    public static readonly Error AlreadyCancelled =
        Error.Conflict("already_cancelled", "Esta reserva ya no está activa: se liberó por falta de pago.");

    public static readonly Error CannotCancelStarted =
        Error.Conflict("cannot_cancel_started", "El turno ya empezó, no se puede cancelar.");

    public static readonly Error BlockNotFound = Error.NotFound("block_not_found", "No encontramos el bloqueo.");

    public static readonly Error InvalidBlockPeriod =
        Error.Validation("invalid_block_period",
            "El bloqueo tiene que tener inicio y fin, terminar después de empezar y no puede estar en el pasado.");

    public static readonly Error BlockReasonRequired =
        Error.Validation("block_reason_required", "Elegí el motivo del bloqueo.");

    public static readonly Error BlockOverlaps =
        Error.Conflict("block_overlaps", "Ya hay una reserva o un bloqueo en ese horario para esta cancha. Cancelá la reserva o elegí otro horario.");

    public static readonly Error CourtRequired = Error.Validation("court_required", "Elegí una cancha.");

    public static readonly Error StartRequired = Error.Validation("start_required", "Elegí el horario.");

    public static readonly Error PaymentModeRequired =
        Error.Validation("payment_mode_required", "Elegí cómo vas a pagar: full, split o alias.");

    public static readonly Error NotATurn =
        Error.Validation("not_a_turn", "Ese horario no está en la grilla de la cancha. Elegí uno de los turnos disponibles.");

    public static readonly Error InThePast =
        Error.Validation("in_the_past", "Ese horario ya pasó. Elegí uno más adelante.");

    public static readonly Error InvalidPeriod =
        Error.Validation("invalid_period", "La reserva tiene que terminar después de empezar, durar hasta 24 horas y no estar en el pasado.");

    public static readonly Error InvalidCustomerName =
        Error.Validation("invalid_customer_name", "El nombre del cliente puede tener hasta 120 caracteres.");

    public static readonly Error InvalidPrice =
        Error.Validation("invalid_price", "El precio tiene que estar entre $0 y $10.000.000.");

    public static readonly Error SlotBlocked =
        Error.Conflict("slot_blocked", "La cancha está bloqueada en ese horario. Elegí otro.");

    public static readonly Error SplitOnlyForOpenMatches =
        Error.Validation("split_only_for_open_matches",
            "El pago dividido es para partidos abiertos. Para una reserva elegí full o alias.");

    // ---- Payments ----

    public static readonly Error BookingNotFound = Error.NotFound("booking_not_found", "No encontramos la reserva.");

    public static readonly Error NotPayable =
        Error.Conflict("not_payable", "Esta reserva ya no se puede pagar: venció o se canceló.");

    public static readonly Error NothingToPay = Error.Conflict("nothing_to_pay", "Esto ya está pagado.");

    public static readonly Error PaidAtTheClub =
        Error.Validation("paid_at_the_club", "Esta reserva se paga en el club.");

    public static readonly Error OnlyOrganizerPaysCourt =
        Error.Forbidden("only_organizer_pays", "Solo quien organizó la reserva paga la cancha. Vos le pagás tu parte por alias.");

    public static readonly Error NotAParticipant =
        Error.Forbidden("not_a_participant", "No sos parte de esta reserva.");

    public static readonly Error NotAnAliasBooking =
        Error.Validation("not_alias_booking", "En esta reserva los pagos se hacen por Mercado Pago, no por alias.");

    public static readonly Error OnlyOrganizerConfirms =
        Error.Forbidden("only_organizer_confirms", "Solo quien organizó la reserva puede confirmar los pagos.");

    public static readonly Error CourtAlreadyCovered =
        Error.Conflict("court_already_covered", "La cancha ya está paga: quien organizó pagó el total.");

    public static readonly Error OrganizerPaysFirst =
        Error.Conflict("organizer_pays_first", "Primero quien organizó tiene que pagar su parte para confirmar la reserva.");

    public static readonly Error SplitDeadlinePassed =
        Error.Conflict("split_deadline_passed",
            "Ya pasó el plazo para pagar tu parte por la app. Arreglá directamente con quien organizó.");

    // ---- Payment plan and invites ----

    public static readonly Error OnlyOrganizerChangesPlan =
        Error.Forbidden("only_organizer_changes_plan", "Solo quien organizó la reserva elige cómo se paga.");

    public static readonly Error PlanLocked =
        Error.Conflict("plan_locked", "Ya no se puede cambiar cómo se paga: alguien ya pagó o avisó que transfirió.");

    public static readonly Error InvalidPlanMode =
        Error.Validation("invalid_plan_mode", "Elegí cómo se paga: completo, dividido o por alias.");

    public static Error InvalidPlayers(int min, int max) =>
        Error.Validation("invalid_players", $"La cantidad de jugadores tiene que estar entre {min} y {max}.");

    public static readonly Error AliasRequired =
        Error.Validation("alias_required", "Para cobrar por alias primero cargá tu alias o CBU/CVU en tu perfil.");

    public static readonly Error SplitTooLate =
        Error.Validation("split_too_late",
            "Falta muy poco para el turno para dividir el pago por la app. Pagalo completo o por alias.");

    public static readonly Error InviteNotFound =
        Error.NotFound("invite_not_found", "El link de invitación no es válido o la reserva ya no existe.");

    public static readonly Error InviteClosed =
        Error.Conflict("invite_closed", "Esta reserva ya no suma jugadores.");

    public static readonly Error BookingFull =
        Error.Conflict("booking_full", "Ya están todos los lugares ocupados.");

    // ---- Open matches ----

    public static Error InvalidMatchSlots(int capacity) =>
        Error.Validation("invalid_match_slots",
            $"Un partido en esta cancha tiene entre 2 y {capacity} jugadores, y tiene que faltar al menos uno (pero no todos).");

    public static readonly Error CategoryOnlyForPadel =
        Error.Validation("category_only_for_padel", "La categoría es solo para partidos de pádel.");

    public static readonly Error TooLateToOpen =
        Error.Validation("too_late_to_open",
            "Falta muy poco para ese turno como para armar un partido abierto. Reservalo directamente.");

    public static readonly Error MatchNotFound = Error.NotFound("match_not_found", "No encontramos el partido.");

    public static readonly Error MatchClosed =
        Error.Conflict("match_closed", "Este partido ya no acepta jugadores.");

    public static readonly Error MatchFull = Error.Conflict("match_full", "El partido ya está completo.");

    public static readonly Error AlreadyJoined = Error.Conflict("already_joined", "Ya estás anotado en este partido.");

    public static readonly Error NotJoined = Error.NotFound("not_joined", "No estás anotado en este partido.");

    public static readonly Error OrganizerCannotLeave =
        Error.Validation("organizer_cannot_leave", "Sos el organizador del partido: no podés bajarte, tenés que cancelarlo.");

    public static readonly Error TooLateToLeave =
        Error.Conflict("too_late_to_leave", "Ya no podés bajarte de este partido. Hablá con el organizador.");

    public static readonly Error AlreadyPaid =
        Error.Conflict("already_paid", "Ya pagaste tu lugar. Para bajarte hay que pedir la devolución.");

    /// <summary>The exclusion constraint rejected the booking: someone else got that time first.</summary>
    public static readonly Error SlotTaken =
        Error.Conflict("slot_taken", "Ese horario ya está reservado. Elegí otro.");
}
