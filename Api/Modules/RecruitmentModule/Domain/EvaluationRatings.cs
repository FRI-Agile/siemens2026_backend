namespace RecruitmentModule.Domain;

/// <summary>How a candidate's evaluations add up to the average every view of the candidate shows.</summary>
public static class EvaluationRatings
{
    /// <summary>
    /// The average of the marks, <paramref name="average"/>, rounded to one decimal place, a half away from zero as a
    /// person rounds (4.25 is 4.3, not the banker's 4.2); <c>null</c> when the candidate has no evaluation yet.
    /// </summary>
    /// <param name="average">The unrounded average of the marks, or <c>null</c> when there are none.</param>
    public static decimal? RoundAverage(decimal? average) =>
        average is { } value ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : null;
}
