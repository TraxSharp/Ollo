namespace Ollo.Context;

/// <summary>A sign-in waiting for you in the browser: open <see cref="Link"/>, check it shows <see cref="Code"/>, allow it.</summary>
public sealed record ContextSignIn(string Link, string Code, DateTimeOffset ExpiresAt);
