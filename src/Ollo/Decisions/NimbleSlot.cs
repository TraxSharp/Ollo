using Trax.Effect.Decisions.SystemOne;

namespace Ollo.Decisions;

/// <summary>The one System One decider, or none when no decision model is configured (a singleton either way).</summary>
public sealed record NimbleSlot(SystemOneDecider? Decider);
