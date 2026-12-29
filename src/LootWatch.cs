using System.Diagnostics;
using System.Numerics;
using Meitou.Game;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Items;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;
using Meitou.Simulation.Trading;

namespace MeitouDirectControl;

/// <summary>
/// Il giocatore guarda con <paramref name="Who"/> un corpo (<see cref="CharacterId"/>) o una cassa (il suo id); null: non guarda piu' niente. Vale anche
/// in pausa.
/// </summary>
sealed record LookInto(CharacterId Who, object? Holder) : SimCommand, IPausedCommand;

/// <summary>
/// Il contenuto di cio' che sta sotto il mirino. Il gioco lo da' all'interfaccia solo a finestra aperta, quindi lo legge un sistema del mondo, che
/// guarda soltanto. Il mondo puo' essere sul server di un altro: la richiesta e la risposta passano per la rete come quelle del gioco.
/// </summary>
sealed class LootWatch
{
    /// <summary>Ogni quanto si ripete la richiesta: il mondo puo' essere stato ricaricato, o averla persa.</summary>
    const double RepeatSeconds = 2;

    (CharacterId Who, object Holder)? _asked;
    long _askedAt;

    public static void Register(ModContext context)
    {
        context.RegisterCommand("look-into", new LookCodec(), MayLook);
        context.RegisterSnapshotExtra("loot", new ViewsCodec());
    }

    /// <summary>Cosa guardare, una volta a fotogramma; null per niente.</summary>
    public void Follow(PlayerInterface player, CharacterId? who, object? holder)
    {
        (CharacterId, object)? wanted = who is { } id && holder is not null ? (id, holder) : null;
        // Equals e non ==: l'id di un corpo e' un oggetto nuovo a ogni lettura del mirino.
        if (Equals(wanted, _asked) && (wanted is null || Stopwatch.GetElapsedTime(_askedAt).TotalSeconds < RepeatSeconds)) return;

        var teller = wanted?.Item1 ?? _asked!.Value.Who;
        (_asked, _askedAt) = (wanted, Stopwatch.GetTimestamp());
        player.Say(new LookInto(teller, holder) { Tick = player.Session.CommandTick });
    }

    /// <summary>Il contenuto di <paramref name="holder"/>; null se non e' ancora arrivato o non si puo' aprire.</summary>
    public static LootContents? Of(WorldSnapshot snapshot, CharacterId? who, object? holder)
    {
        if (who is not { } id || holder is null) return null;
        foreach (object extra in snapshot.Extras)
            if (extra is LootViews views) return views.All.FirstOrDefault(c => c.Who == id && c.Holder.Equals(holder));
        return null;
    }

    /// <summary>Il sistema di un mondo nuovo o caricato.</summary>
    public static ITickSystem ForWorld(Action<string> log) => new Reader(log);

    /// <summary>Dalla rete si guarda solo con un personaggio proprio.</summary>
    static bool MayLook(World world, LookInto look) =>
        world.Players.SeatOf(look) is { } seat && seat.MayOrder(world.Characters, look.Who) && look.Holder is not string { Length: > 400 };

    sealed class LookCodec : ICommandCodec<LookInto>
    {
        public void Write(BinaryWriter writer, LookInto command)
        {
            LootWire.Write(writer, command.Who);
            LootWire.WriteHolder(writer, command.Holder);
        }

        public LookInto Read(BinaryReader reader, long tick) => new(LootWire.ReadId(reader), LootWire.ReadHolder(reader)) { Tick = tick };
    }

    sealed class ViewsCodec : ISnapshotExtraCodec<LootViews>
    {
        public void Write(BinaryWriter writer, LootViews extra) => LootWire.Write(writer, extra);

        public LootViews Read(BinaryReader reader) => LootWire.ReadViews(reader);
    }

    sealed class Reader(Action<string> log) : IPausedCommandHandler, ISnapshotSource
    {
        /// <summary>Dopo questi tick senza sentirlo piu', chi guardava se n'e' andato. Lontano dal doppio della ripetizione anche a gioco accelerato.</summary>
        const long ForgetTicks = 900;

        /// <summary>Oltre questa distanza non si legge niente, qualunque cosa si chieda: un po' piu' di quella a cui compare l'elenco.</summary>
        const float Reach = 100;

        readonly SortedDictionary<int, (LookInto Look, long At)> _looks = [];   // per giocatore
        LootViews? _views;
        int _refusals;
        LookInto? _refused;
        long _readAt;

        public void Inputs(World world, IReadOnlyList<SimCommand> commands)
        {
            bool changed = false;
            foreach (var command in commands)
            {
                if (command is not LookInto look) continue;
                if (look.Holder is null) changed |= _looks.Remove(look.Seat);
                else
                {
                    changed |= !_looks.TryGetValue(look.Seat, out var known) || known.Look.Who != look.Who || !look.Holder.Equals(known.Look.Holder);
                    _looks[look.Seat] = (look, world.Tick);
                }
            }
            // In pausa nessun'altra fase gira, e questi stessi comandi possono aver appena preso qualcosa.
            if (world.ApplyingPausedInputs) Refresh(world);
            else if (changed) _readAt = -1;
        }

