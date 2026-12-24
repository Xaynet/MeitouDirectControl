using System.Diagnostics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Game;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Network;

namespace MeitouDirectControl;

/// <summary>Il giocatore guida <paramref name="Who"/> e vuole sapere del suo scontro; con <paramref name="On"/> falso non piu'. Vale anche in pausa.</summary>
sealed record WatchFight(CharacterId Who, bool On) : SimCommand, IPausedCommand;

/// <summary>
/// Chi sta attaccando davvero il personaggio controllato, e come stanno i due. Il gioco non lo pubblica per l'interfaccia, quindi lo legge un sistema del mondo, che
/// guarda soltanto: cosi' segue anche i cambi di bersaglio decisi dal gioco e sparisce appena l'attacco finisce. Il mondo puo' essere sul server di
/// un altro: come per <see cref="LootWatch"/>, richiesta e risposta passano per la rete.
/// </summary>
sealed class FightWatch
{
    /// <summary>Ogni quanto si ripete la richiesta: il mondo puo' essere stato ricaricato, o averla persa.</summary>
    const double RepeatSeconds = 2;

    static readonly HashSet<CharacterId> s_nobody = [];

    CharacterId? _asked;
    long _askedAt;
    FightView? _view;
    HashSet<CharacterId> _by = s_nobody;

    /// <summary>L'ultimo colpo subito dal personaggio seguito: <paramref name="Damage"/> in punti ferita. Ogni colpo e' un oggetto nuovo.</summary>
    public sealed record Blow(CharacterId Who, float Damage);

    public Blow? LastBlow { get; private set; }

    public static void Register(ModContext context)
    {
        context.RegisterCommand("watch-fight", new WatchCodec(), MayWatch);
        context.RegisterSnapshotExtra("watch", new ViewsCodec());
    }

    /// <summary>Il personaggio da seguire, una volta a fotogramma; null per nessuno.</summary>
    public void Follow(PlayerInterface player, CharacterId? who)
    {
        if (who == _asked && (who is null || Stopwatch.GetElapsedTime(_askedAt).TotalSeconds < RepeatSeconds)) return;
        var teller = who ?? _asked!.Value;
        (_asked, _askedAt) = (who, Stopwatch.GetTimestamp());
        player.Say(new WatchFight(teller, who is not null) { Tick = player.Session.CommandTick });
    }

    public static WatchViews? ViewsOf(WorldSnapshot snapshot)
    {
        foreach (object extra in snapshot.Extras)
            if (extra is WatchViews views) return views;
        return null;
    }

    /// <summary>Quel che e' arrivato sul personaggio seguito, una volta a fotogramma.</summary>
    public void Take(WatchViews? views)
    {
        var now = _asked is { } who ? views?.Fights.FirstOrDefault(f => f.Who == who) : null;
        if (ReferenceEquals(now, _view)) return;
        // Il primo sguardo a qualcuno non e' un colpo, nemmeno se ne ha gia' presi.
        if (now is not null && _view is { } before && before.Who == now.Who && now.Blows > before.Blows) LastBlow = new Blow(now.Who, now.Damage);
        (_view, _by) = (now, now is { By.Count: > 0 } ? [.. now.By] : s_nobody);
    }

    /// <summary>Chi sta attaccando <paramref name="who"/>.</summary>
    public IReadOnlySet<CharacterId> AttackersOf(CharacterId? who) => _view is { } view && view.Who == who ? _by : s_nobody;

    /// <summary>Come sta <paramref name="who"/>; null se non e' uno dei due seguiti o non c'e' ancora una lettura.</summary>
    public Condition? ConditionOf(CharacterId? who) =>
        who is null || _view is not { } view ? null : view.Who == who ? view.Own : view.Target == who ? view.Foe : null;

    /// <summary>Il bersaglio di <paramref name="who"/>, o null.</summary>
    public CharacterId? TargetOf(CharacterId? who) => _view is { } view && view.Who == who ? view.Target : null;

    /// <summary>Il sistema di un mondo nuovo o caricato.</summary>
    public static ITickSystem ForWorld() => new Reader();

