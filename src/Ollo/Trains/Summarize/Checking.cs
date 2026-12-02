using Ollo.Cloud;

namespace Ollo.Trains.Summarize;

/// <summary>
/// Runs one check of the notes. The checks add to the notes and never decide whether there are notes, so a model that
/// fails (down, swapped out too long, answering nonsense) skips that check, named once in the summary.
/// </summary>
internal static class Checking
{
    public static async Task<T?> Try<T>(Review review, string what, ILogger log, Func<Task<T>> check)
        where T : class
    {
        try
        {
            using var route = RouteScope.Use(review.Route);
            return await check().ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "Could not check {What} for meeting {Sha}", what, review.Sha256[..8]);
            if (!review.Skipped.Contains(what))
                review.Skipped.Add(what);
            return null;
        }
    }
}
