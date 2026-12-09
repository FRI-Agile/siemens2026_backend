using Kernel.Auth;
using Kernel.Exceptions;

namespace RecruitmentModule.Domain;

/// <summary>
/// The state machine of a candidate's status (<c>application.status</c>, roles-permissions.md §4): which moves exist and
/// which staff role may make each. The one place the hiring process's rules live; a feature asks it and never decides a
/// move itself.
/// </summary>
/// <remarks>
/// <c>nová žiadosť → predvýber → pohovor → ponuka → prijatý</c>, and <c>odmietnutý</c> from any state before
/// <c>prijatý</c>. The recruiter only screens: from <c>nová žiadosť</c> to <c>predvýber</c> or <c>odmietnutý</c>. Every
/// later move, rejection included, belongs to the hiring manager, who never sees <c>nová žiadosť</c>. An administrator
/// may make every move. <c>prijatý</c> and <c>odmietnutý</c> are final.
/// <para>
/// Outside the process, an administrator may also correct a wrongly recorded status (<see cref="Correct"/>): to any
/// other state, from any state, final ones included.
/// </para>
/// </remarks>
public static class ApplicationStatusMachine
{
    /// <summary>The roles that may make a move, in the order the acting role is chosen in.</summary>
    private static readonly IReadOnlyList<string> Screeners = [StaffRoles.Admin, StaffRoles.Recruiter];

    private static readonly IReadOnlyList<string> Deciders = [StaffRoles.Admin, StaffRoles.HiringManager];

    /// <summary>Every move that exists, and who may make it.</summary>
    public static IReadOnlyList<StatusTransition> Transitions { get; } =
    [
        new(ApplicationStatuses.New, ApplicationStatuses.Screening, Screeners),
        new(ApplicationStatuses.New, ApplicationStatuses.Rejected, Screeners),
        new(ApplicationStatuses.Screening, ApplicationStatuses.Interview, Deciders),
        new(ApplicationStatuses.Screening, ApplicationStatuses.Rejected, Deciders),
        new(ApplicationStatuses.Interview, ApplicationStatuses.Offer, Deciders),
        new(ApplicationStatuses.Interview, ApplicationStatuses.Rejected, Deciders),
        new(ApplicationStatuses.Offer, ApplicationStatuses.Hired, Deciders),
        new(ApplicationStatuses.Offer, ApplicationStatuses.Rejected, Deciders),
    ];

    /// <summary>Whether no move leaves <paramref name="status"/>: <c>prijatý</c> and <c>odmietnutý</c>.</summary>
    public static bool IsFinal(string status) => Transitions.All(t => t.From != status);

    /// <summary>The states a caller holding <paramref name="roles"/> may move a candidate in <paramref name="from"/> to.</summary>
    /// <param name="from">The candidate's status now.</param>
    /// <param name="roles">The roles the caller holds on the candidate's post (<see cref="StaffRoles"/>).</param>
    public static IReadOnlyList<string> AllowedTargets(string from, IReadOnlyCollection<string> roles) =>
        Transitions.Where(t => t.From == from && t.ActingRole(roles) is not null).Select(t => t.To).ToList();

    /// <summary>
    /// Checks the move <paramref name="from"/> → <paramref name="to"/> for a caller holding <paramref name="roles"/> and
    /// answers the role they make it in, which the status history records.
    /// </summary>
    /// <param name="from">The candidate's status now.</param>
    /// <param name="to">The status asked for.</param>
    /// <param name="roles">The roles the caller holds on the candidate's post (<see cref="StaffRoles"/>).</param>
    /// <returns>One of <see cref="StaffRoles"/>: <c>Admin</c> before the post's own role, when the caller holds both.</returns>
    /// <exception cref="ConflictException">No such move exists: a final state, a skipped step, a step back or no change.</exception>
    /// <exception cref="ForbiddenException">The move exists, but none of <paramref name="roles"/> may make it.</exception>
    public static string Move(string from, string to, IReadOnlyCollection<string> roles)
    {
        if (from == to)
            throw new ConflictException($"Kandidát už je v stave „{to}“.");
        if (IsFinal(from))
            throw new ConflictException($"Stav „{from}“ je konečný, kandidáta už nemožno presunúť.");

        StatusTransition transition = Transitions.SingleOrDefault(t => t.From == from && t.To == to)
            ?? throw new ConflictException($"Kandidáta nemožno presunúť zo stavu „{from}“ do stavu „{to}“.");

        return transition.ActingRole(roles)
            ?? throw new ForbiddenException(
                $"Presun zo stavu „{from}“ do stavu „{to}“ môže urobiť iba {Describe(transition.Roles)}.");
    }

    /// <summary>Whether a caller holding <paramref name="roles"/> may correct a status (<see cref="Correct"/>): an administrator.</summary>
    /// <param name="roles">The roles the caller holds on the candidate's post (<see cref="StaffRoles"/>).</param>
    public static bool MayCorrect(IReadOnlyCollection<string> roles) => roles.Contains(StaffRoles.Admin);

    /// <summary>
    /// Checks a correction of a wrongly recorded status, <paramref name="from"/> → <paramref name="to"/>: outside the
    /// process, so to any other state and from any state, final ones included, but by an administrator only.
    /// </summary>
    /// <param name="from">The candidate's status now.</param>
    /// <param name="to">The status it should have been.</param>
    /// <param name="roles">The roles the caller holds on the candidate's post (<see cref="StaffRoles"/>).</param>
    /// <returns><see cref="StaffRoles.Admin"/>, the role the status history records.</returns>
    /// <exception cref="ForbiddenException">The caller is not an administrator.</exception>
    /// <exception cref="ConflictException">The candidate already is in <paramref name="to"/>.</exception>
    public static string Correct(string from, string to, IReadOnlyCollection<string> roles)
    {
        if (!MayCorrect(roles))
            throw new ForbiddenException("Stav kandidáta môže opraviť iba administrátor.");
        if (from == to)
            throw new ConflictException($"Kandidát už je v stave „{to}“.");
        return StaffRoles.Admin;
    }

    private static string Describe(IReadOnlyList<string> roles) =>
        roles.Contains(StaffRoles.Recruiter) ? "náborový pracovník alebo administrátor" : "prijímajúci manažér alebo administrátor";
}

/// <summary>One move of the <see cref="ApplicationStatusMachine"/>.</summary>
/// <param name="From">The status the candidate is in.</param>
/// <param name="To">The status the move takes them to.</param>
/// <param name="Roles">Who may make the move (<see cref="StaffRoles"/>), in the order the acting role is chosen in.</param>
public sealed record StatusTransition(string From, string To, IReadOnlyList<string> Roles)
{
    /// <summary>The first of <see cref="Roles"/> the caller holds; <c>null</c> when they hold none.</summary>
    /// <param name="callerRoles">The roles the caller holds on the candidate's post.</param>
    public string? ActingRole(IReadOnlyCollection<string> callerRoles) => Roles.FirstOrDefault(callerRoles.Contains);
}
