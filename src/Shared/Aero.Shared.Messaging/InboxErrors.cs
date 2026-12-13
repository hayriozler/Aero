using System.Data.Common;

namespace Aero.Shared.Messaging;

/// <summary>
/// What may be stored, logged and shown about a failure. An exception message can quote the data that caused it (a value that
/// could not be read, a row that broke a constraint), and message payloads hold passenger names, so no message text is used.
/// </summary>
public static class InboxErrors
{
    private const int _maxDepth = 5;

    /// <summary>The exception types, outermost first, with the SQLSTATE of a database error. Never a ':'.</summary>
    public static string Describe(Exception failure) => string.Join(", caused by ", Chain(failure).Select(e =>
        e is DbException { SqlState: { Length: > 0 } state } ? $"{e.GetType().Name} (SQLSTATE {state})" : e.GetType().Name));

    /// <summary>The stack traces of the exception and its causes: method names, no messages.</summary>
    public static string StackOf(Exception failure) =>
        string.Join(Environment.NewLine, Chain(failure).Select(e => $"{e.GetType().FullName}{Environment.NewLine}{e.StackTrace}"));

    /// <summary>
    /// The part of a stored <see cref="InboxMessage.LastError"/> that may be shown. Builds before this one stored
    /// "Type: exception message"; everything from the first ':' is left out. <see cref="Describe"/> writes none.
    /// </summary>
    public static string? Shown(string? stored) => stored?.Split(':')[0];

    private static IEnumerable<Exception> Chain(Exception failure)
    {
        var depth = 0;
        for (var e = failure; e is not null && depth < _maxDepth; e = e.InnerException, depth++)
            yield return e;
    }
}
