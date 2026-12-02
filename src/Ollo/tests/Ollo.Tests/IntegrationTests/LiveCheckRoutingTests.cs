using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Trains.Live.Owner;
using Ollo.Trains.Live.Questions;
using Ollo.Trains.Live.Recall;
using Ollo.Trains.Live.Sections;
using Ollo.Trains.Live.Tag;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Tests.IntegrationTests;

/// <summary>Each live question's train, run with the fake decision model's answer just at and just under its bar.</summary>
[TestFixture]
public class LiveCheckRoutingTests
{
    private LiveHost? _host;

    [OneTimeSetUp]
    public void Start() => _host = new LiveHost();

    [OneTimeTearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
    }

    private LiveHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [TestCase("Answered", 0.7, "Answered", TestName = "An answered question at 0.7 is answered")]
    [TestCase("Answered", 0.69, "StillOpen", TestName = "An answered question under 0.7 stays open")]
    [TestCase("Dropped", 0.8, "Dropped", TestName = "A dropped question at 0.8 is dropped")]
    [TestCase("Dropped", 0.79, "StillOpen", TestName = "A dropped question under 0.8 stays open")]
    [TestCase("StillOpen", 0.2, "StillOpen", TestName = "A question still open stays open, however unsure")]
    public async Task FollowQuestion_Routes(string choice, double confidence, string expected)
    {
        Host.Model.DecideWith = (_, _, _) => Pick(choice, confidence);

        var answer = await Run<IFollowQuestionTrain, OpenQuestion, QuestionFollowUp>(new OpenQuestion { Raised = "What's the budget?", NewestLines = "Fifty." }).ConfigureAwait(false);

        Assert.That(answer.Fate, Is.EqualTo(expected));
    }

    [TestCase("You", 0.7, "You", TestName = "You took it on at 0.7")]
    [TestCase("You", 0.69, "Unclear", TestName = "You under 0.7 is unclear")]
    [TestCase("SomeoneElse", 0.6, "SomeoneElse", TestName = "Someone else took it on at 0.6")]
    [TestCase("SomeoneElse", 0.59, "Unclear", TestName = "Someone else under 0.6 is unclear")]
    [TestCase("Unclear", 0.9, "Unclear", TestName = "Unclear is unclear")]
    public async Task FindOwner_Routes(string choice, double confidence, string expected)
    {
        Host.Model.DecideWith = (_, _, _) => Pick(choice, confidence);

        var owner = await Run<IFindOwnerTrain, TakenOn, TaskOwner>(new TakenOn { Before = "", Lines = "You: I'll do it." }).ConfigureAwait(false);

        Assert.That(owner.Owner, Is.EqualTo(expected));
    }

    [TestCase(0.7, true, TestName = "A section matches at 0.7")]
    [TestCase(0.69, false, TestName = "A section doesn't match under 0.7")]
    public async Task MatchSection_Routes(double p, bool expected)
    {
        Host.Model.DecideWith = (_, _, _) => Yes(p);

        var match = await Run<IMatchSectionTrain, SectionWindow, SectionMatch>(
            new SectionWindow { Section = "Blockers", Description = "what blocks them", Before = "", LastLines = "I'm blocked." }).ConfigureAwait(false);

        Assert.That(match.Matches, Is.EqualTo(expected));
    }

    [TestCase(0.7, true, TestName = "Recall is spotted at 0.7")]
    [TestCase(0.69, false, TestName = "Recall isn't spotted under 0.7")]
    public async Task SpotRecall_Routes(double p, bool expected)
    {
        Host.Model.DecideWith = (_, _, _) => Yes(p);

        var spotted = await Run<ISpotRecallTrain, LiveWindow, RecallSpotted>(new LiveWindow { Before = "", LastLines = "As we decided last week." }).ConfigureAwait(false);

        Assert.That(spotted.Refers, Is.EqualTo(expected));
    }

    private async Task<TOut> Run<TTrain, TIn, TOut>(TIn input)
        where TTrain : IServiceTrain<TIn, TOut>
    {
        var scope = Host.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            return await scope.ServiceProvider.GetRequiredService<TTrain>().Run(input).ConfigureAwait(false);
    }

    private static JsonObject Yes(double p) => new() { ["type"] = "noul", ["noul"] = p };

    private static JsonObject Pick(string choice, double confidence) => new() { ["type"] = "choice", ["choice"] = choice, ["confidence"] = confidence };
}
