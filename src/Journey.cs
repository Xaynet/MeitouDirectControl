using System.Numerics;

namespace MeitouDirectControl;

enum JourneyEnd { None, Arrived, Blocked, Replaced }

/// <summary>
/// Un viaggio verso un punto della mappa: capisce quando si e' arrivati, quando non si va piu' avanti e quanto manca. Il tempo e' quello del gioco,
/// in tick (30 al secondo): in pausa non passa.
/// </summary>
sealed class Journey(Vector2 to, float near, Vector2 from, long tick)
{
    /// <summary>Quanto si aspetta che l'ordine parta, e che il compito in corso torni quello di camminare.</summary>
    const long StartTicks = 90, OtherTicks = 30;

    /// <summary>In tutto questo tempo ci si deve essere spostati almeno di tanto. Lungo: mentre si carica una zona il gioco tiene fermi.</summary>
    const long StuckTicks = 600;
    const float StuckMove = 30;

    readonly long _start = tick;
    Vector2 _anchor = from, _measured = from;
    long _anchorAt = tick, _measuredAt = tick, _walkedAt = tick;
    bool _walked;

    public Vector2 To { get; set; } = to;

    /// <summary>La velocita' di viaggio, smussata; zero finche' non si sa.</summary>
    public float Speed { get; private set; }

    /// <param name="walking">Il personaggio sta eseguendo un ordine di movimento.</param>
    /// <param name="idle">Non sta facendo niente: il gioco ha portato a termine l'ordine come ha potuto.</param>
    /// <param name="lag">In rete, i tick che un ordine impiega ad andare e tornare.</param>
    public JourneyEnd Step(Vector2 at, long now, bool walking, bool idle, float lag = 0)
    {
        if (Vector2.Distance(at, To) <= near) return JourneyEnd.Arrived;

        if (Vector2.Distance(at, _anchor) > StuckMove) (_anchor, _anchorAt) = (at, now);
        else if (now - _anchorAt > StuckTicks) return JourneyEnd.Blocked;

        if (now - _measuredAt >= 30)
        {
            float speed = Vector2.Distance(at, _measured) * 30 / (now - _measuredAt);
            Speed = Speed <= 0 ? speed : Speed + (speed - Speed) * 0.2f;
            (_measured, _measuredAt) = (at, now);
        }

        if (walking)
        {
            (_walked, _walkedAt) = (true, now);
            return JourneyEnd.None;
        }
        if (!_walked && now - _start < StartTicks + lag || now - _walkedAt < OtherTicks + lag) return JourneyEnd.None;
        return idle ? JourneyEnd.Blocked : JourneyEnd.Replaced;
    }

    /// <summary>I secondi veri che mancano per <paramref name="left"/> unita' con il gioco a velocita' <paramref name="pace"/>; null se non si sa.</summary>
    public double? Seconds(float left, double pace) => Speed < 5 || pace <= 0 ? null : left / Speed / pace;

    /// <summary>La lunghezza della strada che il gioco ha gia' trovato, mai meno della linea retta.</summary>
    public static float Length(Vector2 at, Vector2 to, IReadOnlyList<Vector3> path)
    {
        float length = 0;
        var last = at;
        foreach (var point in path)
        {
            var next = new Vector2(point.X, point.Z);
            length += Vector2.Distance(last, next);
            last = next;
        }
        // Di una strada lunga il gioco ne tiene pronto solo un pezzo: il resto si conta dritto.
        return length + Vector2.Distance(last, to);
    }

    /// <summary>Un tempo come lo si direbbe: al minuto, e all'ora quando e' tanto.</summary>
    public static string TimeText(double seconds)
    {
        int minutes = (int)Math.Round(seconds / 60);
        return minutes < 1 ? "less than a minute" : minutes < 60 ? $"about {minutes} min" : $"about {minutes / 60} h {minutes % 60} min";
    }
}
