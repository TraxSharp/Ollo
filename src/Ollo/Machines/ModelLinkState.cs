namespace Ollo.Machines;

/// <summary>Whether the model server is there to summarize with.</summary>
public enum ModelLinkState
{
    /// <summary>Not checked yet since the app started.</summary>
    Unknown,

    /// <summary>The model server answers and lists the model.</summary>
    Available,

    /// <summary>A summary holds the model.</summary>
    Busy,

    /// <summary>The model server is not answering, or the model is not loaded. Summaries wait.</summary>
    Unavailable,
}
