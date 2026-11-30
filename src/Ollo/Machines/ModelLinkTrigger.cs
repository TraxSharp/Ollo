namespace Ollo.Machines;

/// <summary>Moves on the model link, all made by the health train or a summary, as the system.</summary>
public enum ModelLinkTrigger
{
    /// <summary>The model server listed the model.</summary>
    Seen,

    /// <summary>The model server did not answer, or did not list the model.</summary>
    Missing,

    /// <summary>A summary starts using the model.</summary>
    Claim,

    /// <summary>No summary is using the model any more.</summary>
    Release,
}
