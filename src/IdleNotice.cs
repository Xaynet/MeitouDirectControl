namespace MeitouDirectControl;

/// <summary>
/// Quando dire che qualcuno e' rimasto fermo: solo se prima lavorava, dopo una breve attesa (tra un lavoro e l'altro ci si ferma un attimo),
/// e non di continuo per chi si ferma e riparte.
/// </summary>
sealed class IdleNotice<T> where T : struct, IEquatable<T>
{
    public const double WaitSeconds = 3, QuietSeconds = 60, MuteSeconds = 2;

    sealed class State
    {
        public bool Worked;
        public double? IdleSince;
        public double Told = double.NegativeInfinity, MutedUntil = double.NegativeInfinity;
    }

    readonly Dictionary<T, State> _states = [];

    /// <summary>Vero una volta sola, quando c'e' da dirlo. <paramref name="called"/>: segue qualcuno, quindi il lavoro l'ha lasciato apposta.</summary>
    public bool Update(T who, bool working, bool idle, bool called, double now)
    {
        var state = Of(who);
        if (now < state.MutedUntil) return false;
        if (working || !idle) state.IdleSince = null;
        if (working) state.Worked = true;
        else if (called) state.Worked = false;
        if (!idle || !state.Worked) return false;

        state.IdleSince ??= now;
        if (now - state.IdleSince < WaitSeconds) return false;
        state.Worked = false;
        if (now - state.Told < QuietSeconds) return false;
        state.Told = now;
        return true;
    }

    /// <summary>L'ha fermato il giocatore. Per un attimo si vede ancora al lavoro: non conta.</summary>
    public void Forget(T who, double now)
    {
        var state = Of(who);
        (state.Worked, state.IdleSince, state.MutedUntil) = (false, null, now + MuteSeconds);
    }

    State Of(T who) => _states.TryGetValue(who, out var state) ? state : _states[who] = new State();
}
