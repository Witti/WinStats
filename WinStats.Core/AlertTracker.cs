namespace WinStats.Core;

public enum AlertChange { None, Raised, Cleared }

/// <summary>
/// Decides when a condition is worth a notification: it has to hold for a while (so a short spike does not
/// count), it is reported once and not again while it lasts, and after it ended it stays quiet for a cooldown.
/// </summary>
public sealed class AlertTracker(TimeSpan cooldown)
{
    private sealed class State
    {
        public DateTimeOffset? ActiveSince;
        public bool Raised;
        public DateTimeOffset? LastRaised;
    }

    private readonly Dictionary<string, State> _states = new();

    /// <summary>
    /// Call regularly with whether the condition named <paramref name="key"/> is met right now.
    /// Returns Raised once it has been met for <paramref name="hold"/>, and Cleared when a raised one ends.
    /// </summary>
    public AlertChange Evaluate(string key, bool active, TimeSpan hold, DateTimeOffset now)
    {
        if (!_states.TryGetValue(key, out State? state)) _states[key] = state = new State();

        if (!active)
        {
            state.ActiveSince = null;
            if (!state.Raised) return AlertChange.None;
            state.Raised = false;
            return AlertChange.Cleared;
        }

        state.ActiveSince ??= now;
        if (state.Raised || now - state.ActiveSince < hold) return AlertChange.None;
        if (state.LastRaised is { } last && now - last < cooldown) return AlertChange.None;

        state.Raised = true;
        state.LastRaised = now;
        return AlertChange.Raised;
    }

    /// <summary>Forgets conditions that no longer exist (e.g. a drive that was unplugged).</summary>
    public void Forget(Func<string, bool> isGone)
    {
        foreach (string key in _states.Keys.Where(isGone).ToList()) _states.Remove(key);
    }
}
