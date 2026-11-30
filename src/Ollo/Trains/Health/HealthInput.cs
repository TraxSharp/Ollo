using Trax.Effect.Models.Manifest;

namespace Ollo.Trains.Health;

/// <summary>Nothing: the health train looks at everything it moves. A schedule's input, so it is manifest properties.</summary>
public sealed record HealthInput : IManifestProperties;
