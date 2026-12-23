using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;

namespace MeitouDirectControl;

/// <summary>
/// Chi sta attaccando davvero il personaggio controllato, e come stanno i due. Il gioco non lo pubblica per l'interfaccia, quindi lo legge un sistema del mondo, che
/// guarda soltanto: cosi' segue anche i cambi di bersaglio decisi dal gioco e sparisce appena l'attacco finisce.
/// </summary>
sealed class FightWatch
{
    sealed record Fight(CharacterId Who, CharacterId Target);

    // Riferimenti immutabili: un thread li scrive, l'altro li legge interi.
    volatile Fight? _fight;
    volatile object? _who;
    volatile Reading? _own, _foe;
    volatile Assault? _assault;
    volatile Blow? _blow;

    /// <summary>L'ultimo colpo subito dal personaggio seguito: <paramref name="Damage"/> in punti ferita. Ogni colpo e' un oggetto nuovo.</summary>
    public sealed record Blow(CharacterId Who, float Damage);

    public Blow? LastBlow => _blow;

    sealed record Assault(CharacterId On, HashSet<CharacterId> By);

    static readonly HashSet<CharacterId> s_nobody = [];

    /// <summary>Chi sta attaccando <paramref name="who"/>; l'insieme non cambia piu' dopo essere stato pubblicato.</summary>
    public IReadOnlySet<CharacterId> AttackersOf(CharacterId? who) => _assault is { } assault && assault.On == who ? assault.By : s_nobody;

    sealed record Reading(CharacterId Who, Condition Condition);

    /// <summary>Come sta <paramref name="who"/>; null se non e' uno dei due seguiti o non c'e' ancora una lettura.</summary>
    public Condition? ConditionOf(CharacterId? who) =>
        _own is { } own && own.Who == who ? own.Condition : _foe is { } foe && foe.Who == who ? foe.Condition : null;

    /// <summary>Il personaggio da seguire, dal thread che disegna.</summary>
    public void Follow(CharacterId? who)
    {
        if (who is not { } id) _who = null;
        else if (_who is not CharacterId known || known != id) _who = id;
    }

    /// <summary>Il bersaglio di <paramref name="who"/>, o null.</summary>
    public CharacterId? TargetOf(CharacterId? who) => _fight is { } fight && fight.Who == who ? fight.Target : null;

    /// <summary>Il sistema di un mondo nuovo o caricato.</summary>
    public ITickSystem ForWorld()
    {
        (_fight, _own, _foe, _assault, _blow) = (null, null, null, null, null);
        return new Reader(this);
    }

    sealed class Reader(FightWatch watch) : ITickSystem
    {
        /// <summary>Sotto questi punti persi in un tick e' una ferita che peggiora, non un colpo.</summary>
        const float LeastBlow = 2;

        (CharacterId Who, float Health)? _before;

        public void SlowWorld(World world)
        {
            WatchBlows(world);
            var now = Read(world);
            bool changed = now != watch._fight;
            if (changed) watch._fight = now;

            // Sei volte al secondo bastano agli occhi.
            if (!changed && world.Tick % 5 != 0) return;
            watch._own = Look(world, watch._who as CharacterId?);
            watch._foe = Look(world, now?.Target);
            watch._assault = Attackers(world, watch._who as CharacterId?);
        }

        /// <summary>A ogni tick, perche' un colpo toglie tutto in una volta: e' cosi' che si distingue dal sangue perso.</summary>
        void WatchBlows(World world)
        {
            if (watch._who is not CharacterId who || !world.Characters.TryResolveNext(who, out int slot)
                || world.Characters.Cold(slot)?.Medical is not { } medical)
            {
                _before = null;
                return;
            }
            float health = 0;
            foreach (var part in medical.Parts) health += part.Flesh - part.Stun;
            if (_before is { } before && before.Who == who && before.Health - health >= LeastBlow) watch._blow = new Blow(who, before.Health - health);
            _before = (who, health);
        }

        static Assault? Attackers(World world, CharacterId? who)
        {
            if (who is not { } id) return null;
            var table = world.Characters;
            var by = new HashSet<CharacterId>();
            for (int slot = 0; slot < table.HighWater; slot++)
                if (table.Cold(slot) is { Running: { Task: CharacterTask.Attack } run } && run.Target == id) by.Add(table.IdOf(slot));
            return new Assault(id, by);
        }

        static Reading? Look(World world, CharacterId? who)
        {
            if (who is not { } id || !world.Characters.TryResolveNext(id, out int slot)) return null;
            return world.Characters.Cold(slot) is { Medical: { } medical } cold ? new Reading(id, Read(cold, medical)) : null;
        }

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

        Fight? Read(World world)
        {
            if (watch._who is not CharacterId who || !world.Characters.TryResolveNext(who, out int slot)) return null;
            return world.Characters.Cold(slot)?.Running is { Task: CharacterTask.Attack } run && !run.Target.IsNone
                ? new Fight(who, run.Target) : null;
        }
    }
}