    /// <summary>Dalla rete si segue solo un personaggio proprio.</summary>
    static bool MayWatch(World world, WatchFight watch) => world.Players.SeatOf(watch) is { } seat && seat.MayOrder(world.Characters, watch.Who);

    sealed class WatchCodec : ICommandCodec<WatchFight>
    {
        public void Write(BinaryWriter writer, WatchFight command)
        {
            LootWire.Write(writer, command.Who);
            writer.Write(command.On);
        }

        public WatchFight Read(BinaryReader reader, long tick) => new(LootWire.ReadId(reader), reader.ReadBoolean()) { Tick = tick };
    }

    sealed class ViewsCodec : ISnapshotExtraCodec<WatchViews>
    {
        public void Write(BinaryWriter writer, WatchViews extra) => WatchWire.Write(writer, extra);

        public WatchViews Read(BinaryReader reader) => WatchWire.Read(reader);
    }

    sealed class Reader : IPausedCommandHandler, ISnapshotSource
    {
        /// <summary>Sotto questi punti persi in un tick e' una ferita che peggiora, non un colpo.</summary>
        const float LeastBlow = 2;

        /// <summary>Dopo questi tick senza sentirlo piu', chi guardava se n'e' andato.</summary>
        const long ForgetTicks = 900;

        /// <summary>Un giocatore che guarda, e quel che serve per accorgersi dei colpi.</summary>
        sealed class Watcher(CharacterId who)
        {
            public CharacterId Who { get; } = who;
            public long At;
            public float? Health;
            public int Blows;
            public float Damage;
            public CharacterId? Target;
        }

        readonly SortedDictionary<int, Watcher> _watchers = [];   // per giocatore
        WatchViews? _views;

        public void Inputs(World world, IReadOnlyList<SimCommand> commands)
        {
            bool changed = false;
            foreach (var command in commands)
            {
                if (command is not WatchFight watch) continue;
                if (!watch.On) changed |= _watchers.Remove(watch.Seat);
                else
                {
                    if (!_watchers.TryGetValue(watch.Seat, out var known) || known.Who != watch.Who)
                    {
                        _watchers[watch.Seat] = known = new Watcher(watch.Who);
                        changed = true;
                    }
                    known.At = world.Tick;
                }
            }
            if (changed) Refresh(world);
        }

        public void SlowWorld(World world)
        {
            if (_watchers.Count == 0) return;
            bool changed = false;
            foreach (int seat in _watchers.Where(w => world.Tick - w.Value.At > ForgetTicks).Select(w => w.Key).ToList()) changed |= _watchers.Remove(seat);
            foreach (var watcher in _watchers.Values)
            {
                changed |= Hit(world, watcher);
                changed |= watcher.Target != TargetIn(world, watcher.Who);
            }
            // Per il resto sei volte al secondo bastano agli occhi.
            if (changed || world.Tick % 5 == 0) Refresh(world);
        }

        public object? Publish(World world) => _views;

        void Refresh(World world)
        {
            if (_watchers.Count == 0)
            {
                _views = null;
                return;
            }
            var table = world.Characters;
            var by = new Dictionary<CharacterId, List<CharacterId>>();
            foreach (var watcher in _watchers.Values) by[watcher.Who] = [];
            for (int slot = 0; slot < table.HighWater; slot++)
                if (table.Cold(slot) is { Running: { Task: CharacterTask.Attack } run } && by.TryGetValue(run.Target, out var attackers)) attackers.Add(table.IdOf(slot));

            var fights = new List<FightView>();
            var factions = new HashSet<int>();
            foreach (var watcher in _watchers.Values)
            {
                watcher.Target = TargetIn(world, watcher.Who);
                if (table.TryResolveNext(watcher.Who, out int own) && table.Cold(own) is { } cold) factions.Add(cold.Faction);
                fights.Add(new FightView(watcher.Who, watcher.Target, Look(world, watcher.Who), Look(world, watcher.Target), by[watcher.Who],
                    watcher.Blows, watcher.Damage));
            }
            _views = new WatchViews(fights, SquadWatch.Read(world, factions));
        }

