using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class FireProjectArchive(IMachineInstances instances) : EffectJunction<ArchiveProjectInput, ProjectAnswer>
{
    public override async Task<ProjectAnswer> Run(ArchiveProjectInput input)
    {
        if (!ProjectNames.IsKey(input.Key))
            return new ProjectAnswer { Problem = "BAD_KEY" };
        var answer = await Advance
            .Fire<ProjectMachine>(
                instances,
                ProjectMachine.KeyFor(input.Key),
                input.Archived ? nameof(ProjectTrigger.Archive) : nameof(ProjectTrigger.Restore),
                input: null,
                CancellationToken
            )
            .ConfigureAwait(false);
        return ProjectAnswer.From(input.Key, answer);
    }
}
