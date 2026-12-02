using Ollo.Catalog;
using Ollo.Summaries;

namespace Ollo.Mcp;

/// <summary>What one request reads first: every meeting but the discarded ones (newest first), the projects, and the correction rules.</summary>
public sealed record McpShelf(IReadOnlyList<TimelineMeeting> Meetings, IReadOnlyList<ProjectView> Projects, Corrector Corrector)
{
    /// <summary>The project's name, or null for a meeting in none.</summary>
    public string? ProjectOf(TimelineMeeting m) =>
        m.ProjectKey is { } key ? Projects.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal))?.Name : null;

    /// <summary>The project named by its key or its name (any case); an argument error for one that doesn't exist.</summary>
    public ProjectView Project(string keyOrName) =>
        Projects.FirstOrDefault(p => string.Equals(p.Key, keyOrName, StringComparison.Ordinal))
        ?? Projects.FirstOrDefault(p => string.Equals(p.Name, keyOrName.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new McpArgumentException($"No project is called \"{keyOrName}\". list_projects names them.");

    /// <summary>The meeting with this id: its full SHA-256, or the first 8 or more of its digits, if only one starts so.</summary>
    public TimelineMeeting Meeting(string id)
    {
        var key = id.Trim().ToLowerInvariant();
        if (key.Length is < 8 or > 64 || !key.All(char.IsAsciiHexDigitLower))
            throw new McpArgumentException("A meeting's id is its SHA-256 (64 hex digits), or its first 8 or more digits.");
        var found = Meetings.Where(m => m.Sha256.StartsWith(key, StringComparison.Ordinal)).Take(2).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new McpArgumentException($"No meeting has the id {key}."),
            _ => throw new McpArgumentException($"More than one meeting's id starts with {key}: give more digits."),
        };
    }
}
