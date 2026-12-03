namespace Ollo.Context;

/// <summary>What a meeting can file out (<see cref="IFilesWork"/>): an action item, or a decision.</summary>
public static class WorkKinds
{
    public const string Action = "action";
    public const string Decision = "decision";

    public static bool IsKind(string? kind) => kind is Action or Decision;
}
