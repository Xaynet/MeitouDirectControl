using Meitou.Simulation;

namespace MeitouDirectControl;

/// <summary>Chi segue un compagno, anche se prima deve finire altro; con <paramref name="Job"/> e' un lavoro fisso, che riprende da solo.</summary>
sealed record Stance(CharacterId Of, bool Guard, bool Job);

/// <summary>Un personaggio del giocatore: chi segue, se ha un kit per curare e se striscia (allora non puo' portare nessuno); <paramref name="Follows"/>: seguire e' cio' che fa adesso. <paramref name="Hold"/>: quanto manca perche' svenga, come <see cref="Condition.Hold"/>.</summary>
sealed record MateState(Stance? Stance, bool Kit, bool Crawling, bool Follows, float Hold = 1);

/// <summary>
/// Lo scontro di <paramref name="Who"/>: chi attacca, chi lo attacca, come stanno lui e il suo bersaglio. <paramref name="Blows"/> conta i colpi
/// subiti, <paramref name="Damage"/> e' l'ultimo. <paramref name="Slowest"/>: chi detta il passo di gruppo, null se non lo segue nessuno.
/// <paramref name="Landed"/> conta i colpi presi dai suoi bersagli, da chiunque.
/// </summary>
sealed record FightView(CharacterId Who, CharacterId? Target, Condition? Own, Condition? Foe, IReadOnlyList<CharacterId> By, int Blows, float Damage,
    CharacterId? Slowest, int Landed = 0);

/// <summary>Gli scontri dei personaggi che i giocatori stanno guidando, e i loro compagni; pubblicati con il mondo.</summary>
sealed record WatchViews(IReadOnlyList<FightView> Fights, IReadOnlyDictionary<CharacterId, MateState> Mates);

/// <summary>Come gli scontri e i compagni passano dal server ai giocatori.</summary>
static class WatchWire
{
    public static void Write(BinaryWriter w, WatchViews views)
    {
        w.Write(views.Fights.Count);
        foreach (var fight in views.Fights)
        {
            LootWire.Write(w, fight.Who);
            Write(w, fight.Target);
            Write(w, fight.Own);
            Write(w, fight.Foe);
            w.Write(fight.By.Count);
            foreach (var id in fight.By) LootWire.Write(w, id);
            w.Write(fight.Blows);
            w.Write(fight.Damage);
            Write(w, fight.Slowest);
            w.Write(fight.Landed);
        }
        w.Write(views.Mates.Count);
        foreach (var (id, mate) in views.Mates)
        {
            LootWire.Write(w, id);
            w.Write((byte)((mate.Kit ? 1 : 0) | (mate.Crawling ? 2 : 0) | (mate.Follows ? 4 : 0) | (mate.Stance is null ? 0 : 8)
                | (mate.Stance is { Guard: true } ? 16 : 0) | (mate.Stance is { Job: true } ? 32 : 0)));
            if (mate.Stance is { } stance) LootWire.Write(w, stance.Of);
            WriteShare(w, mate.Hold);
        }
    }

    public static WatchViews Read(BinaryReader r)
    {
        var fights = new List<FightView>();
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var who = LootWire.ReadId(r);
            var target = ReadMaybeId(r);
            Condition? own = ReadCondition(r), foe = ReadCondition(r);
            var by = new List<CharacterId>();
            for (int count = r.ReadInt32(); count > 0; count--) by.Add(LootWire.ReadId(r));
            fights.Add(new FightView(who, target, own, foe, by, r.ReadInt32(), r.ReadSingle(), ReadMaybeId(r), r.ReadInt32()));
        }
        var mates = new Dictionary<CharacterId, MateState>();
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var id = LootWire.ReadId(r);
            int flags = r.ReadByte();
            var stance = (flags & 8) != 0 ? new Stance(LootWire.ReadId(r), (flags & 16) != 0, (flags & 32) != 0) : null;
            mates[id] = new MateState(stance, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, ReadShare(r));
        }
        return new WatchViews(fights, mates);
    }

    /// <summary>Piu' di cosi' non e' un gruppo: e' una richiesta sbagliata.</summary>
    const int MostIds = 1024;

    public static void WriteIds(BinaryWriter w, IReadOnlyList<CharacterId> ids)
    {
        w.Write(Math.Min(ids.Count, MostIds));
        foreach (var id in ids.Take(MostIds)) LootWire.Write(w, id);
    }

    public static CharacterId[] ReadIds(BinaryReader r)
    {
        int count = r.ReadInt32();
        if (count is < 0 or > MostIds) throw new InvalidDataException($"{count} characters");
        var ids = new CharacterId[count];
        for (int i = 0; i < count; i++) ids[i] = LootWire.ReadId(r);
        return ids;
    }

    static void Write(BinaryWriter w, CharacterId? id)
    {
        w.Write(id is not null);
        if (id is { } known) LootWire.Write(w, known);
    }

    static CharacterId? ReadMaybeId(BinaryReader r) => r.ReadBoolean() ? LootWire.ReadId(r) : null;

    static void Write(BinaryWriter w, Condition? condition)
    {
        w.Write(condition is not null);
        if (condition is not { } c) return;
        w.Write((byte)((c.Bleeding ? 1 : 0) | (c.Animal ? 2 : 0) | (c.Hungry ? 4 : 0)));
        w.Write(c.State ?? "");
        w.Write(c.BloodName);
        WriteShare(w, c.BloodHold);
        w.Write((byte)c.Parts.Count);
        foreach (var part in c.Parts)
        {
            w.Write((byte)part.Slot);
            w.Write(part.Name);
            w.Write((byte)((part.Out ? 1 : 0) | (part.Hold is null ? 0 : 2)));
            WriteShare(w, part.Health);
            if (part.Hold is { } hold) WriteShare(w, hold);
        }
    }

    static Condition? ReadCondition(BinaryReader r)
    {
        if (!r.ReadBoolean()) return null;
        int flags = r.ReadByte();
        string state = r.ReadString(), bloodName = r.ReadString();
        float blood = ReadShare(r);
        var parts = new PartCondition[r.ReadByte()];
        for (int i = 0; i < parts.Length; i++)
        {
            var slot = (BodySlot)r.ReadByte();
            string name = r.ReadString();
            int how = r.ReadByte();
            float health = ReadShare(r);
            parts[i] = new PartCondition(slot, name, health, (how & 1) != 0, (how & 2) != 0 ? ReadShare(r) : null);
        }
        return new Condition(parts, blood, bloodName, (flags & 1) != 0, (flags & 2) != 0, state.Length > 0 ? state : null, (flags & 4) != 0);
    }

    /// <summary>Una parte su 250: basta a una barra, e un graffio che guarisce non rimanda tutto a ogni lettura.</summary>
    static void WriteShare(BinaryWriter w, float share) => w.Write((byte)MathF.Round(Math.Clamp(share, 0, 1) * 250));

    static float ReadShare(BinaryReader r) => r.ReadByte() / 250f;
}
