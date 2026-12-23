using System.Numerics;

namespace MeitouDirectControl;

/// <summary>La scelta su una ruota: il mouse sposta un puntatore dal centro, e conta la direzione. Al centro non si sceglie niente.</summary>
sealed class WheelPick(int count)
{
    /// <summary>Fin dove arriva il puntatore, e fin dove il centro non sceglie: poca strada, cosi' cambiare idea e' rapido.</summary>
    public const float Reach = 90, Dead = 32;

    public Vector2 At { get; private set; }

    public void Move(Vector2 mouse)
    {
        var to = At + mouse;
        At = to.Length() > Reach ? Vector2.Normalize(to) * Reach : to;
    }

    /// <summary>La voce verso cui punta il mouse; la 0 e' in alto e si va in senso orario. Null al centro.</summary>
    public int? Chosen
    {
        get
        {
            if (At.Length() < Dead) return null;
            float turn = MathF.Atan2(At.X, -At.Y) / MathF.Tau * count;
            return ((int)MathF.Round(turn) + count) % count;
        }
    }

    /// <summary>La direzione della voce <paramref name="index"/> sullo schermo.</summary>
    public Vector2 Way(int index)
    {
        float angle = index * MathF.Tau / count;
        return new(MathF.Sin(angle), -MathF.Cos(angle));
    }
}
