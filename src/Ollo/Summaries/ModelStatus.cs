using Ollo.Audio;
using Ollo.Cloud;
using Microsoft.Extensions.Options;

namespace Ollo.Summaries;

/// <summary>
/// What the model server listed at the health train's last check, kept in memory for the page: the chat model, the
/// decision model and the embedding model, each connected or not. The ModelLink machine is the record for the chat
/// model; this only shows the others beside it.
/// </summary>
public sealed class ModelStatus(IOptions<OlloOptions> options, CloudSetup cloud, CloudStatus cloudStatus)
{
    private IReadOnlyDictionary<string, string?> _listed = new Dictionary<string, string?>(StringComparer.Ordinal);
    private DateTimeOffset? _at;

    public void Seen(IReadOnlyDictionary<string, string?> listed, DateTimeOffset at)
    {
        _listed = listed;
        _at = at;
    }

    public IReadOnlyList<ModelView> Models()
    {
        var o = options.Value;
        var listed = _listed;
        var roles = new List<(string Role, string? Name)> { ("summaries", o.Model), ("decisions", string.IsNullOrWhiteSpace(o.DecisionModel) ? o.DecisionChatModel : o.DecisionModel), ("search", o.EmbeddingModel) };
        var local = roles
            .Where(r => !string.IsNullOrWhiteSpace(r.Name))
            .Select(r => new ModelView
            {
                Role = r.Role,
                Name = r.Name ?? "",
                Connected = listed.ContainsKey(r.Name ?? ""),
                Status = listed.GetValueOrDefault(r.Name ?? ""),
                CheckedAt = _at,
            });
        return [.. Cloud(), .. local];
    }

    /// <summary>The cloud model's roles, first, while it is on: the page names them plainly.</summary>
    private IEnumerable<ModelView> Cloud()
    {
        if (!cloud.On)
            yield break;
        var roles = new List<(string Role, string? Name)> { ("summaries", cloud.Model), ("decisions", cloud.DecisionModel), ("search", cloud.EmbeddingModel) };
        foreach (var (role, name) in roles.Where(r => !string.IsNullOrWhiteSpace(r.Name)))
            yield return new ModelView
            {
                Role = role,
                Name = name ?? "",
                Connected = cloudStatus.Connected,
                Status = cloudStatus.Problem,
                Cloud = true,
                Provider = cloud.Name,
                CheckedAt = cloudStatus.CheckedAt,
            };
    }
}
