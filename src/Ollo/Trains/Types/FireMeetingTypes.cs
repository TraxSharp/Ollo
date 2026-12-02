using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Types;

/// <summary>
/// Tidies your meeting types (<see cref="TypeRules"/>), keeps the key of each one you had and gives a new one its own,
/// starts the meeting types machine if it has never been set, and fires Set. Problems: <c>TOO_MANY_TYPES</c>, and
/// those of <see cref="TypeRules"/>.
/// </summary>
public class FireMeetingTypes(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SaveMeetingTypesCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SaveMeetingTypesCommand input)
    {
        if (input.Types.Count > MeetingTypesMachine.MostTypes)
            return MeetingAnswer.Refused("TOO_MANY_TYPES");
        var had = (await catalog.MeetingTypes(CancellationToken).ConfigureAwait(false)).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tidy = new List<MeetingType>(input.Types.Count);
        foreach (var t in input.Types)
        {
            var (type, problem) = TypeRules.Tidy(t, names);
            if (type is null)
                return MeetingAnswer.Refused(problem ?? "BAD_TYPE_NAME");
            tidy.Add(type);
        }

        // A key you had stays (once); any other is new, minted from the name and never a built-in one.
        var taken = MeetingTypes.BuiltIn.Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var kept = tidy.Select(t => had.Contains(t.Key) && taken.Add(t.Key)).ToList();
        var types = tidy.Select((t, i) => kept[i] ? t : t with { Key = TypeRules.NewKey(t.Name, taken) }).ToArray();

        await instances.Start<MeetingTypesMachine>(MeetingTypesMachine.Key, MeetingTypesMachine.ContextFor(), CancellationToken).ConfigureAwait(false);
        return await Advance
            .Fire<MeetingTypesMachine>(
                instances,
                MeetingTypesMachine.Key,
                nameof(MeetingTypesTrigger.Set),
                Advance.Input(new SetMeetingTypesInput { Types = types }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }
}
