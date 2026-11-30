using Ollo.Auth;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

public class StartProject(IMachineInstances instances) : EffectJunction<CreateProjectInput, ProjectAnswer>
{
    public override async Task<ProjectAnswer> Run(CreateProjectInput input)
    {
        if (ProjectNames.Tidy(input.Name) is not { } name)
            return new ProjectAnswer { Problem = "BAD_NAME" };
        var key = Guid.NewGuid().ToString("N");
        var started = await instances
            .Start<ProjectMachine>(ProjectMachine.KeyFor(key), ProjectMachine.ContextFor(key, name), CancellationToken)
            .ConfigureAwait(false);
        return new ProjectAnswer { Key = key, State = started.State };
    }
}
