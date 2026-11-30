using System.Text.Json.Nodes;

namespace Ollo.Trains.Ask;

/// <summary>What the model is told when you ask about your meetings, and the shape of its answer.</summary>
internal static class AskPrompt
{
    public const string System = """
        You answer questions about the user's own meetings, using only the meeting notes and transcript excerpts given.
        Each meeting is numbered, like [3]. The transcripts come from speech recognition, so expect misheard words.
        "You" is the user. Answer plainly and briefly in Markdown (a few sentences or a short list), and say when
        something was decided or said, by whom, and in which meeting. If the meetings do not answer the question, say
        so instead of guessing. sources: the numbers of the meetings your answer uses, most relevant first.
        """;

    public static readonly JsonObject Schema = JsonNode.Parse("""
        {
          "type": "object",
          "properties": {
            "answer": { "type": "string" },
            "sources": { "type": "array", "items": { "type": "integer" } }
          },
          "required": ["answer", "sources"]
        }
        """)?.AsObject() ?? throw new InvalidOperationException("The answer schema does not parse.");
}
