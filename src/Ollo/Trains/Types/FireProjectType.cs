using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Types;

/// <summary>
/// Checks the type exists and fires SetType on the project (refused by the machine while it is archived). Problems:
/// <c>BAD_KEY</c>, <c>NO_TYPE</c>, or the machine's code.
/// </summary>
public class FireProjectType(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SetProjectTypeCommand, ProjectAnswer>
{
    public override async Task<ProjectAnswer> Run(SetProjectTypeCommand input)
    {
        if (!ProjectNames.IsKey(input.Key))
            return new ProjectAnswer { Problem = "BAD_KEY" };
        var type = Edits.Tidy(input.Type);
        // General is the default: kept as none, so the project follows General if it ever changes.
        if (string.Equals(type, MeetingTypes.GeneralKey, StringComparison.Ordinal))
            type = null;
        if (type is not null && MeetingTypes.Find(type, await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false)) is null)
            return new ProjectAnswer { Key = input.Key, Problem = "NO_TYPE" };
        var answer = await Advance
            .Fire<ProjectMachine>(
                instances,
                ProjectMachine.KeyFor(input.Key),
                nameof(ProjectTrigger.SetType),
                Advance.Input(new SetTypeInput { Type = type }),
                CancellationToken
            )
            .ConfigureAwait(false);
        return ProjectAnswer.From(input.Key, answer);
    }
}
