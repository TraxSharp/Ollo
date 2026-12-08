using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.FilingOffers.FilingOffers.Junctions;

public sealed class FilingOffersJunction : Junction<FilingOffersInput, IReadOnlyList<Models.FilingOffer>>
{
    public override Task<IReadOnlyList<Models.FilingOffer>> Run(FilingOffersInput input) => Task.FromResult<IReadOnlyList<Models.FilingOffer>>(ContractAnswers.Offers());
}
