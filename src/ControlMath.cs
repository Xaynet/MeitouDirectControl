using System.Numerics;

namespace MeitouDirectControl;

/// <summary>I calcoli puri di visuale e movimento, senza dipendenze dal gioco.</summary>
public static class ControlMath
{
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

    public static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);

    /// <summary>Avvicina un angolo a un altro per la via piu' breve; <paramref name="rate"/> al secondo.</summary>
    public static float EaseAngle(float from, float to, float rate, float dt) => Wrap(from + Wrap(to - from) * Blend(rate, dt));

    /// <summary>La frazione da percorrere in <paramref name="dt"/>, uguale a qualsiasi frequenza di fotogrammi.</summary>
    public static float Blend(float rate, float dt) => 1 - MathF.Exp(-rate * MathF.Max(dt, 0));

    public static float Zoom(float distance, float notches) =>
        Math.Clamp(distance * MathF.Pow(0.87f, notches), MinDistance, MaxDistance);

    /// <summary>Quanto avanti mettere il punto da raggiungere: abbastanza da non frenare prima dell'ordine successivo.</summary>
    public static float LookAhead(float speed) => Math.Clamp(speed * 0.6f, 18, 60);
}
