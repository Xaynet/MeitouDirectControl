using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Items;

namespace MeitouDirectControl;

/// <summary>Un oggetto che si puo' prendere; <paramref name="Chance"/> e' la probabilita' di rubarlo senza essere visti, se il gioco la da'.</summary>
sealed record LootItem(InventoryItemToken Token, string Name, int Quantity, bool Worn, float? Chance, InventoryItemView View);

/// <summary>Cosa c'e' in un corpo (<see cref="CharacterId"/>) o in una cassa (il suo id), letto al tick <paramref name="Tick"/>.</summary>
sealed record LootContents(object Holder, long Tick, bool Theft, IReadOnlyList<LootItem> Items);

/// <summary>
/// Il contenuto di cio' che sta sotto il mirino. Il gioco lo da' all'interfaccia solo a finestra aperta, quindi lo legge un sistema del mondo, che
/// guarda soltanto. Chi gioca su un server altrui non ha un mondo da leggere: li' l'elenco non compare e resta la finestra del gioco.
/// </summary>
sealed class LootWatch
{
    sealed record Wanted(CharacterId Who, object Holder);

    // Riferimenti immutabili: un thread li scrive, l'altro li legge interi.
    volatile Wanted? _wanted;
    volatile LootContents? _contents;

    /// <summary>Cosa guardare, dal thread che disegna; null per niente.</summary>
    public void Follow(CharacterId? who, object? holder)
    {
        if (who is not { } id || holder is null) _wanted = null;
        else if (_wanted is not { } now || now.Who != id || !now.Holder.Equals(holder)) _wanted = new Wanted(id, holder);
    }

    /// <summary>Il contenuto di <paramref name="holder"/>; null se non e' ancora stato letto o non si puo' aprire.</summary>
    public LootContents? Of(object? holder) => _contents is { } contents && contents.Holder.Equals(holder) ? contents : null;

    public ITickSystem ForWorld()
    {
        (_wanted, _contents) = (null, null);
        return new Reader(this);
    }

    sealed class Reader(LootWatch watch) : ITickSystem
    {
        public void SlowWorld(World world)
        {
            var wanted = watch._wanted;
            if (wanted is null)
            {
                watch._contents = null;
                return;
            }
            // Dieci volte al secondo, e subito quando si guarda altro.
            if (watch._contents is { } known && known.Holder.Equals(wanted.Holder) && world.Tick - known.Tick is >= 0 and < 3) return;
            watch._contents = Read(world, wanted);
        }

        static LootContents? Read(World world, Wanted wanted)
        {
            if (!world.Characters.TryResolveNext(wanted.Who, out int slot) || world.Characters.Cold(slot) is not { } self) return null;
            return wanted.Holder switch
            {
                CharacterId body => Body(world, slot, self, body),
                string container => Container(world, slot, self, container),
                _ => null,
            };
        }

        static LootContents? Body(World world, int slot, CharacterCold self, CharacterId body)
        {
            if (!world.Characters.TryResolveNext(body, out int lying) || world.Characters.Cold(lying) is not { Inventory: { } inventory } victim) return null;
            return new LootContents(body, world.Tick, CrimeSystem.IsLootTheft(world, self, victim),
                Items(inventory.All(), item => CrimeSystem.StealChanceOf(world, slot, lying, item)));
        }

        static LootContents? Container(World world, int slot, CharacterCold self, string id)
        {
            if (GroundBags.Find(world, id) is not { Contents: { } inside } box || box.Lock is { EffectivelyLocked: true }
                || world.Players.InnRentals.IsBlockedFor(id, self.Faction)) return null;
            var source = StealSource.Of(box);
            float? chance = box.Owner == self.Faction ? null : CrimeSystem.StealChanceOf(world, slot, source);
            return new LootContents(id, world.Tick, chance is not null || CrimeSystem.TakeIsTheft(world, self.Faction, source), Items(inside.Items, _ => chance));
        }

        /// <summary>Gli oggetti con il posto che hanno per il gioco; quelli bloccati addosso e gli arti restano alla finestra completa.</summary>
        static List<LootItem> Items(IEnumerable<ItemInstance> items, Func<ItemInstance, float?> chance)
        {
            var list = new List<LootItem>();
            int index = -1;
            foreach (var item in items)
            {
                index++;
                if (item.LockedOn || !InventoryCommands.IsMovableSection(item.Section)) continue;
                var view = InventoryItemView.Of(index, item);
                list.Add(new LootItem(InventoryItemToken.Of(view), item.ShownName(), item.Quantity,
                    InventoryCommands.IsEquipmentSection(item.Section), chance(item), view));
            }
            return list;
        }
    }
}
