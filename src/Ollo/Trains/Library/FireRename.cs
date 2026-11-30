using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class FireRename(IMachineInstances instances) : EffectJunction<RenameProjectCommand, ProjectAnswer>
{
    public override async Task<ProjectAnswer> Run(RenameProjectCommand input)
    {
        if (!ProjectNames.IsKey(input.Key))
            return new ProjectAnswer { Problem = "BAD_KEY" };
        if (ProjectNames.Tidy(input.Name) is not { } name)
            return new ProjectAnswer { Key = input.Key, Problem = "BAD_NAME" };
        var answer = await Advance
            .Fire<ProjectMachine>(
                instances,
                ProjectMachine.KeyFor(input.Key),
                nameof(ProjectTrigger.Rename),
                Advance.Input(new RenameProjectInput { Name = name }),
                CancellationToken
            )
            .ConfigureAwait(false);
        return ProjectAnswer.From(input.Key, answer);
    }
}
