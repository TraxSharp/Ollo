using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Trains.Health;

namespace Ollo.PageTests.Support;

/// <summary>
/// Ada's meetings and projects, made the way the sync job and the page make them: over GraphQL with the sync key and the
/// user key, the recording transcribed by the fake speech tools and summarized by the fake model.
/// </summary>
public sealed class Library(PageHost host)
{
    /// <summary>A meeting whose recording has arrived and is transcribed: its title is the file's name.</summary>
    public async Task<string> Transcribed(string name)
    {
        var sha = await Announced(name).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(host.Root, "intake", sha), name).ConfigureAwait(false);
        await Do("meetingArrived", $"{{ sha256: {Q(sha)} }}", PageHost.SyncKey).ConfigureAwait(false);
        await WaitFor(sha, "Transcribed").ConfigureAwait(false);
        return sha;
    }

    /// <summary>A meeting the sync job announced, whose recording (named <paramref name="fileName"/>) hasn't arrived yet.</summary>
    public async Task<string> Announced(string name, string fileName = "recording.m4a")
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        Directory.CreateDirectory(Path.Combine(host.Root, "intake"));
        var size = Encoding.UTF8.GetByteCount(name);
        await Do("announceMeeting", $"{{ fileName: {Q(fileName)}, sizeBytes: {size.ToString(CultureInfo.InvariantCulture)}, sha256: {Q(sha)} }}", PageHost.SyncKey).ConfigureAwait(false);
        return sha;
    }

    /// <summary>Gives the meeting a title, and files it in a project or none.</summary>
    public Task Edit(string sha, string title, string? project) =>
        Do("editMeeting", $"{{ sha256: {Q(sha)}, title: {Q(title)}, projectKey: {(project is null ? "null" : Q(project))} }}");

    /// <summary>Summarizes the meeting: the model is checked, and it takes the transcribed meetings.</summary>
    public async Task Summarized(string sha)
    {
        await CheckTheModel().ConfigureAwait(false);
        await WaitFor(sha, "Summarized").ConfigureAwait(false);
    }

    /// <summary>
    /// The health check the host runs every 30 seconds, run now: it sees the model, starts the summaries waiting for it,
    /// and frees the model once a summary is done (until then a new one is refused as MODEL_BUSY).
    /// </summary>
    public async Task CheckTheModel()
    {
        var scope = host.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            await scope.ServiceProvider.GetRequiredService<IHealthTrain>().Run(new HealthInput()).ConfigureAwait(false);
    }

    public async Task<string> Project(string name)
    {
        var output = await Output("createProject", $"{{ name: {Q(name)} }}", "key problem").ConfigureAwait(false);
        return output.GetProperty("key").GetString() ?? throw new InvalidOperationException($"No project {name}: {output}");
    }

    /// <summary>Marks the project Keep local (its ⋯ menu), or not: its meetings then never go to the cloud model.</summary>
    public Task KeepLocal(string project, bool keepLocal) =>
        Do("setKeepLocal", $"{{ key: {Q(project)}, keepLocal: {(keepLocal ? "true" : "false")} }}");

    public Task Type(string sha, string type) => Do("setMeetingType", $"{{ sha256: {Q(sha)}, type: {Q(type)} }}");

    public Task NameSpeaker(string sha, string label, string name) =>
        Do("nameSpeakers", $"{{ sha256: {Q(sha)}, names: [{{ label: {Q(label)}, name: {Q(name)} }}] }}");

    public Task Correct(string from, string to) => Do("saveCorrections", $"{{ rules: [{{ from: {Q(from)}, to: {Q(to)} }}] }}");

    /// <summary>Waits for the meeting to reach the state; fails if it doesn't within a minute.</summary>
    public async Task WaitFor(string sha, string state)
    {
        string? now = null;
        for (var i = 0; i < 240 && !string.Equals(now, state, StringComparison.Ordinal); i++)
        {
            if (i > 0)
                await Task.Delay(250).ConfigureAwait(false);
            using var response = await Post("query { discover { meetings { timeline { meetings { sha256 state } } } } }", PageHost.UserKey).ConfigureAwait(false);
            now = response.RootElement.GetProperty("data").GetProperty("discover").GetProperty("meetings").GetProperty("timeline").GetProperty("meetings")
                .EnumerateArray()
                .Where(m => string.Equals(m.GetProperty("sha256").GetString(), sha, StringComparison.Ordinal))
                .Select(m => m.GetProperty("state").GetString())
                .FirstOrDefault();
        }
        Assert.That(now, Is.EqualTo(state), $"meeting {sha[..8]}");
    }

    /// <summary>A GraphQL string, quoted and escaped (JSON's escapes are GraphQL's).</summary>
    private static string Q(string text) => JsonSerializer.Serialize(text);

    private async Task Do(string name, string input, string key = PageHost.UserKey)
    {
        var output = await Output(name, input, "state problem", key).ConfigureAwait(false);
        var problem = output.TryGetProperty("problem", out var p) ? p.GetString() : null;
        Assert.That(problem, Is.Null, $"{name}: {output}");
    }

    private async Task<JsonElement> Output(string name, string input, string fields, string key = PageHost.UserKey)
    {
        using var response = await Post($"mutation {{ dispatch {{ {name}(input: {input}) {{ output {{ {fields} }} }} }} }}", key).ConfigureAwait(false);
        Assert.That(response.RootElement.TryGetProperty("errors", out _), Is.False, response.RootElement.ToString());
        return response.RootElement.GetProperty("data").GetProperty("dispatch").GetProperty(name).GetProperty("output").Clone();
    }

    private async Task<JsonDocument> Post(string query, string key)
    {
        using var client = host.Client(key);
        using var response = await client.PostAsJsonAsync(new Uri("trax/graphql", UriKind.Relative), new { query }).ConfigureAwait(false);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
