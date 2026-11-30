namespace Ollo.Live;

/// <summary>One finished stretch of speech: seconds from when Record was pressed, who ("You" or "Call"), and the words.</summary>
public sealed record LiveLine(int Index, double Start, double End, string Speaker, string Text);
