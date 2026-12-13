namespace Aero.Scanner.Mobile.Services;

/// <summary>
/// The scan ids of the bag actions that have not been answered with success yet. Pressing the same button for the same bag again
/// sends the same id, so the server applies the action once, also when only its answer was lost. Success, or another action on
/// the bag, ends the id. Kept in memory only: closing the app forgets it. Used from the UI thread.
/// </summary>
public sealed class PendingScans
{
    private readonly Dictionary<string, (string Action, Guid Id)> _pending = [];

    /// <param name="bag">The bag, departure and arrival told apart.</param>
    /// <param name="action">The operation and everything the operator chose for it (flight, reason).</param>
    public Guid IdFor(string bag, string action)
    {
        if (_pending.TryGetValue(bag, out var scan) && scan.Action == action)
            return scan.Id;
        var id = Guid.NewGuid();
        _pending[bag] = (action, id);
        return id;
    }

    /// <summary>The server answered with success: the next press is a new action.</summary>
    public void Done(string bag) => _pending.Remove(bag);
}
