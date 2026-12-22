using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

internal sealed class ClubService(
    ClubsDbContext db,
    ClubAccess access,
    IUserRoleAssigner roles,
    IUserContacts contacts,
    TimeProvider clock)
{
    /// <summary>
    /// Any logged-in user can register a club: it starts Pending and the creator becomes its
    /// club_admin. The new role appears in the next access token (call /api/auth/refresh).
    /// </summary>
    public async Task<Result<ClubResponse>> CreateAsync(Guid userId, ClubRequest request, CancellationToken ct)
    {
        var club = new Club
        {
            OwnerUserId = userId,
            Name = string.Empty,
            Address = string.Empty,
            Area = string.Empty,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        var invalid = Apply(club, request);
        if (invalid is not null)
        {
            return invalid;
        }

        // Grant the role first: if saving the club then fails, an unused role is harmless.
        await roles.EnsureRoleAsync(userId, RoleNames.ClubAdmin, ct);
        db.Clubs.Add(club);
        await db.SaveChangesAsync(ct);
        return ToResponse(club);
    }

    public async Task<IReadOnlyList<ClubResponse>> ListMineAsync(Guid userId, CancellationToken ct)
        => (await db.Clubs
                .AsNoTracking()
                .Where(c => c.OwnerUserId == userId && c.ArchivedAt == null)
                .OrderBy(c => c.Name)
                .ToListAsync(ct))
            .Select(ToResponse)
            .ToList();

    public async Task<Result<ClubResponse>> GetAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        return club.IsSuccess ? ToResponse(club.Value) : club.Error;
    }

    public async Task<Result<ClubResponse>> UpdateAsync(Guid clubId, Guid userId, ClubRequest request, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        var invalid = Apply(club.Value, request);
        if (invalid is not null)
        {
            return invalid;
        }

        // Fixing a rejected club sends it back to the review queue.
        if (club.Value.Status == ClubStatus.Rejected)
        {
            club.Value.Status = ClubStatus.Pending;
        }

        await db.SaveChangesAsync(ct);
        return ToResponse(club.Value);
    }

    /// <summary>Soft delete: archives the club and its courts, and revokes the ICS link.</summary>
    public async Task<Result> ArchiveAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        // TODO (Bookings step): refuse, or cancel and refund, when the club has future bookings.
        var now = clock.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        club.Value.ArchivedAt = now;
        club.Value.CalendarFeedTokenHash = null;
        await db.Courts
            .Where(c => c.ClubId == clubId && c.ArchivedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ArchivedAt, (DateTime?)now), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Result.Success();
    }

    // ---- platform_admin ----

    /// <summary>The admin review list (oldest first, so the queue is fair), with the owner's contact.</summary>
    public async Task<IReadOnlyList<AdminClubResponse>> ListForReviewAsync(ClubStatus? status, CancellationToken ct)
    {
        var clubs = await db.Clubs
            .AsNoTracking()
            .Where(c => c.ArchivedAt == null && (status == null || c.Status == status))
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { Club = c, CourtCount = c.Courts.Count(court => court.ArchivedAt == null) })
            .ToListAsync(ct);

        var owners = await contacts.GetContactsAsync(clubs.Select(c => c.Club.OwnerUserId).Distinct().ToList(), ct);
        return clubs
            .Select(c =>
            {
                var owner = owners.GetValueOrDefault(c.Club.OwnerUserId);
                return new AdminClubResponse(ToResponse(c.Club), owner?.Name ?? "(usuario borrado)", owner?.Email, owner?.Phone, c.CourtCount);
            })
            .ToList();
    }

    /// <summary>
    /// A platform_admin approves (Verified: players can see it), rejects (with a reason the owner reads) or puts it
    /// back to Pending.
    /// </summary>
    public async Task<Result<ClubResponse>> SetStatusAsync(Guid clubId, ClubStatusRequest request, CancellationToken ct)
    {
        if (request.Status is not { } status)
        {
            return ClubErrors.InvalidStatus;
        }

        var reason = request.Reason?.Trim();
        if (status == ClubStatus.Rejected && reason is not { Length: >= 5 and <= 500 })
        {
            return ClubErrors.RejectionReasonRequired;
        }

        var club = await db.Clubs.SingleOrDefaultAsync(c => c.Id == clubId && c.ArchivedAt == null, ct);
        if (club is null)
        {
            return ClubErrors.ClubNotFound;
        }

        club.Status = status;
        club.RejectionReason = status == ClubStatus.Rejected ? reason : null;
        club.ReviewedAt = status == ClubStatus.Pending ? club.ReviewedAt : clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return ToResponse(club);
    }

    /// <summary>
    /// Development only (the endpoint isn't mapped elsewhere): the owner approves their own club, so local testing
    /// doesn't need an admin.
    /// </summary>
    public async Task<Result<ClubResponse>> ApproveInDevelopmentAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        club.Value.Status = ClubStatus.Verified;
        club.Value.RejectionReason = null;
        club.Value.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return ToResponse(club.Value);
    }

    /// <summary>Validates the request and copies it onto the club. Returns the first problem, or null.</summary>
    private static Error? Apply(Club club, ClubRequest request)
    {
        var name = request.Name?.Trim();
        var address = request.Address?.Trim();
        var area = request.Area?.Trim();

        if (name is null || name.Length is < 2 or > 120) return ClubErrors.InvalidClubName;
        if (address is null || address.Length is < 5 or > 200) return ClubErrors.InvalidAddress;
        if (area is null || area.Length is < 2 or > 80) return ClubErrors.InvalidArea;
        if (request.DepositPercentage is not { } deposit || deposit is < 0 or > 100 || decimal.Round(deposit, 2) != deposit)
            return ClubErrors.InvalidDeposit;
        if (request.CancellationNoticeHours is not { } hours || hours is < 0 or > 720)
            return ClubErrors.InvalidCancellationNotice;

        club.Name = name;
        club.Address = address;
        club.Area = area;
        club.DepositPercentage = deposit;
        club.CancellationNoticeHours = hours;
        if (request.RequiresOnlinePayment is { } requiresOnline) club.RequiresOnlinePayment = requiresOnline;
        return null;
    }

    private static ClubResponse ToResponse(Club club) => new(
        club.Id,
        club.Name,
        club.Address,
        club.Area,
        club.Status,
        club.MpAccountConnected,
        club.DepositPercentage,
        club.CancellationNoticeHours,
        club.RequiresOnlinePayment,
        club.CalendarFeedTokenHash is not null,
        club.CreatedAt,
        club.Status == ClubStatus.Rejected ? club.RejectionReason : null,
        club.ReviewedAt);
}
