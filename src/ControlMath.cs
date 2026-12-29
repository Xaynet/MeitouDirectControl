using System.Numerics;

namespace MeitouDirectControl;

/// <summary>I calcoli puri di visuale e movimento, senza dipendenze dal gioco.</summary>
public static class ControlMath
{
    /// <summary>
    /// La scala delle scritte: quella del gioco per la scelta del giocatore. Ingrandendo ci si ferma dove la ruota e gli elenchi non
    /// starebbero piu' nello schermo, ma mai sotto la scala del gioco.
    /// </summary>
    public static float HudScale(float game, int percent, float height)
    {
        float usual = MathF.Max(1, game), wanted = usual * percent / 100f;
        return wanted <= usual ? wanted : MathF.Min(wanted, MathF.Max(usual, height / 640f));
    }

    /// <summary>
    /// Se <paramref name="point"/>, il punto guardato, e' a portata di mano di chi sta in <paramref name="feet"/>. Conta la distanza in piano: di un
    /// animale grosso si guarda il dorso, che sta metri sopra i piedi di chi gli e' accanto.
    /// </summary>
    public static bool AtHand(Vector3 point, Vector3 feet, float reach) =>
        Vector2.Distance(new(point.X, point.Z), new(feet.X, feet.Z)) <= reach && MathF.Abs(point.Y - feet.Y) <= reach * 2;

    public const float MinPitch = -0.6f, MaxPitch = 1.35f, MinDistance = 8, MaxDistance = 250;

    /// <summary>La direzione a terra dei tasti, rispetto alla visuale (yaw 0 guarda verso -Z, come nel gioco); zero senza tasti.</summary>
    public static Vector2 Heading(float yaw, float forward, float right)
    {
        var f = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        var r = Right(yaw);
        var d = f * forward + r * right;
        return d.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(d);
    }

    /// <summary>La destra della visuale, a terra (X, Z).</summary>
    public static Vector2 Right(float yaw) => new(MathF.Cos(yaw), -MathF.Sin(yaw));

    /// <summary>Il versore dal bersaglio della camera verso l'occhio.</summary>
    public static Vector3 Back(float yaw, float pitch) =>
        new(MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Cos(yaw));

    /// <summary>Lo yaw con cui chi sta in <paramref name="from"/> guarda <paramref name="to"/>.</summary>
    public static float YawTowards(Vector3 from, Vector3 to) => MathF.Atan2(from.X - to.X, from.Z - to.Z);

    /// <summary>Dove sta <paramref name="to"/> rispetto a dove guarda la visuale: 0 davanti, positivo a destra, pi greco alle spalle.</summary>
    public static float Bearing(float yaw, Vector3 from, Vector3 to)
    {
        var way = new Vector2(to.X - from.X, to.Z - from.Z);
        return MathF.Atan2(Vector2.Dot(way, Right(yaw)), Vector2.Dot(way, Heading(yaw, 1, 0)));
    }

    /// <summary>Il lato piu' lungo del rettangolo che contiene i punti.</summary>
    public static float Extent(IReadOnlyList<Vector2> points)
    {
        Vector2 low = points[0], high = points[0];
        foreach (var p in points) (low, high) = (Vector2.Min(low, p), Vector2.Max(high, p));
        return MathF.Max(high.X - low.X, high.Y - low.Y);
    }

    /// <summary>Una distanza del gioco (10 unita' al metro) come si legge: a decine di metri, poi in chilometri.</summary>
    public static string DistanceText(float units)
    {
        float metres = units / 10;
        return metres < 995 ? $"{MathF.Round(metres / 10) * 10:0} m"
            : (metres / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
    }

    /// <summary>Quanto un luogo e' vicino, per la bussola: 1 addosso, 0 da <paramref name="reach"/> in poi; come in prospettiva, cala piu' in fretta da vicino.</summary>
    public static float Closeness(float distance, float reach) => 1 - MathF.Sqrt(Math.Clamp(distance / reach, 0, 1));

    /// <summary>La grandezza di una freccia: 1,3 entro 3 metri, 0,7 oltre 20 (10 unita' al metro).</summary>
    public static float Nearness(float distance) => 1.3f - 0.6f * Math.Clamp((distance - 30) / 170, 0, 1);

    /// <summary>Le righe alte un pixel che riempiono un triangolo: per ognuna l'altezza e da dove a dove va.</summary>
    public static IEnumerable<(float Y, float From, float To)> TriangleRows(Vector2 a, Vector2 b, Vector2 c)
    {
        float bottom = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
        for (float y = MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y < bottom; y++)
        {
            float from = float.MaxValue, to = float.MinValue, middle = y + 0.5f;
            Cross(a, b);
            Cross(b, c);
            Cross(c, a);
            if (to > from) yield return (y, from, to);

            void Cross(Vector2 p, Vector2 q)
            {
                if ((p.Y <= middle) == (q.Y <= middle)) return;
                float x = p.X + (q.X - p.X) * (middle - p.Y) / (q.Y - p.Y);
                (from, to) = (MathF.Min(from, x), MathF.Max(to, x));
            }
        }
    }

    public static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);

