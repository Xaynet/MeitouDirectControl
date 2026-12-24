using System.Numerics;

namespace MeitouDirectControl;

/// <summary>Perche' non si passa.</summary>
enum BlockReason { None, Steep, Obstacle }

/// <summary>
/// Dove mandare il personaggio quando il terreno davanti finisce: di lato lungo il bordo, attorno a un ostacolo piccolo, o fermo sul bordo.
/// Le funzioni ricevono "qui ci si sta?" da fuori: l'altezza della superficie vicino a un punto, o null dove il gioco non fa camminare.
/// </summary>
static class EdgeWalk
{
    /// <summary>Passo dei controlli, dislivello massimo in un passo, e strada libera che basta per dire che di li' si passa.</summary>
    const float Step = 2, Rise = 4.5f, Enough = 18, Worth = 3;

    /// <summary>Quanto lontano si guarda in una deviazione: se ne provano fino a dieci a ogni ordine.</summary>
    const float TurnReach = 120;

    /// <summary>Quanto ci si puo' spostare di lato per aggirare un ostacolo, e la strada libera che ci deve essere dopo.</summary>
    const float Aside = 14, Beyond = 16;

    /// <summary>La pendenza da cui il gioco non fa piu' camminare e' 40 gradi; un po' meno, perche' qui la si misura a passi.</summary>
    static readonly float s_steep = MathF.Tan(38 * MathF.PI / 180);

    static readonly float[] s_turns = [15, 30, 45, 60, 75];

    /// <summary><paramref name="Turn"/>: gradi di deviazione, col segno del lato scelto.</summary>
    public readonly record struct Way(Vector3 To, float Turn, bool Blocked);

    /// <summary>
    /// La strada da <paramref name="from"/> verso <paramref name="heading"/>. <paramref name="side"/> (1 o -1) e' il lato gia' preso, che ha la
    /// precedenza cosi' non si oscilla; 0 se non ce n'e' uno. Con <paramref name="around"/> falso gli ostacoli piccoli non si aggirano:
    /// in una stanza ci si va apposta. Null quando nemmeno la partenza e' un punto noto.
    /// </summary>
    public static Way? Find(Vector3 from, Vector2 heading, float reach, int side, Func<Vector3, float?> surface, bool around = true)
    {
        if (surface(from) is not { } start) return null;
        from.Y = start;
        bool kept = side != 0;
        side = side < 0 ? -1 : 1;
        float need = MathF.Min(reach, Enough);

        var (ahead, free) = Run(from, heading, reach, surface);
        if (free >= need) return new(ahead, 0, false);

        // Il bordo di fronte vale come meta finche' avvicina piu' di una deviazione.
        var best = new Way(ahead, 0, false);
        float progress = free;
        // Il lato gia' preso vince anche con una svolta in piu': vicino alla punta di un sasso i due lati si equivalgono, e si oscillerebbe.
        for (int i = 0; i <= s_turns.Length; i++)
        {
            for (int k = 0; k < 2; k++)
            {
                int which = k == 0 || !kept ? i : i - 1;
                if (which < 0 || which >= s_turns.Length) continue;
                float turn = s_turns[which], angle = k == 0 ? turn * side : -turn * side;
                var (to, run) = Run(from, Turned(heading, angle), MathF.Min(reach, TurnReach), surface);
                float gain = run * MathF.Cos(turn * MathF.PI / 180);
                // Una deviazione vale solo se porta piu' avanti del bordo: verso un muro di fronte si va dritti fino a toccarlo.
                if (run >= need && gain > free + Worth) return new(to, angle, false);
                if (gain > progress) (best, progress) = (new(to, angle, false), gain);
            }
        }

        if (around && Around(from, heading, side, surface) is { } past) return past;
        return progress >= Step * 2 ? best : new(from, 0, true);
    }

    /// <summary>Un passo di lato e poi avanti: un palo o un sasso si aggira, un muro lungo no.</summary>
    static Way? Around(Vector3 from, Vector2 heading, int side, Func<Vector3, float?> surface)
    {
        for (float off = Step * 2; off <= Aside; off += Step * 2)
        {
            for (int k = 0; k < 2; k++)
            {
                float angle = k == 0 ? 90 * side : -90 * side;
                var (beside, run) = Run(from, Turned(heading, angle), off, surface);
                if (run < off) continue;
                var (to, on) = Run(beside, heading, Beyond, surface);
                if (on >= Beyond) return new(to, angle, false);
            }
        }
        return null;
    }

    /// <summary>L'ultimo punto dove si sta in piedi andando dritti, e quanta strada e'.</summary>
    static (Vector3 To, float Length) Run(Vector3 from, Vector2 heading, float reach, Func<Vector3, float?> surface)
    {
        var at = from;
        float gone = 0;
        while (gone + Step <= reach + 0.01f)
        {
            float next = gone + Step;
            var p = new Vector3(from.X + heading.X * next, at.Y, from.Z + heading.Y * next);
            if (surface(p) is not { } y || MathF.Abs(y - at.Y) > Rise) break;
            p.Y = y;
            (at, gone) = (p, next);
        }
        return (at, gone);
    }

    static Vector2 Turned(Vector2 v, float degrees)
    {
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    /// <summary>
    /// Cosa c'e' davanti a chi non passa: un pendio, in su o in giu', se il terreno sale o scende troppo entro pochi passi; altrimenti un ostacolo.
    /// </summary>
    public static BlockReason Why(Vector3 from, Vector2 heading, Func<float, float, float> terrain)
    {
        const float piece = 3;
        float last = terrain(from.X, from.Z);
        // Sopra un pavimento, un ponte o in acqua il terreno sotto non c'entra.
        if (MathF.Abs(last - from.Y) > 4) return BlockReason.Obstacle;
        for (float gone = piece; gone <= piece * 4; gone += piece)
        {
            float y = terrain(from.X + heading.X * gone, from.Z + heading.Y * gone);
            if (MathF.Abs(y - last) >= piece * s_steep) return BlockReason.Steep;
            last = y;
        }
        return BlockReason.Obstacle;
    }
}

/// <summary>Quando mostrare l'avviso: dopo un attimo che si spinge contro il bordo, e via appena si smette.</summary>
sealed class BlockNotice
{
    public const long WaitTicks = 10, KeepTicks = 6;

    BlockReason _reason;
    long _since, _last = long.MinValue;

    public void Update(BlockReason reason, long tick)
    {
        if (reason == BlockReason.None)
        {
            _reason = reason;
            return;
        }
        if (_reason == BlockReason.None || !Recent(tick)) _since = tick;
        (_reason, _last) = (reason, tick);
    }

    public BlockReason Shown(long tick) => Recent(tick) && tick - _since >= WaitTicks ? _reason : BlockReason.None;

    bool Recent(long tick) => tick >= _last && _last != long.MinValue && tick - _last <= KeepTicks;
}
