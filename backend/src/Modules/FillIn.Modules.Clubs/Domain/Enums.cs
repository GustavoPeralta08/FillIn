namespace FillIn.Modules.Clubs.Domain;

/// <summary>Pending: waiting for a FillIn admin. Verified: visible to players. Rejected: needs changes (see the reason).</summary>
public enum ClubStatus { Pending, Verified, Rejected }

public enum ExternalCalendarType { Ics, Google }