        public void SlowWorld(World world)
        {
            // Dieci volte al secondo, e subito quando qualcuno guarda altro.
            if (_looks.Count == 0 && _views is null || _readAt >= 0 && world.Tick - _readAt is >= 0 and < 3) return;
            foreach (int seat in _looks.Where(l => world.Tick - l.Value.At > ForgetTicks).Select(l => l.Key).ToList()) _looks.Remove(seat);
            Refresh(world);
        }

        public object? Publish(World world) => _views;

        void Refresh(World world)
        {
            _readAt = world.Tick;
            var all = new List<LootContents>();
            foreach (var (look, _) in _looks.Values)
            {
                if (Read(world, look) is { } contents) all.Add(contents);
                else if (_refusals < 20 && (_refused?.Who != look.Who || !Equals(_refused.Holder, look.Holder)))
                {
                    (_refused, _refusals) = (look, _refusals + 1);
                    log($"loot: seat {look.Seat} can't see into {look.Holder} with {look.Who}: gone, locked, not lootable or too far");
                }
            }
            _views = all.Count > 0 ? new LootViews(all) : null;
        }

        static LootContents? Read(World world, LookInto look)
        {
            if (!world.Characters.TryResolveNext(look.Who, out int slot) || world.Characters.Cold(slot) is not { } self) return null;
            var contents = look.Holder switch
            {
                CharacterId body => Body(world, slot, self, look.Who, body),
                string container => Container(world, slot, self, look.Who, container),
                _ => null,
            };
            return contents is null ? null : contents with { Load = Carried(world, self) };
        }

        /// <summary>
        /// Peso e portata come li conta il gioco per la velocita' (BodySystem.EncumbranceOf), arrotondati all'etto: dalla rete non si rimanda
        /// tutto per un grammo.
        /// </summary>
        static Burden? Carried(World world, CharacterCold self)
        {
            if (self is not { Inventory: { } inventory, Stats: { } stats, Medical: { } medical } || world.SystemOf<BodySystem>()?.Constants is not { } constants) return null;
            float weight = Encumbrance.CarriedWeight(constants, world.Players.WeightOf(inventory, skipDeath: !medical.Dead), !self.Carrying.IsNone);
            float capacity = Encumbrance.Modified(Encumbrance.Capacity(constants, stats.Strength, medical.StatMultiplier(StatsEnumerated.Strength)),
                stats.CarryModifiersOrNull, stats.Terms);
            return new Burden(MathF.Round(weight, 1), MathF.Round(capacity, 1));
        }

        static bool Near(World world, int slot, Vector3 at) => Vector3.Distance(world.Characters.Next[slot].Position, at) <= Reach;

        static LootContents? Body(World world, int slot, CharacterCold self, CharacterId who, CharacterId body)
        {
            if (!world.Characters.TryResolveNext(body, out int lying) || world.Characters.Cold(lying) is not { Inventory: { } inventory } victim
                || !CarrySystem.Openable(world, lying, who) || !Near(world, slot, world.Characters.Next[lying].Position)) return null;
            return new LootContents(who, body, world.Tick, CrimeSystem.IsLootTheft(world, self, victim),
                Items(inventory.All(), item => CrimeSystem.StealChanceOf(world, slot, lying, item), item => Fits(world, self, item)));
        }

        static LootContents? Container(World world, int slot, CharacterCold self, CharacterId who, string id)
        {
            if (GroundBags.Find(world, id) is not { Contents: { } inside } box || box.Lock is { EffectivelyLocked: true }
                || world.Players.InnRentals.IsBlockedFor(id, self.Faction) || !Near(world, slot, box.Position)) return null;
            var source = StealSource.Of(box);
            float? chance = box.Owner == self.Faction ? null : CrimeSystem.StealChanceOf(world, slot, source);
            return new LootContents(who, id, world.Tick, chance is not null || CrimeSystem.TakeIsTheft(world, self.Faction, source), 
                Items(inside.Items, _ => chance, item => Fits(world, self, item)));
        }

        /// <summary>
        /// La stessa domanda che fa il gioco prima di spostare un oggetto. Rubando senza posto segnerebbe lo stesso il furto, e fino a Meitou 0.56
        /// senza dire niente. Progetti e mappe che si leggono sul posto non si spostano comunque: il perche' lo dice lui.
        /// </summary>
        static bool Fits(World world, CharacterCold self, ItemInstance item) => self.Inventory is not { } own || PlayerSystem.BecomesCats(world, self, item)
            || BlueprintReading.Pinned(world, item) || InventoryCommands.HasRoomFor(own, item, world.TakeIntoBackpack, self);

        /// <summary>Gli oggetti con il posto che hanno per il gioco; quelli bloccati addosso e gli arti restano alla finestra completa.</summary>
        static List<LootItem> Items(IEnumerable<ItemInstance> items, Func<ItemInstance, float?> chance, Func<ItemInstance, bool> fits)
        {
            var list = new List<LootItem>();
            int index = -1;
            foreach (var item in items)
            {
                index++;
                if (item.LockedOn || !InventoryCommands.IsMovableSection(item.Section)) continue;
                list.Add(new LootItem(InventoryItemView.Of(index, item), InventoryCommands.IsEquipmentSection(item.Section), chance(item), fits(item)));
            }
            return list;
        }
    }
}
