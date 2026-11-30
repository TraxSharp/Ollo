namespace Ollo.Machines;

public enum NoteTrigger
{
    /// <summary>The app (the export train): the meeting changed, so a new version of its note is written.</summary>
    Offer,

    /// <summary>Sync: the Mac copied the offered version into the vault.</summary>
    Fetched,
}
