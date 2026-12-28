using Meitou.Simulation;

namespace MeitouDirectControl;

/// <summary>I compagni spuntati nell'elenco. Nessuna spunta vuol dire tutta la squadra.</summary>
sealed class Party
{
    readonly HashSet<CharacterId> _ticked = [];
    CharacterId[] _present = [];

    public bool Any => _ticked.Count > 0;

    /// <summary>Mette o toglie una spunta; null e' la riga "tutta la squadra", che le toglie tutte.</summary>
    public void Toggle(CharacterId? who)
    {
        if (who is not { } id) _ticked.Clear();
        else if (!_ticked.Remove(id)) _ticked.Add(id);
    }

    /// <summary>Si passa a guidare <paramref name="now"/>, che era nel gruppo: ci entra chi si guidava prima.</summary>
    public void Swap(CharacterId before, CharacterId now)
    {
        if (_ticked.Remove(now)) _ticked.Add(before);
    }

    /// <summary>Gli spuntati che ci sono ancora; e' lo stesso elenco finche' non cambia. Vuoto: tutti.</summary>
    public IReadOnlyList<CharacterId> Present(IEnumerable<CharacterId> mates)
    {
        if (_ticked.Count == 0) return _present = _present.Length == 0 ? _present : [];
        var now = mates.Where(_ticked.Contains).ToArray();
        return now.AsSpan().SequenceEqual(_present) ? _present : _present = now;
    }

    public void Clear() => _ticked.Clear();
}
