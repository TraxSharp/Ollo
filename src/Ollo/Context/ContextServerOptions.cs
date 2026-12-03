namespace Ollo.Context;

/// <summary>A context server (<c>Ollo:Context:Servers:N:*</c>): on when its address is set and Ollo is signed in to it.</summary>
public sealed class ContextServerOptions
{
    /// <summary>
    /// The server's address, such as <c>https://tracker.example.org</c>; plain HTTP only on this Mac or your own network
    /// (<c>http://localhost:5410</c>). Empty: left out.
    /// </summary>
    public string Url { get; set; } = "";
}
