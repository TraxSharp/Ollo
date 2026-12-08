using System.Security.Cryptography;
using HotChocolate.Language;
using Ollo.Tests.ContextServers.Contract;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The context server protocol's version 2 as Ollo publishes it (docs/ollo-context.graphql): a file any GraphQL server
/// can read, and the one the tests' contract fake was generated from. That Ollo's own documents fit it is checked where
/// its client is generated (<c>trax client --schema … --check</c>, in ops/test/host-tests.sh).
/// </summary>
[TestFixture]
public class ContextSchemaTests
{
    private static string Published => Path.Combine(AppContext.BaseDirectory, "contracts", "ollo-context.graphql");

    [Test]
    public void ThePublishedSchema_ParsesAsGraphQL_WithEveryRootField()
    {
        var document = Utf8GraphQLParser.Parse(File.ReadAllText(Published));

        var roots = document.Definitions.OfType<ObjectTypeDefinitionNode>()
            .Where(t => t.Name.Value is "Query" or "Mutation" or "Subscription")
            .SelectMany(t => t.Fields.Select(f => $"{t.Name.Value}.{f.Name.Value}"))
            .Order(StringComparer.Ordinal);
        Assert.That(roots, Is.EqualTo(new[]
        {
            "Mutation.answer", "Mutation.contribute", "Mutation.file", "Mutation.joinSession", "Mutation.leaveSession",
            "Query.brief", "Query.filingOffers", "Query.item", "Query.me", "Query.repositories", "Query.server", "Query.session",
            "Subscription.sessionChanged",
        }));
    }

    [Test]
    public void TheContractFake_WasGeneratedFromThePublishedSchema()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Published)));

        Assert.That(hash, Is.EqualTo(OlloContextContract.SchemaSha256),
            "docs/ollo-context.graphql changed: regenerate tests/Ollo.Tests/ContextServers/Contract (docs/development.md)");
    }
}
