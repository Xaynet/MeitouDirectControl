using System.Numerics;

namespace MeitouDirectControl;

/// <summary>
/// I passaggi stretti sui pendii: dove la strada dritta finisce si chiede al gioco la sua, quella che farebbe con un clic poco piu' avanti, e la si
/// segue finche' si continua a premere da quella parte. Solo se va davvero in avanti: un giro largo resta una scelta di chi gioca.
/// </summary>
static class TrailWalk
{
    /// <summary>Quanto lontano si cerca una meta oltre il punto dove ci si ferma, e di quanto di lato rispetto a dove si preme.</summary>
    static readonly float[] s_far = [50, 90, 140], s_wide = [0, 12, -12, 25, -25, 40, -40];

    /// <summary>Le mete da chiedere al gioco al massimo: ognuna costa una ricerca.</summary>
    const int MostGoals = 6;

    /// <summary>Quanto puo' essere piu' lunga della linea retta, e quanto puo' tornare indietro.</summary>
    const float Longer = 1.6f, Slack = 12, Back = 8;

    /// <summary>Quanto ci si puo' scostare dalla strada, e quanta ne deve restare, prima di lasciarla.</summary>
    const float Off = 10, End = 6;

    /// <summary>Se qui intorno il terreno e' in pendenza (circa 14 gradi): in piano ci si ferma davanti alle cose, come sempre.</summary>
    public static bool OnSlope(Vector3 at, Vector2 heading, Func<float, float, float> terrain)
    {
        const float reach = 12;
        float here = terrain(at.X, at.Z);
        if (MathF.Abs(here - at.Y) > 6) return false;   // un pavimento o un ponte
        var side = new Vector2(-heading.Y, heading.X);
        foreach (var way in new[] { heading, side, -side })
            if (MathF.Abs(terrain(at.X + way.X * reach, at.Z + way.Y * reach) - here) >= reach * 0.25f) return true;
        return false;
    }

    /// <summary>I punti in cui si sta in piedi davanti a chi preme verso <paramref name="heading"/>, dal piu' desiderabile.</summary>
    public static List<Vector3> Goals(Vector3 from, Vector2 heading, Func<float, float, float> terrain, Func<Vector3, float?> surface)
    {
        var goals = new List<Vector3>();
        foreach (float far in s_far)
        {
            int here = 0;
            foreach (float wide in s_wide)
            {
                var way = Turned(heading, wide) * far;
                var p = new Vector3(from.X + way.X, 0, from.Z + way.Y);
                p.Y = terrain(p.X, p.Z);
                if (surface(p) is not { } y || MathF.Abs(y - p.Y) > 6) continue;
                goals.Add(p with { Y = y });
                if (++here == 2 || goals.Count == MostGoals) break;
            }
        }
        return goals;
    }

    /// <summary>La prima strada buona verso una delle mete, o null.</summary>
    public static IReadOnlyList<Vector3>? Choose(Vector3 from, Vector2 heading, IEnumerable<Vector3> goals,
        Func<Vector3, Vector3, IReadOnlyList<Vector3>?> path)
    {
        foreach (var goal in goals)
            if (path(from, goal) is { Count: > 1 } points && Fits(from, heading, goal, points)) return points;
        return null;
    }

    static bool Fits(Vector3 from, Vector2 heading, Vector3 goal, IReadOnlyList<Vector3> points)
    {
        // Il gioco puo' rispondere con una strada che arriva solo li' vicino.
        if (Vector2.Distance(Flat(points[^1]), Flat(goal)) > 8) return false;
        float length = 0;
        var at = Flat(from);
        foreach (var point in points)
        {
            var next = Flat(point);
            length += Vector2.Distance(at, next);
            at = next;
            if (Vector2.Dot(next - Flat(from), heading) < -Back) return false;
        }
        return length <= Vector2.Distance(Flat(from), Flat(goal)) * Longer + Slack;
    }

    /// <summary>
    /// Il punto a <paramref name="ahead"/> lungo la strada partendo da dove si e' adesso; null quando la strada e' finita o ci si e' allontanati.
    /// </summary>
    public static Vector3? Along(IReadOnlyList<Vector3> points, Vector3 from, float ahead)
    {
        var me = Flat(from);
        float best = Off, part = 0;
        int leg = -1;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vector2 a = Flat(points[i]), way = Flat(points[i + 1]) - a;
            float t = way.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(me - a, way) / way.LengthSquared(), 0, 1);
            float off = Vector2.Distance(me, a + way * t);
            if (off > best || MathF.Abs(Vector3.Lerp(points[i], points[i + 1], t).Y - from.Y) > 15) continue;
            (best, leg, part) = (off, i, t);
        }
        if (leg < 0) return null;

        var at = Vector3.Lerp(points[leg], points[leg + 1], part);
        float left = ahead;
        for (int i = leg + 1; i < points.Count; i++)
        {
            float length = Vector2.Distance(Flat(at), Flat(points[i]));
            if (length >= left && length > 0) return Vector3.Lerp(at, points[i], left / length);
            left -= length;
            at = points[i];
        }
        return ahead - left >= End ? at : null;
    }

    static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    static Vector2 Turned(Vector2 v, float degrees)
    {
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}

/// <summary>
/// La strada che si sta seguendo e quella che si sta cercando. La ricerca del gioco puo' costare: gira fuori dal thread che disegna, una alla volta,
/// e la risposta serve all'ordine dopo.
/// </summary>
sealed class Trail
{
    /// <summary>Quanto si puo' girare restando sulla stessa strada (30 gradi), e quanti tick si aspetta dopo una ricerca a vuoto.</summary>
    const float SameWay = 0.866f;
    const int RetryTicks = 15;

    Task<IReadOnlyList<Vector3>?>? _search;
    Vector2 _asked, _taken;
    IReadOnlyList<Vector3>? _points;
    long _retry = long.MinValue;

    public void Drop() => (_points, _search, _retry) = (null, null, long.MinValue);

    /// <summary>Il prossimo punto della strada gia' presa, o di quella appena trovata; null se non ce n'e' una per questa direzione.</summary>
    public Vector3? Next(Vector3 from, Vector2 heading, float ahead, long tick)
    {
        if (_search is { IsCompleted: true } done)
        {
            _search = null;
            // Una ricerca fallita vale come una a vuoto: si va avanti senza strada.
            var found = done.IsCompletedSuccessfully ? done.Result : null;
            if (found is null) _retry = tick + RetryTicks;
            else if (Vector2.Dot(_asked, heading) >= SameWay) (_points, _taken) = (found, _asked);
        }
        if (_points is null) return null;
        if (Vector2.Dot(_taken, heading) >= SameWay && TrailWalk.Along(_points, from, ahead) is { } next) return next;
        _points = null;
        return null;
    }

    /// <summary>Se si puo' chiedere adesso: niente ricerca in corso, ne' una appena andata a vuoto da questa parte.</summary>
    public bool Free(Vector2 heading, long tick) =>
        _search is null && !(tick < _retry && _retry - tick <= RetryTicks && Vector2.Dot(_asked, heading) >= SameWay);

    /// <summary>Chiede una strada, se non se ne sta gia' cercando una; <paramref name="search"/> gira su un altro thread.</summary>
    public void Ask(Vector2 heading, long tick, Func<IReadOnlyList<Vector3>?> search)
    {
        if (!Free(heading, tick)) return;
        _asked = heading;
        _search = Task.Run(search);
    }
}
