namespace Ollo.Context.Servers;

/// <summary>
/// A context server refused a request: its HTTP <see cref="Status"/>, its <c>error</c> code (<see cref="Code"/>) and its
/// message for a person. <see cref="SignIn"/> when it was Ollo's sign-in it refused (401), or Ollo has none.
/// </summary>
public sealed class ContextServerRefusedException(string message, int status = 0, string? code = null) : InvalidOperationException(message)
{
    public int Status => status;

    public string? Code => code;

    public bool SignIn => status == 401;
}
