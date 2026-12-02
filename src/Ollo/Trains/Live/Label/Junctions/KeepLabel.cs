using Trax.Core.Junction;

namespace Ollo.Trains.Live.Label.Junctions;

/// <summary>Nothing to do: the run's saved input is the label.</summary>
public class KeepLabel : Junction<LiveItemLabel, LiveItemLabel>
{
    public override Task<LiveItemLabel> Run(LiveItemLabel input) => Task.FromResult(input);
}
