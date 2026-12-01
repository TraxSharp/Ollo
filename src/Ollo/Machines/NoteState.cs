namespace Ollo.Machines;

/// <summary>Where a meeting's Obsidian note is between the app and the Mac.</summary>
public enum NoteState
{
    /// <summary>A new version is written in the app, waiting for the Mac's sync job to copy it into the vault.</summary>
    Offered,

    /// <summary>The Mac has the offered version.</summary>
    Delivered,

    /// <summary>The meeting was discarded: the Mac's sync job removes its note from the vault.</summary>
    Withdrawn,

    /// <summary>The Mac removed the discarded meeting's note from the vault. Final.</summary>
    Gone,
}
