namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>When a promo code, flash sale, combo or service offer runs, in UAE time.</summary>
internal static class CampaignDates
{
    /// <summary>
    /// Staff pick a last day, not a time: the offer runs until that day is over. An end that has a
    /// time of its own is kept.
    /// </summary>
    public static DateTime LastMoment(DateTime end) =>
        end.TimeOfDay == TimeSpan.Zero ? end.AddDays(1).AddSeconds(-1) : end;

    /// <summary>The first and the last day may be the same day.</summary>
    public static void Validate(DateTime start, DateTime end)
    {
        if (LastMoment(end) <= start)
            throw new InvalidOperationException("The end date cannot be before the start date.");
    }
}
