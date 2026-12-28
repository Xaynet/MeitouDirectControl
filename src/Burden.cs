namespace MeitouDirectControl;

/// <summary>I livelli di carico del gioco, con i suoi nomi.</summary>
enum BurdenTier { Weightless, Lightweight, Moderate, Heavy, Overloaded }

/// <summary>Quanto porta un personaggio e quanto regge senza rallentare, in chili.</summary>
readonly record struct Burden(float Weight, float Capacity)
{
    /// <summary>Quanto resta della velocita', da 0 a 1: la formula del gioco (Encumbrance.Factor).</summary>
    public float Factor => Weight <= 0 ? 1 : Math.Clamp((Capacity - 0.05f * Weight) / (0.95f * Weight), 0, 1);

    /// <summary>Il livello che la finestra dell'inventario scriverebbe accanto al peso.</summary>
    public BurdenTier Tier => Factor switch
    {
        >= 0.95f => BurdenTier.Weightless,
        >= 0.75f => BurdenTier.Lightweight,
        >= 0.5f => BurdenTier.Moderate,
        >= 0.1f => BurdenTier.Heavy,
        _ => BurdenTier.Overloaded,
    };

    /// <summary>Dopo aver preso altri <paramref name="kg"/> chili. Nello zaino indossato possono pesare meno: qui si conta il caso peggiore.</summary>
    public Burden With(float kg) => this with { Weight = Weight + Math.Max(0, kg) };
}
