using Ollo.Audio;
using Ollo.Decisions;
using Ollo.Live;

namespace Ollo.Tests.UnitTests;

/// <summary>Which model the chat-model decider asks, and what a live tick may ask while a summary holds the model link.</summary>
[TestFixture]
public class DecisionChatModelTests
{
    private static OlloOptions Options(string? decisionChatModel, string? decisionModel = null, string model = "qwen3.6-35b-a3b") =>
        new() { Model = model, DecisionChatModel = decisionChatModel, DecisionModel = decisionModel };

    [TestCase(null, null, null, TestName = "Without one, the chat model answers")]
    [TestCase("  ", null, null, TestName = "A blank one is none")]
    [TestCase("qwen/qwen3.5-4b", null, "qwen/qwen3.5-4b", TestName = "A decision chat model answers")]
    [TestCase(" qwen/qwen3.5-4b ", null, "qwen/qwen3.5-4b", TestName = "Its name is trimmed")]
    [TestCase("qwen/qwen3.5-4b", "nimble-9b-v3", null, TestName = "A System One model wins over it")]
    [TestCase("qwen3.6-35b-a3b", null, null, TestName = "The chat model by its own name is the chat model")]
    [TestCase("qwen/qwen3.6-35b-a3b", null, null, TestName = "The chat model with its publisher is the chat model")]
    public void TheDecisionChatModel(string? set, string? systemOne, string? expected)
    {
        var o = Options(set, systemOne);

        Assert.That(Deciders.DecisionChatModel(o), Is.EqualTo(expected));
        Assert.That(Deciders.AsksBesideTheChatModel(o), Is.EqualTo(expected is not null));
    }

    [TestCase("Available", false, true, true, TestName = "An available link asks everything")]
    [TestCase("Available", true, true, true, TestName = "An available link asks everything, beside or not")]
    [TestCase("Busy", false, false, false, TestName = "A summary holding the chat model: nothing, when the checks would swap it out")]
    [TestCase("Busy", true, true, false, TestName = "A summary holding the chat model: the checks go to the model beside it, the gist waits")]
    [TestCase("Unavailable", true, false, false, TestName = "No model server: nothing")]
    [TestCase(null, true, false, false, TestName = "No link seen yet: nothing")]
    public void WhatATickAsks(string? link, bool beside, bool checks, bool gist) =>
        Assert.That(LiveTagger.Asks(link, beside), Is.EqualTo((checks, gist)));
}
