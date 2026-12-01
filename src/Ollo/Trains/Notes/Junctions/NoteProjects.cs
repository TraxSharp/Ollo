using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>The project a note names, for an edit or an import.</summary>
internal static class NoteProjects
{
    /// <summary>The project named in the note: an existing one by name (any case), or a new one.</summary>
    public static async Task<string?> Find(IMachineInstances instances, string? name, TimelineView view, CancellationToken ct)
    {
        var tidy = name is null ? null : ProjectNames.Tidy(name);
        if (tidy is null)
            return null;
        var existing = view.Projects.FirstOrDefault(p => string.Equals(p.Name, tidy, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing.Key;
        var key = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        await instances
            .Start<ProjectMachine>(ProjectMachine.KeyFor(key), ProjectMachine.ContextFor(key, tidy), ct)
            .ConfigureAwait(false);
        return key;
    }
}
