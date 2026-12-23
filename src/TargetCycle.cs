namespace MeitouDirectControl;

/// <summary>
/// Il giro dei bersagli: ogni pressione passa al migliore non ancora visto, cosi' con due nemici non si resta fermi sul piu' vicino e con molti
/// si passano tutti. Dopo una pausa il giro ricomincia dal migliore.
/// </summary>
sealed class TargetCycle<T> where T : struct, IEquatable<T>
{
    /// <summary>Dopo quanti secondi senza premere il giro ricomincia.</summary>
    public const double ForgetSeconds = 6;

    readonly HashSet<T> _seen = [];
    double _last = double.NegativeInfinity;

    /// <summary>Il prossimo tra <paramref name="ordered"/> (dal migliore), diverso da <paramref name="current"/>; null se non ce n'e' un altro.</summary>
    public T? Next(IReadOnlyList<T> ordered, T? current, double now)
    {
        if (now - _last > ForgetSeconds) _seen.Clear();
        _last = now;
        if (current is { } mine) _seen.Add(mine);

        if (First(ordered) is not { } found)
        {
            _seen.Clear();
            if (current is { } again) _seen.Add(again);
            if (First(ordered) is not { } restarted) return null;
            found = restarted;
        }
        _seen.Add(found);
        return found;
    }

    T? First(IReadOnlyList<T> ordered)
    {
        foreach (var one in ordered)
            if (!_seen.Contains(one)) return one;
        return null;
    }
}
