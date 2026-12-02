using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

/// <summary>Fires SetKeepLocal on the project. Problems: <c>BAD_KEY</c>, or the machine's code (no such project).</summary>
public class FireKeepLocal(IMachineInstances instances) : EffectJunction<SetKeepLocalCommand, ProjectAnswer>
{
    public override async Task<ProjectAnswer> Run(SetKeepLocalCommand input)
    {
        if (!ProjectNames.IsKey(input.Key))
            return new ProjectAnswer { Problem = "BAD_KEY" };
        var answer = await Advance
            .Fire<ProjectMachine>(
                instances,
                ProjectMachine.KeyFor(input.Key),
                nameof(ProjectTrigger.SetKeepLocal),
                Advance.Input(new KeepLocalInput { KeepLocal = input.KeepLocal }),
                CancellationToken
            )
            .ConfigureAwait(false);
        return ProjectAnswer.From(input.Key, answer);
    }
}
