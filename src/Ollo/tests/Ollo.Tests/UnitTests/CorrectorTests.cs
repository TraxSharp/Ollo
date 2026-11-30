using Ollo.Machines;
using Ollo.Summaries;

namespace Ollo.Tests.UnitTests;

/// <summary>Correction rules: whole words, any case, any spacing, dots or hyphens between the words.</summary>
[TestFixture]
public class CorrectorTests
{
    [TestCase("K 8 S", "We met K 8 S today", "We met Kubernetes today")]
    [TestCase("K 8 S", "We met K.8.S. today", "We met Kubernetes. today")]
    [TestCase("K 8 S", "k8s said", "Kubernetes said")]
    [TestCase("get hub", "on gethub and Get Hub", "on GitHub and GitHub")]
    [TestCase("cat", "the category cat", "the category dog")]
    public void ARule_MatchesWholeWords_WithAnySpacing(string from, string text, string expected)
    {
        var to = from switch
        {
            "K 8 S" => "Kubernetes",
            "get hub" => "GitHub",
            _ => "dog",
        };

        Assert.That(new Corrector([new CorrectionRule { From = from, To = to }]).Fix(text), Is.EqualTo(expected));
    }
}
