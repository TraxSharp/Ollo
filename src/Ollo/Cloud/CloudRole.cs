namespace Ollo.Cloud;

/// <summary>Which of the provider's models a request is for.</summary>
public enum CloudRole
{
    /// <summary>Summaries, Ask, the live "so far" and catch-ups: <see cref="CloudSetup.Model"/>.</summary>
    Chat,

    /// <summary>The typed questions (checks, the live agenda): <see cref="CloudSetup.DecisionModel"/>, small and cheap.</summary>
    Decision,
}
