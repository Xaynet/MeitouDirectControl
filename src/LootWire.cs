using Meitou.Localisation;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace MeitouDirectControl;

/// <summary>Un oggetto che si puo' prendere; <paramref name="Chance"/> e' la probabilita' di rubarlo senza essere visti, se il gioco la da'.
/// <paramref name="Fits"/>: chi guarda ha posto per almeno uno.</summary>
sealed record LootItem(InventoryItemView View, bool Worn, float? Chance, bool Fits = true)
{
    public InventoryItemToken Token { get; } = InventoryItemToken.Of(View);

    /// <summary>Il nome nella lingua di chi guarda, che in multiplayer non e' per forza quella del server.</summary>
    public string Name { get; } = ShownText.Record(View.Record, View.Name, ShownText.RecordName, View.Tags);

    public int Quantity => View.Quantity;
}

/// <summary>
/// Cosa <paramref name="Who"/> vede in un corpo (<see cref="CharacterId"/>) o in una cassa (il suo id). <paramref name="Tick"/> e' il momento della
/// lettura; non viaggia in rete, dove i byte uguali non vanno rimandati.
/// </summary>
sealed record LootContents(CharacterId Who, object Holder, long Tick, bool Theft, IReadOnlyList<LootItem> Items)
{
    /// <summary>Quanto porta adesso <see cref="Who"/>; null se il gioco non lo sa.</summary>
    public Burden? Load { get; init; }
}

/// <summary>I contenuti che i giocatori stanno guardando, pubblicati con il mondo.</summary>
sealed record LootViews(IReadOnlyList<LootContents> All);

/// <summary>Come i contenuti e le richieste passano dal server ai giocatori e ritorno.</summary>
static class LootWire
{
    public static void Write(BinaryWriter w, CharacterId id)
    {
        w.Write(id.Slot);
        w.Write(id.Generation);
    }

    public static CharacterId ReadId(BinaryReader r) => new(r.ReadInt32(), r.ReadInt32());

    /// <summary>Un corpo, una cassa o (null) niente.</summary>
    public static void WriteHolder(BinaryWriter w, object? holder)
    {
        w.Write((byte)(holder switch { CharacterId => 1, string => 2, _ => 0 }));
        if (holder is CharacterId body) Write(w, body);
        else if (holder is string container) w.Write(container);
    }

    public static object? ReadHolder(BinaryReader r) => r.ReadByte() switch
    {
        0 => null,
        1 => ReadId(r),
        2 => r.ReadString(),
        _ => throw new InvalidDataException("unknown loot holder"),
    };

    public static void Write(BinaryWriter w, LootViews views)
    {
        w.Write(views.All.Count);
        foreach (var contents in views.All)
        {
            Write(w, contents.Who);
            WriteHolder(w, contents.Holder);
            w.Write(contents.Theft);
            w.Write(contents.Load is not null);
            if (contents.Load is { } load)
            {
                w.Write(load.Weight);
                w.Write(load.Capacity);
            }
            w.Write(contents.Items.Count);
            foreach (var item in contents.Items) Write(w, item);
        }
    }

    public static LootViews ReadViews(BinaryReader r)
    {
        var all = new List<LootContents>();
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var who = ReadId(r);
            object holder = ReadHolder(r) ?? throw new InvalidDataException("loot of nothing");
            bool theft = r.ReadBoolean();
            Burden? load = r.ReadBoolean() ? new Burden(r.ReadSingle(), r.ReadSingle()) : null;
            var items = new List<LootItem>();
            for (int count = r.ReadInt32(); count > 0; count--) items.Add(ReadItem(r));
            all.Add(new LootContents(who, holder, 0, theft, items) { Load = load });
        }
        return new LootViews(all);
    }

    /// <summary>Quel che serve per riconoscere l'oggetto, disegnarlo e dargli un prezzo.</summary>
    static void Write(BinaryWriter w, LootItem item)
    {
        var v = item.View;
        w.Write(v.Index);
        w.Write(v.Record);
        w.Write(v.Name);
        w.Write(v.Section);
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Width);
        w.Write(v.Height);
        w.Write(v.Quantity);
        w.Write(v.Weight);
        w.Write(v.Quality);
        w.Write(v.Material);
        w.Write(v.Colour);
        w.Write((byte)(v.DyeEnabled switch { null => 0, false => 1, _ => 2 }));
        w.Write(v.Company);
        w.Write(v.ModTag);
        w.Write(v.Tags);
        w.Write(v.Level);
        w.Write(v.Charges);
        w.Write(v.MaxCharges);
        w.Write(v.Unique);
        w.Write(v.BagItems);
        w.Write(item.Worn);
        w.Write(item.Chance ?? -1);
        w.Write(item.Fits);
    }

    static LootItem ReadItem(BinaryReader r)
    {
        var view = new InventoryItemView(r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(),
            r.ReadInt32(), r.ReadInt32(), r.ReadSingle(), r.ReadSingle())
        {
            // Nell'ordine in cui sono scritti: gli inizializzatori si eseguono in ordine.
            Material = r.ReadString(),
            Colour = r.ReadString(),
            DyeEnabled = r.ReadByte() switch { 0 => null, 1 => false, _ => true },
            Company = r.ReadString(),
            ModTag = r.ReadString(),
            Tags = r.ReadString(),
            Level = r.ReadInt32(),
            Charges = r.ReadSingle(),
            MaxCharges = r.ReadSingle(),
            Unique = r.ReadBoolean(),
            BagItems = r.ReadInt32(),
        };
        bool worn = r.ReadBoolean();
        float chance = r.ReadSingle();
        return new LootItem(view, worn, chance < 0 ? null : chance, r.ReadBoolean());
    }
}
