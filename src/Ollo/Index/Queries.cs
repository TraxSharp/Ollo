namespace Ollo.Index;

/// <summary>
/// Qwen3-Embedding reads a search query with an instruction in front of it, and a document without one; the vectors
/// come out comparable only that way.
/// </summary>
public static class Queries
{
    public static string ForMeetings(string question) =>
        $"Instruct: Given a question about past meetings, find the passages of meeting notes and transcripts that answer it\nQuery: {question}";

    public static string ForFollowUp(string task) =>
        $"Instruct: Given an action item from an earlier meeting, find where this meeting talks about it\nQuery: {task}";

    public static string ForRecall(string lines) =>
        $"Instruct: Given what is being said in a meeting now, find the earlier decision or action item it refers to\nQuery: {lines}";

    public static string ForDecision(string decision) =>
        $"Instruct: Given a decision made in a meeting, find earlier decisions about the same thing\nQuery: {decision}";
}
