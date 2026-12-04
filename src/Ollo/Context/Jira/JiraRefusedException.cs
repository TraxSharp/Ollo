using System.Net;

namespace Ollo.Context.Jira;

/// <summary>Jira refused a request: its HTTP status, and what to do in words.</summary>
public sealed class JiraRefusedException(string message, HttpStatusCode status) : InvalidOperationException(message)
{
    public HttpStatusCode Status => status;
}
