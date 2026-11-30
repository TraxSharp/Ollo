using System.Text.Json;

namespace Ollo.Index;

/// <summary><c>index/&lt;sha256&gt;.json</c>: a meeting's pieces as vectors, and the model that made them.</summary>
public sealed record MeetingIndex
{
    public const string Turns = "turns";
    public const string Decision = "decision";
    public const string Action = "action";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    public required string Model { get; init; }

    public required IReadOnlyList<IndexItem> Items { get; init; }

    /// <summary>The index file, or null when there is none, it does not parse, or another model made it.</summary>
    public static async Task<MeetingIndex?> Read(string path, string? model, CancellationToken ct)
    {
        if (model is null || !File.Exists(path))
            return null;
        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
            {
                var index = await JsonSerializer.DeserializeAsync<MeetingIndex>(stream, Json, ct).ConfigureAwait(false);
                return index is not null && string.Equals(index.Model, model, StringComparison.Ordinal) ? index : null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task Write(string path, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        var temp = path + ".tmp";
        var stream = File.Create(temp);
        await using (stream.ConfigureAwait(false))
            await JsonSerializer.SerializeAsync(stream, this, Json, ct).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The items of one kind most like <paramref name="query"/>, best first, at or above <paramref name="atLeast"/>.</summary>
    public IEnumerable<(IndexItem Item, double Score)> Nearest(float[] query, string kind, double atLeast, int take) =>
        Items.Where(i => string.Equals(i.Kind, kind, StringComparison.Ordinal))
            .Select(i => (Item: i, Score: Vectors.Similarity(query, i.Vector)))
            .Where(p => p.Score >= atLeast)
            .OrderByDescending(p => p.Score)
            .Take(take);
}
