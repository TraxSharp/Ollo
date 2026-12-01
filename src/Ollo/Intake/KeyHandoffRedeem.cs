namespace Ollo.Intake;

/// <summary>What the page sends to <c>POST /key-handoff/redeem</c>: the code from the address's <c>#handoff=</c>.</summary>
public sealed record KeyHandoffRedeem
{
    public string? Code { get; init; }
}
