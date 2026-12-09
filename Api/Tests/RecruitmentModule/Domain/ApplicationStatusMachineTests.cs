using Kernel.Auth;
using Kernel.Exceptions;
using RecruitmentModule.Domain;

namespace Tests.RecruitmentModule.Domain;

/// <summary>
/// The hiring process's moves (roles-permissions.md §4): the recruiter only screens a new candidate, the hiring manager
/// makes every later move, an administrator any move; no move skips a state, goes back or leaves a final one.
/// </summary>
public class ApplicationStatusMachineTests
{
    private const string New = ApplicationStatuses.New;
    private const string Screening = ApplicationStatuses.Screening;
    private const string Interview = ApplicationStatuses.Interview;
    private const string Offer = ApplicationStatuses.Offer;
    private const string Hired = ApplicationStatuses.Hired;
    private const string Rejected = ApplicationStatuses.Rejected;

    private const string Admin = StaffRoles.Admin;
    private const string Manager = StaffRoles.HiringManager;
    private const string Recruiter = StaffRoles.Recruiter;

    public static TheoryData<string, string, string> AllowedMoves => new()
    {
        // from, to, the role that may make it (besides Admin)
        { New, Screening, Recruiter },
        { New, Rejected, Recruiter },
        { Screening, Interview, Manager },
        { Screening, Rejected, Manager },
        { Interview, Offer, Manager },
        { Interview, Rejected, Manager },
        { Offer, Hired, Manager },
        { Offer, Rejected, Manager },
    };

    [Theory]
    [MemberData(nameof(AllowedMoves))]
    public void Each_move_belongs_to_one_role_and_the_administrator(string from, string to, string role)
    {
        string other = role == Recruiter ? Manager : Recruiter;

        Assert.Equal(role, ApplicationStatusMachine.Move(from, to, [role]));
        Assert.Equal(Admin, ApplicationStatusMachine.Move(from, to, [Admin]));
        Assert.Throws<ForbiddenException>(() => ApplicationStatusMachine.Move(from, to, [other]));
        Assert.Throws<ForbiddenException>(() => ApplicationStatusMachine.Move(from, to, []));
    }

    [Fact]
    public void A_recruiter_cannot_move_a_screened_candidate_on()
    {
        // The case the wireframe got wrong: predvýber → pohovor is the hiring manager's.
        ForbiddenException e = Assert.Throws<ForbiddenException>(
            () => ApplicationStatusMachine.Move(Screening, Interview, [Recruiter]));

        Assert.Contains("prijímajúci manažér", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_administrator_moves_as_admin_even_when_also_the_posts_recruiter() =>
        Assert.Equal(Admin, ApplicationStatusMachine.Move(New, Screening, [Recruiter, Admin]));

    [Theory]
    [InlineData(New, Interview)] // skips predvýber
    [InlineData(Screening, Offer)] // skips pohovor
    [InlineData(Interview, Screening)] // back
    [InlineData(Offer, New)] // back
    [InlineData(Hired, Rejected)] // a hired candidate is not rejected
    [InlineData(Rejected, Screening)] // final
    [InlineData(Interview, Interview)] // no change
    public void A_move_that_does_not_exist_is_a_conflict_for_anyone(string from, string to) =>
        Assert.Throws<ConflictException>(() => ApplicationStatusMachine.Move(from, to, [Admin, Manager, Recruiter]));

    [Theory]
    [InlineData(Hired, true)]
    [InlineData(Rejected, true)]
    [InlineData(New, false)]
    [InlineData(Offer, false)]
    public void Hired_and_rejected_are_final(string status, bool final) =>
        Assert.Equal(final, ApplicationStatusMachine.IsFinal(status));

    [Fact]
    public void Allowed_targets_follow_the_role()
    {
        Assert.Equal([Screening, Rejected], ApplicationStatusMachine.AllowedTargets(New, [Recruiter]));
        Assert.Empty(ApplicationStatusMachine.AllowedTargets(New, [Manager]));
        Assert.Empty(ApplicationStatusMachine.AllowedTargets(Screening, [Recruiter]));
        Assert.Equal([Interview, Rejected], ApplicationStatusMachine.AllowedTargets(Screening, [Manager]));
        Assert.Equal([Hired, Rejected], ApplicationStatusMachine.AllowedTargets(Offer, [Admin]));
        Assert.Empty(ApplicationStatusMachine.AllowedTargets(Hired, [Admin]));
    }

    [Theory]
    [InlineData(Screening, Interview)] // a move the process has
    [InlineData(Interview, Screening)] // back
    [InlineData(New, Offer)] // a skipped step
    [InlineData(Rejected, Interview)] // out of a final state
    [InlineData(Hired, New)]
    public void An_administrator_corrects_to_any_other_state(string from, string to) =>
        Assert.Equal(Admin, ApplicationStatusMachine.Correct(from, to, [Admin]));

    [Theory]
    [InlineData(Recruiter)]
    [InlineData(Manager)]
    public void Only_an_administrator_corrects(string role)
    {
        ForbiddenException e = Assert.Throws<ForbiddenException>(
            () => ApplicationStatusMachine.Correct(Interview, Screening, [role]));

        Assert.Contains("administrátor", e.Message, StringComparison.Ordinal);
        Assert.Throws<ForbiddenException>(() => ApplicationStatusMachine.Correct(Interview, Screening, [Recruiter, Manager]));
    }

    [Fact]
    public void A_correction_to_the_same_state_is_a_conflict() =>
        Assert.Throws<ConflictException>(() => ApplicationStatusMachine.Correct(Offer, Offer, [Admin]));

    [Fact]
    public void Only_an_administrator_may_correct()
    {
        Assert.True(ApplicationStatusMachine.MayCorrect([Admin]));
        Assert.True(ApplicationStatusMachine.MayCorrect([Recruiter, Admin]));
        Assert.False(ApplicationStatusMachine.MayCorrect([Recruiter, Manager]));
        Assert.False(ApplicationStatusMachine.MayCorrect([]));
    }
}
