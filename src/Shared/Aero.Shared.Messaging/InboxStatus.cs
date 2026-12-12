namespace Aero.Shared.Messaging;

/// <summary>Stored by name. <see cref="Pending"/> and <see cref="Waiting"/> are the open states.</summary>
public enum InboxStatus
{
    /// <summary>Not handled yet, or to be tried again after a failure.</summary>
    Pending,
    /// <summary>The handler is missing something (<see cref="InboxMessage.WaitingFor"/>).</summary>
    Waiting,
    Processed,
    /// <summary>The handler had nothing to do with it.</summary>
    Skipped,
    /// <summary>It failed too often, or nothing can read it. Kept until requeued or purged.</summary>
    Dead,
    /// <summary>What it waited for did not come in time. Kept until requeued or purged.</summary>
    Expired
}
