using System.Diagnostics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Game;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Network;

namespace MeitouDirectControl;

/// <summary>
/// Il giocatore guida <paramref name="Who"/> e vuole sapere del suo scontro; con <paramref name="On"/> falso non piu'. <paramref name="Group"/> e'
/// il suo gruppo, per la velocita' di gruppo: vuoto, chiunque lo segua. Vale anche in pausa.
/// </summary>
sealed record WatchFight(CharacterId Who, bool On, IReadOnlyList<CharacterId> Group) : SimCommand, IPausedCommand;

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
    IReadOnlyList<CharacterId> _group = [];
    long _askedAt;
    FightView? _view;
    HashSet<CharacterId> _by = s_nobody;

    /// <summary>L'ultimo colpo subito dal personaggio seguito: <paramref name="Damage"/> in punti ferita. Ogni colpo e' un oggetto nuovo.</summary>
    public sealed record Blow(CharacterId Who, float Damage);

    public Blow? LastBlow { get; private set; }

    /// <summary>Quando il bersaglio ha preso l'ultimo colpo, da chiunque; zero se mai.</summary>
    public long LandedAt { get; private set; }

    public static void Register(ModContext context)
    {
        context.RegisterCommand("watch-fight", new WatchCodec(), MayWatch);
        context.RegisterSnapshotExtra("watch", new ViewsCodec());
    }

    /// <summary>Chi detta il passo di gruppo a chi si guida, che puo' essere lui stesso; null se non lo segue nessuno.</summary>
    public CharacterId? Slowest => _view?.Slowest;

    /// <summary>Il personaggio da seguire e il suo gruppo, una volta a fotogramma; null per nessuno.</summary>
    public void Follow(PlayerInterface player, CharacterId? who, IReadOnlyList<CharacterId> group)
    {
        if (who == _asked && ReferenceEquals(group, _group) && (who is null || Stopwatch.GetElapsedTime(_askedAt).TotalSeconds < RepeatSeconds)) return;
        var teller = who ?? _asked!.Value;
        (_asked, _askedAt, _group) = (who, Stopwatch.GetTimestamp(), group);
        player.Say(new WatchFight(teller, who is not null, group) { Tick = player.Session.CommandTick });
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
        if (now is not null && _view is { } old && old.Who == now.Who && now.Landed > old.Landed) LandedAt = Stopwatch.GetTimestamp();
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
            WatchWire.WriteIds(writer, command.Group);
        }

        public WatchFight Read(BinaryReader reader, long tick) => new(LootWire.ReadId(reader), reader.ReadBoolean(), WatchWire.ReadIds(reader)) { Tick = tick };
    }

    sealed class ViewsCodec : ISnapshotExtraCodec<WatchViews>
    {
        public void Write(BinaryWriter writer, WatchViews extra) => WatchWire.Write(writer, extra);

        public WatchViews Read(BinaryReader reader) => WatchWire.Read(reader);
    }

    /// <summary>Quanto manca perche' svenga, senza sapere per colpa di cosa.</summary>
    public static float HoldOf(CharacterCold cold)
    {
        if (cold.Medical is not { } medical) return 1;
        float faint = FaintOf(medical), least = BloodHold(cold, medical);
        foreach (var part in medical.Parts)
            if (part.IsVital) least = MathF.Min(least, PartHold(part, faint));
        return least;
    }

    static float FaintOf(MedicalState medical) => medical._legKoKnown ? medical.LegKoPoint : 0;

    static float PartHold(HealthPart part, float faint) => Condition.Share(part.Flesh - part.Stun + part.Rig, faint, part.MaxHp);

    static float BloodHold(CharacterCold cold, MedicalState medical) => cold.Race is { } race
        ? Condition.Share(medical.Blood, medical.BloodKoBelow,
            MedicalState.BloodCapacity(race, cold.Stats?.Strength ?? 50, medical.HasStatsObject, medical.ScaleK, medical.ScaleZ)) : 1;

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
            public float? TargetHealth;
            public int Landed;
            public IReadOnlyList<CharacterId> Group = [];
        }

        /// <summary>Il nome del limite di velocita' tra quelli dei mod.</summary>
        const string CapKey = "MeitouDirectControl.pace";

        readonly SortedDictionary<int, Watcher> _watchers = [];   // per giocatore
        readonly HashSet<CharacterId> _capped = [];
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
                    if (!known.Group.SequenceEqual(watch.Group))
                    {
                        known.Group = watch.Group;
                        changed = true;
                    }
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
                changed |= Land(world, watcher);   // prima di guardare il bersaglio: il colpo che lo stende chiude anche l'attacco
                changed |= watcher.Target != TargetIn(world, watcher.Who);
            }
            // Per il resto sei volte al secondo bastano agli occhi.
            if (changed || world.Tick % 5 == 0) Refresh(world);
        }

        public object? Publish(World world) => _views;

        void Refresh(World world)
        {
            var slowest = KeepPace(world);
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
                var target = TargetIn(world, watcher.Who);
                if (target != watcher.Target) (watcher.Target, watcher.TargetHealth) = (target, null);
                if (table.TryResolveNext(watcher.Who, out int own) && table.Cold(own) is { } cold) factions.Add(cold.Faction);
                fights.Add(new FightView(watcher.Who, watcher.Target, Look(world, watcher.Who), Look(world, watcher.Target), by[watcher.Who],
                    watcher.Blows, watcher.Damage, slowest.GetValueOrDefault(watcher), watcher.Landed));
            }
            _views = new WatchViews(fights, SquadWatch.Read(world, factions));
        }

        /// <summary>
        /// Con la velocita' di gruppo tiene chi si guida al passo del piu' lento che lo segue; in combattimento il gioco ignora il limite. Dice chi e'
        /// il piu' lento anche con le altre velocita'.
        /// </summary>
        Dictionary<Watcher, CharacterId?> KeepPace(World world)
        {
            var table = world.Characters;
            var slowest = new Dictionary<Watcher, CharacterId?>();
            var held = new HashSet<CharacterId>();
            foreach (var watcher in _watchers.Values)
            {
                if (!table.TryResolveNext(watcher.Who, out int own) || table.Cold(own) is not { } cold) continue;
                var at = table.Next[own].Position;
                var followers = new List<GroupPace.Mover>();
                for (int slot = 0; slot < table.HighWater; slot++)
                    if (table.Cold(slot) is { IsPlayer: true, InCombat: false, Running: { Task: CharacterTask.Follow } run } mate && run.Target == watcher.Who
                        && mate.Medical is not ({ Incapacitated: true } or { Crawling: true }) && mate.CarriedBy.IsNone
                        && table.IdOf(slot) is var id && (watcher.Group.Count == 0 || watcher.Group.Contains(id)))
                        followers.Add(new(id, table.Next[slot].MaxSpeed, System.Numerics.Vector3.Distance(table.Next[slot].Position, at)));
                if (GroupPace.Of(new(watcher.Who, table.Next[own].MaxSpeed, 0), followers) is not { } pace) continue;
                slowest[watcher] = pace.Slowest;
                if (cold.RunSpeed != SpeedMode.Group || pace.Cap is not { } cap) continue;
                cold.SpeedCaps.Set(CapKey, cap);
                held.Add(watcher.Who);
            }
            foreach (var id in _capped)
                if (!held.Contains(id) && table.TryResolveNext(id, out int slot)) table.Cold(slot)?.SpeedCaps.Remove(CapKey);
            _capped.Clear();
            _capped.UnionWith(held);
            return slowest;
        }

        /// <summary>A ogni tick, perche' un colpo toglie tutto in una volta: e' cosi' che si distingue dal sangue perso.</summary>
        static bool Hit(World world, Watcher watcher)
        {
            float lost = Lost(world, watcher.Who, ref watcher.Health);
            if (lost < LeastBlow) return false;
            (watcher.Blows, watcher.Damage) = (watcher.Blows + 1, lost);
            return true;
        }

        static bool Land(World world, Watcher watcher)
        {
            if (watcher.Target is not { } target || Lost(world, target, ref watcher.TargetHealth) < LeastBlow) return false;
            watcher.Landed++;
            return true;
        }

        /// <summary>I punti ferita persi dall'ultima lettura; zero alla prima.</summary>
        static float Lost(World world, CharacterId who, ref float? known)
        {
            if (!world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot)?.Medical is not { } medical)
            {
                known = null;
                return 0;
            }
            float health = 0;
            foreach (var part in medical.Parts) health += part.Flesh - part.Stun;
            float lost = (known ?? health) - health;
            known = health;
            return lost;
        }

        static CharacterId? TargetIn(World world, CharacterId who) =>
            world.Characters.TryResolveNext(who, out int slot) && world.Characters.Cold(slot)?.Running is { Task: CharacterTask.Attack } run && !run.Target.IsNone
                ? run.Target : null;

        static Condition? Look(World world, CharacterId? who) =>
            who is { } id && world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { Medical: { } medical } cold
                ? Read(cold, medical) : null;

        static Condition Read(CharacterCold cold, MedicalState medical)
        {
            float faint = FaintOf(medical);
            bool chest = false;
            var parts = new List<PartCondition>(medical.Parts.Count);
            foreach (var part in medical.Parts)
            {
                var slot = SlotOf(part.Template, chest);
                chest |= slot == BodySlot.Chest;
                float health = part.MaxHp > 0 ? Math.Clamp((part.Flesh - part.Stun) / part.MaxHp, 0, 1) : 0;
                bool gone = part.Limb is LimbState.Stump or LimbState.Crushed || (part.IsLeg ? part.LegDown(faint) : part.IsDown);
                float? hold = part.IsVital ? PartHold(part, faint) : null;
                parts.Add(new PartCondition(slot, NameOf(slot, part.Template.Name), health, gone, hold));
            }

            string? state = medical.Dead ? "Dead" : medical.Unconscious ? "Unconscious" : medical.Crawling ? "Crawling" : null;
            return new Condition(parts, BloodHold(cold, medical), cold.Race is { IsRobot: true } ? "Oil" : "Blood", !medical.Dead && medical.Bleeding > 0,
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
