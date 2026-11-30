using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

internal static class ProjectNames
{
    /// <summary>The trimmed name, or null when it is empty, too long or holds a control character.</summary>
    public static string? Tidy(string name)
    {
        var n = name.Trim();
        return n.Length is 0 or > ProjectMachine.NameLength || n.Any(char.IsControl) ? null : n;
    }

    /// <summary>Keys are minted here (32 hex digits), so anything else names no project.</summary>
    public static bool IsKey(string key) => key.Length == 32 && key.All(char.IsAsciiHexDigitLower);
}
