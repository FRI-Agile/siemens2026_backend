using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;

namespace Tests.RecruitmentModule.Infrastructure;

/// <summary>Applications and their documents that satisfy the real schema.</summary>
internal static class ApplicationSeed
{
    public static Application Application(
        JobPost post, string firstName = "Martin", string lastName = "Kašuba", string email = "kasuba7@stud.uniza.sk") => new()
    {
        Id = Guid.CreateVersion7(),
        JobPostId = post.Id,
        FirstName = firstName,
        LastName = lastName,
        Email = email,
        PhoneNumber = "+421905123456",
    };

    public static ApplicationEvaluation Evaluation(
        Application application, short rating, Guid? by = null, string role = "HiringManager", string name = "Peter Horváth",
        string recommendation = EvaluationRecommendations.Continue, string comment = "Jasne vysvetlil svoje skúsenosti.") => new()
    {
        Id = Guid.CreateVersion7(),
        ApplicationId = application.Id,
        Rating = rating,
        Recommendation = recommendation,
        Comment = comment,
        CreatedBy = by ?? Guid.NewGuid(),
        CreatedByName = name,
        CreatedByRole = role,
    };

    public static ApplicationDocument Document(string type = ApplicationDocumentTypes.Cv) => new()
    {
        Id = Guid.CreateVersion7(),
        Type = type,
        FileId = Guid.CreateVersion7(),
    };
}