    /// <summary>Avvicina un angolo a un altro per la via piu' breve; <paramref name="rate"/> al secondo.</summary>
    public static float EaseAngle(float from, float to, float rate, float dt) => Wrap(from + Wrap(to - from) * Blend(rate, dt));

    /// <summary>La frazione da percorrere in <paramref name="dt"/>, uguale a qualsiasi frequenza di fotogrammi.</summary>
    public static float Blend(float rate, float dt) => 1 - MathF.Exp(-rate * MathF.Max(dt, 0));

    public static float Zoom(float distance, float notches) =>
        Math.Clamp(distance * MathF.Pow(0.87f, notches), MinDistance, MaxDistance);

    /// <summary>
    /// Quanto avanti mettere il punto da raggiungere: abbastanza da non frenare prima dell'ordine successivo. <paramref name="lag"/>: secondi di
    /// gioco che passano prima che l'ordine successivo arrivi, in cui il personaggio ha gia' fatto altra strada.
    /// </summary>
    public static float LookAhead(float speed, float lag) => Math.Clamp(speed * 0.6f, 18, 60) + Math.Clamp(speed * lag, 0, 240);

    /// <summary>
    /// I secondi di gioco tra la posizione che si vede e l'arrivo di un ordine dato adesso: i tick gia' arrivati ma non ancora mostrati, piu'
    /// andata e ritorno e l'attesa dell'ordine dopo, che col tempo accelerato valgono di piu'.
    /// </summary>
    public static float OrderLag(long ticksBehind, double? roundTrip, double timeScale) =>
        Math.Max(ticksBehind, 0) / 30f + (float)(((roundTrip ?? 0) + (roundTrip is null ? 0.05 : 0.15)) * Math.Max(timeScale, 0));

    /// <summary>Passo con cui si segue un pavimento, e dislivello massimo in un passo: oltre e' un muro o un vuoto, non una scala.</summary>
    const float FloorStep = 2, FloorRise = 4.5f;

    /// <summary>
    /// Il punto a <paramref name="reach"/> da <paramref name="from"/> seguendo il pavimento passo passo, su e giu' per le scale. Si ferma
    /// prima di un muro o di un vuoto. <paramref name="surface"/> da' l'altezza del pavimento vicino a un punto, o null dove non ce n'e'.
    /// Null quando non c'e' un pavimento da seguire.
    /// </summary>
    public static Vector3? FollowFloor(Vector3 from, Vector2 heading, float reach, Func<Vector3, float?> surface)
    {
        const int bridged = 4;   // una soglia senza pavimento proprio si attraversa in piano
        Vector3 at = from;
        Vector3? solid = null;
        int gap = 0;
        for (float gone = FloorStep; gone <= reach + 0.01f; gone += FloorStep)
        {
            var next = new Vector3(from.X + heading.X * gone, at.Y, from.Z + heading.Y * gone);
            if (surface(next) is { } y)
            {
                if (MathF.Abs(y - at.Y) > FloorRise) break;
                next.Y = y;
                solid = next;
                gap = 0;
            }
            else if (++gap > bridged) break;
            at = next;
        }
        return solid;
    }

    /// <summary>
    /// <paramref name="goal"/>, o il punto dove fermarsi se in mezzo c'e' qualcosa che il gioco aggirerebbe con un giro largo.
    /// <paramref name="stands"/> da' l'altezza a cui si sta in piedi vicino a un punto, o null; <paramref name="path"/> la strada del gioco, o null.
    /// La strada si chiede solo se il tratto diritto e' interrotto: una soglia mal cucita si passa lo stesso.
    /// </summary>
    public static Vector3 StopAtHole(Vector3 from, Vector3 goal, Func<Vector3, float?> stands, Func<Vector3, Vector3, IReadOnlyList<Vector3>?> path)
    {
        if (stands(from) is not { } start) return goal;   // fuori da dove si cammina decide il gioco
        var way = new Vector2(goal.X - from.X, goal.Z - from.Z);
        float length = way.Length();
        if (length < FloorStep) return goal;
        way /= length;

        var last = new Vector3(from.X, start, from.Z);
        for (float gone = FloorStep; ; gone += FloorStep)
        {
            float at = MathF.Min(gone, length);
            if (stands(new Vector3(from.X + way.X * at, last.Y, from.Z + way.Y * at)) is not { } y) break;
            last = new Vector3(from.X + way.X * at, y, from.Z + way.Y * at);
            if (at >= length) return goal;
        }

        if (path(from, goal) is not { } points) return last;
        float walked = 0;
        var before = new Vector2(from.X, from.Z);
        foreach (var p in points)
        {
            var next = new Vector2(p.X, p.Z);
            walked += Vector2.Distance(before, next);
            before = next;
        }
        return walked <= length * 1.25f + 4 ? goal : last;
    }

    /// <summary>La pagina dopo (<paramref name="step"/> 1) o prima (-1), saltando quelle che adesso non ci sono.</summary>
    public static int NextPage(int page, int step, int count, Func<int, bool> shown)
    {
        for (int i = 1; i <= count; i++)
            if (((page + step * i) % count + count) % count is var next && shown(next)) return next;
        return page;
    }
}
