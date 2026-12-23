namespace MeitouDirectControl;

/// <summary>Cio' che succede al personaggio e che la visuale deve far sentire; un effetto spento nelle opzioni arriva gia' come falso o zero.</summary>
readonly record struct CameraMood(bool Combat, bool Sneak, bool Indoors, float Speed);

/// <summary>
/// La visuale che reagisce: piu' lontana e alta nello scontro, bassa in furtivita', vicina al chiuso, larga di corsa, scossa dai colpi. Si
/// aggiunge a cio' che ha scelto il giocatore senza cambiarlo, e non tocca mai la mira se non con la scossa.
/// </summary>
sealed class LiveCamera
{
    /// <summary>Quanto resta la visuale da scontro dopo l'ultimo segno di lotta: tra un nemico e l'altro non deve andare avanti e indietro.</summary>
    const float CombatLinger = 3;
    /// <summary>La distanza a cui si sta al chiuso, e quella oltre cui lo scontro non allontana piu' (unita' del gioco, 10 al metro).</summary>
    const float IndoorDistance = 26, FarEnough = 70;
    /// <summary>Tra una camminata e una corsa piena, in unita' al secondo.</summary>
    const float RunFrom = 45, RunFull = 110;

    float _fight, _shake, _shakeAt;
    (bool, bool, bool) _stance;
    bool _owned;

    /// <summary>Per quanto moltiplicare la distanza scelta.</summary>
    public float Distance { get; private set; } = 1;
    /// <summary>Quanto alzare il punto guardato, in unita' del gioco.</summary>
    public float Lift { get; private set; }
    /// <summary>Gradi da aggiungere al campo visivo.</summary>
    public float Widen { get; private set; }
    /// <summary>Lo scostamento di questo fotogramma, in radianti.</summary>
    public (float Yaw, float Pitch) Shake { get; private set; }

    public void Step(CameraMood mood, float wanted, float dt)
    {
        _fight = mood.Combat ? CombatLinger : MathF.Max(0, _fight - dt);
        bool fight = _fight > 0;

        var stance = (mood.Indoors, fight, mood.Sneak);
        if (stance != _stance) (_stance, _owned) = (stance, false);

        float distance = _owned ? 1
            : mood.Indoors ? MathF.Min(1, IndoorDistance / wanted)
            : fight ? Math.Clamp(FarEnough / wanted, 1, 1.3f)
            : mood.Sneak ? 0.75f : 1;
        float lift = fight ? (mood.Indoors ? 0 : 3) : mood.Sneak ? -3 : 0;
        float widen = 8 * Math.Clamp((mood.Speed - RunFrom) / (RunFull - RunFrom), 0, 1);

        float ease = ControlMath.Blend(2.2f, dt);
        Distance += (distance - Distance) * ease;
        Lift += (lift - Lift) * ease;
        Widen += (widen - Widen) * ease;

        _shakeAt += dt;
        float left = _shake * MathF.Exp(-9 * _shakeAt);
        if (left < 0.0003f) (_shake, Shake) = (0, (0, 0));
        else Shake = (left * 0.6f * MathF.Sin(_shakeAt * 41), left * MathF.Cos(_shakeAt * 53));
    }

    /// <summary>Un colpo subito: <paramref name="damage"/> in punti ferita, <paramref name="strength"/> dall'opzione (1 normale, 0 niente).</summary>
    public void Hit(float damage, float strength)
    {
        float size = 0.022f * Math.Clamp(damage / 50, 0.25f, 1) * strength;
        // Un graffio subito dopo un colpo pesante non ne spegne la scossa.
        if (size <= _shake * MathF.Exp(-9 * _shakeAt)) return;
        (_shake, _shakeAt) = (size, 0);
    }

    /// <summary>Il giocatore ha usato la rotella: la distanza che vede adesso diventa la sua, finche' la situazione non cambia.</summary>
    public float TakeOver(float wanted)
    {
        float now = wanted * Distance;
        (Distance, _owned) = (1, true);
        return now;
    }

    public void Reset() => (_fight, _shake, _owned, Distance, Lift, Widen, Shake) = (0, 0, false, 1, 0, 0, (0, 0));
}
