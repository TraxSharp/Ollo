namespace Ollo.Context;

/// <summary>A source that can take an answer to one of its questions (<see cref="ContextFacet.Question"/>) back.</summary>
public interface IAnswersQuestions
{
    /// <summary>
    /// Sends the answers, one per part of the question (<see cref="ContextQuestion.Answers"/>), as the person signed in
    /// to it.
    /// </summary>
    Task Answer(ContextQuestion question, IReadOnlyList<ContextAnswer> answers, CancellationToken ct);
}
