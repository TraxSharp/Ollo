namespace Ollo.Machines;

public enum NoteTrigger
{
    /// <summary>The app (the export train): the meeting changed, so a new version of its note is written.</summary>
    Offer,

    /// <summary>Sync: the Mac copied the offered version into the vault.</summary>
    Fetched,

    /// <summary>The app (discarding the meeting): the note is to leave the vault.</summary>
    Withdraw,

    /// <summary>Sync: the Mac removed the withdrawn note from the vault.</summary>
    Removed,
}