        /// <summary>A ogni tick, perche' un colpo toglie tutto in una volta: e' cosi' che si distingue dal sangue perso.</summary>
        static bool Hit(World world, Watcher watcher)
        {
            if (!world.Characters.TryResolveNext(watcher.Who, out int slot) || world.Characters.Cold(slot)?.Medical is not { } medical)
            {
                watcher.Health = null;
                return false;
            }
            float health = 0;
            foreach (var part in medical.Parts) health += part.Flesh - part.Stun;
            float lost = (watcher.Health ?? health) - health;
            watcher.Health = health;
            if (lost < LeastBlow) return false;
            (watcher.Blows, watcher.Damage) = (watcher.Blows + 1, lost);
            return true;
        }

        static CharacterId? TargetIn(World world, CharacterId who) =>
            world.Characters.TryResolveNext(who, out int slot) && world.Characters.Cold(slot)?.Running is { Task: CharacterTask.Attack } run && !run.Target.IsNone
                ? run.Target : null;

        static Condition? Look(World world, CharacterId? who) =>
            who is { } id && world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { Medical: { } medical } cold
                ? Read(cold, medical) : null;

        static Condition Read(CharacterCold cold, MedicalState medical)
        {
            float faint = medical._legKoKnown ? medical.LegKoPoint : 0;
            bool chest = false;
            var parts = new List<PartCondition>(medical.Parts.Count);
            foreach (var part in medical.Parts)
            {
                var slot = SlotOf(part.Template, chest);
                chest |= slot == BodySlot.Chest;
                float health = part.MaxHp > 0 ? Math.Clamp((part.Flesh - part.Stun) / part.MaxHp, 0, 1) : 0;
                bool gone = part.Limb is LimbState.Stump or LimbState.Crushed || (part.IsLeg ? part.LegDown(faint) : part.IsDown);
                float? hold = part.IsVital ? Condition.Share(part.Flesh - part.Stun + part.Rig, faint, part.MaxHp) : null;
                parts.Add(new PartCondition(slot, NameOf(slot, part.Template.Name), health, gone, hold));
            }

            float blood = 1;
            if (cold.Race is { } race)
            {
                float full = MedicalState.BloodCapacity(race, cold.Stats?.Strength ?? 50, medical.HasStatsObject, medical.ScaleK, medical.ScaleZ);
                blood = Condition.Share(medical.Blood, medical.BloodKoBelow, full);
            }
            string? state = medical.Dead ? "Dead" : medical.Unconscious ? "Unconscious" : medical.Crawling ? "Crawling" : null;
            return new Condition(parts, blood, cold.Race is { IsRobot: true } ? "Oil" : "Blood", !medical.Dead && medical.Bleeding > 0,
                cold.Animal is not null, state, medical.Hunger < 1 && cold.Race is { HungerRate: > 0 });
        }

        /// <summary>In inglese come il resto del mod, qualunque lingua usi il gioco.</summary>
        static string NameOf(BodySlot slot, string given) => slot switch
        {
            BodySlot.Head => "Head",
            BodySlot.Chest => "Chest",
            BodySlot.Stomach => "Stomach",
            _ => given,
        };

        /// <summary>Il gioco mette sempre il petto prima dell'addome.</summary>
        static BodySlot SlotOf(BodyPartTemplate part, bool chest) => (part.Type, part.Side) switch
        {
            (BodyPartType.Head, _) => BodySlot.Head,
            (BodyPartType.Torso, _) => chest ? BodySlot.Stomach : BodySlot.Chest,
            (BodyPartType.Arm, BodySide.Left) => BodySlot.LeftArm,
            (BodyPartType.Arm, BodySide.Right) => BodySlot.RightArm,
            (BodyPartType.Leg, BodySide.Left) => BodySlot.LeftLeg,
            (BodyPartType.Leg, BodySide.Right) => BodySlot.RightLeg,
            _ => BodySlot.Other,
        };
    }
}
