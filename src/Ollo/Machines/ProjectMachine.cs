using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// A project meetings can be filed under.
/// <code>
/// Active ⇄ Archived    (Rename and SetType while Active; SetKeepLocal in either)
/// </code>
/// An archived project keeps its meetings but takes no new ones (<c>editMeeting</c> refuses it).
/// </summary>
public sealed class ProjectMachine : Machine<ProjectState, ProjectTrigger>
{
    public const string MachineId = "project";
    public const int NameLength = 60;

    public static MachineKey KeyFor(string key) => MachineKey.Of(key);

    public static JsonObject ContextFor(string key, string name) => new() { ["key"] = key, ["name"] = name };

    protected override void Configure(IMachineBuilder<ProjectState, ProjectTrigger> m)
    {
        m.Id(MachineId).Version(1).SystemOwned().StartsAt(ProjectState.Active, () => ContextFor("none", "none"));

        m.In(ProjectState.Active)
            .Context<ProjectContext>()
            .On(ProjectTrigger.Rename)
            .WithInput<RenameProjectInput>()
            .When(Input((RenameProjectInput i) => i.Name).NonEmpty())
            .Because("A project needs a name.")
            .Reduce(SetAll(Set((ProjectContext c) => c.Name).FromInput((RenameProjectInput i) => i.Name)))
            .To(ProjectState.Active)
            .On(ProjectTrigger.SetType)
            .WithInput<SetTypeInput>()
            .Reduce(SetAll(Set((ProjectContext c) => c.MeetingType).FromInput((SetTypeInput i) => i.Type)))
            .To(ProjectState.Active)
            .On(ProjectTrigger.SetKeepLocal)
            .WithInput<KeepLocalInput>()
            .Reduce(SetAll(Set((ProjectContext c) => c.KeepLocal).FromInput((KeepLocalInput i) => i.KeepLocal)))
            .To(ProjectState.Active)
            .On(ProjectTrigger.Archive)
            .To(ProjectState.Archived);

        // An archived project's meetings can still be summarized again, so whether they stay local can change too.
        m.In(ProjectState.Archived)
            .Context<ProjectContext>()
            .On(ProjectTrigger.SetKeepLocal)
            .WithInput<KeepLocalInput>()
            .Reduce(SetAll(Set((ProjectContext c) => c.KeepLocal).FromInput((KeepLocalInput i) => i.KeepLocal)))
            .To(ProjectState.Archived)
            .On(ProjectTrigger.Restore)
            .To(ProjectState.Active);
    }
}
