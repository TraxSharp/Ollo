using Ollo.Auth;
using Ollo.Catalog;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public interface ITimelineTrain : IServiceTrain<TimelineInput, TimelineView>;
