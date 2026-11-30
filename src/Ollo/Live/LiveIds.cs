namespace Ollo.Live;

/// <summary>A session is keyed by the page's recording id: a GUID, written as 32 lowercase hex digits.</summary>
public static class LiveIds
{
    public static string? Normal(string id) =>
        Guid.TryParse(id, out var guid) ? guid.ToString("N", System.Globalization.CultureInfo.InvariantCulture) : null;
}
