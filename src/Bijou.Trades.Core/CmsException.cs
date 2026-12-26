namespace Bijou.Trades.Core;

/// <summary>Why a request to change content was refused.</summary>
public enum CmsError
{
    /// <summary>The input is not acceptable.</summary>
    Invalid,

    /// <summary>The item does not exist.</summary>
    NotFound,

    /// <summary>The item changed since it was opened, or the name is taken.</summary>
    Conflict
}

/// <summary>An expected failure whose message is safe to show to the user.</summary>
public sealed class CmsException(CmsError error, string message, string? field = null) : Exception(message)
{
    /// <summary>The kind of failure.</summary>
    public CmsError Error { get; } = error;

    /// <summary>The field the message is about, when there is one.</summary>
    public string? Field { get; } = field;
}
