namespace MeitouDirectControl;

/// <summary>Dove sta una parte nella sagoma.</summary>
enum BodySlot { Head, Chest, Stomach, LeftArm, RightArm, LeftLeg, RightLeg, Other }

/// <summary>
/// Una parte del corpo: <paramref name="Health"/> e' la sua salute (1 sana, 0 finita), <paramref name="Out"/> se e' fuori uso;
/// <paramref name="Hold"/> e' quanto le manca per far svenire (1 niente di fatto, 0 si sviene), null per una parte non vitale.
/// </summary>
readonly record struct PartCondition(BodySlot Slot, string Name, float Health, bool Out, float? Hold);

/// <summary>Come sta un personaggio, letto tutto nello stesso istante.</summary>
sealed record Condition(IReadOnlyList<PartCondition> Parts, float BloodHold, string BloodName, bool Bleeding, bool Animal, string? State, bool Hungry)
{
    /// <summary>
    /// Quanto manca prima che cada, e per colpa di cosa: vale il punto piu' vicino a cedere, non la media. In Kenshi si sviene per una parte vitale
    /// sotto la soglia o per il sangue finito, mai per la somma delle ferite.
    /// </summary>
    public (float Share, string Cause) Hold
    {
        get
        {
            var worst = (Share: BloodHold, Cause: BloodName);
            foreach (var part in Parts)
                if (part.Hold is { } hold && hold < worst.Share) worst = (hold, part.Name);
            return worst.Share > 0.99f ? (1, "") : worst;
        }
    }

    /// <summary>Almeno una parte e' ferita o fuori uso.</summary>
    public bool Wounded => Parts.Any(p => p.Out || p.Health < 0.9f);

    /// <summary>Qualcosa da far vedere: ferite, sangue perso, fame o uno stato particolare.</summary>
    public bool Notable => State is not null || Bleeding || Hungry || Hold.Share < 0.95f || Wounded;

    /// <summary>La parte di strada rimasta da <paramref name="value"/> alla soglia <paramref name="floor"/>, partendo da <paramref name="full"/>.</summary>
    public static float Share(float value, float floor, float full) => full <= floor ? 1 : Math.Clamp((value - floor) / (full - floor), 0, 1);
}
