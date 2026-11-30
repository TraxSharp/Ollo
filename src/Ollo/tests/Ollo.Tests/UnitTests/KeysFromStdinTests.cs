using Ollo.Auth;

namespace Ollo.Tests.UnitTests;

/// <summary>The keys the Mac app writes to its child host's stdin: only Sync and User, up to the first blank line.</summary>
[TestFixture]
public class KeysFromStdinTests
{
    [Test]
    public void BothKeys_AreRead_UpToTheBlankLine()
    {
        var keys = KeysFromStdin.Read(new StringReader("Sync=aaa\nUser=bbb\n\nUser=later\n"));

        Assert.That(keys, Has.Count.EqualTo(2));
        Assert.That(keys["Ollo:Keys:Sync"], Is.EqualTo("aaa"));
        Assert.That(keys["Ollo:Keys:User"], Is.EqualTo("bbb"));
    }

    [Test]
    public void OtherNames_Malformed_AndEmptyValues_AreIgnored()
    {
        var keys = KeysFromStdin.Read(new StringReader("DataRoot=/tmp\nUser\n=x\nSync=\nuser=lower"));

        Assert.That(keys, Is.Empty);
    }

    [Test]
    public void NoInput_GivesNoKeys()
    {
        Assert.That(KeysFromStdin.Read(new StringReader("")), Is.Empty);
    }
}
