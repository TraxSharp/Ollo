namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// A decision chat model (<c>Ollo:DecisionChatModel</c>): the live checks go to it by name instead of the chat model,
/// and, since it stays loaded beside the chat model, they go on while a summary holds the chat model.
/// </summary>
[TestFixture]
public class DecisionChatModelTests
{
    private const string Small = "small-decisions-1";

    private LiveHost? _host;

    private LiveHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [TearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }

    [Test]
    public async Task TheLiveChecks_GoToTheDecisionChatModel()
    {
        _host = new LiveHost(decisionModel: false, decisionChatModel: Small);
        await Host.Health().ConfigureAwait(false);
        var (id, session) = await Host.Record().ConfigureAwait(false);

        LiveHost.Say(session, 0, ("Call", "Hello."), ("You", "Hi."), ("Call", "Let's go."));
        await Host.Until(id, _ => !Host.Model.ChatDecisions.IsEmpty).ConfigureAwait(false);

        Assert.That(Models(), Is.Not.Empty.And.All.EqualTo(Small));
    }

    [TestCase(Small, TestName = "A decision chat model is asked not to think first")]
    [TestCase(null, TestName = "The chat model is asked not to think first for decisions")]
    public async Task DecisionsAreAskedWithoutThinking(string? decisionChatModel)
    {
        _host = new LiveHost(decisionModel: false, decisionChatModel: decisionChatModel);
        await Host.Health().ConfigureAwait(false);
        var (id, session) = await Host.Record().ConfigureAwait(false);

        LiveHost.Say(session, 0, ("Call", "Hello."), ("You", "Hi."), ("Call", "Let's go."));
        await Host.Until(id, _ => !Host.Model.ChatDecisions.IsEmpty).ConfigureAwait(false);

        Assert.That(Host.Model.ChatDecisionRequests.Select(r => r["reasoning_effort"]?.GetValue<string>()), Is.Not.Empty.And.All.EqualTo("none"));
        var schema = Host.Model.ChatDecisionRequests.First()["response_format"]?["json_schema"]?["schema"];
        Assert.That(schema?["additionalProperties"]?.GetValue<bool>(), Is.False, "nothing but the answers");
        Assert.That(schema?["properties"]?.AsObject().Select(p => p.Value?["additionalProperties"]?.GetValue<bool>()), Is.All.False, "no free text beside an answer");
    }

    private IEnumerable<string?> Models() => Host.Model.ChatDecisionRequests.Select(r => r["model"]?.GetValue<string>());

    [TestCase(true, TestName = "While a summary holds the chat model, the live checks go on with a decision chat model")]
    [TestCase(false, TestName = "While a summary holds the chat model, the live checks wait without a decision chat model")]
    public async Task WhileASummaryHoldsTheChatModel(bool beside)
    {
        _host = new LiveHost(decisionModel: false, decisionChatModel: beside ? Small : null);
        var held = await Host.SummaryRunning("held").ConfigureAwait(false);
        try
        {
            var (id, session) = await Host.Record().ConfigureAwait(false);

            LiveHost.Say(session, 0, ("Call", "Hello."), ("You", "Hi."), ("Call", "Let's go."));
            if (beside)
            {
                await Host.Until(id, _ => !Host.Model.ChatDecisions.IsEmpty).ConfigureAwait(false);
                Assert.That(Models(), Is.Not.Empty.And.All.EqualTo(Small));
            }
            else
            {
                await Task.Delay(TimeSpan.FromSeconds(3), TimeProvider.System).ConfigureAwait(false);
                Assert.That(Host.Model.ChatDecisions, Is.Empty, "asking would swap the summary's model out");
            }
        }
        finally
        {
            held.SetResult();
        }
    }
}
