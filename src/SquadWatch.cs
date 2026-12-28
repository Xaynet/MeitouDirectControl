using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.FirstAid;

namespace MeitouDirectControl;

/// <summary>
/// Chi segue chi, e chi puo' curare, tra i personaggi del giocatore. Il gioco non lo da' all'interfaccia: lo legge <see cref="FightWatch"/>
/// insieme agli scontri, anche sul server di un altro.
/// </summary>
sealed class SquadWatch
{
    static readonly Dictionary<CharacterId, MateState> s_none = [];

    IReadOnlyDictionary<CharacterId, MateState> _mates = s_none;

    public void Take(WatchViews? views) => _mates = views?.Mates ?? s_none;

    public Stance? Of(CharacterId who) => StateOf(who)?.Stance;

    /// <summary>Null se non e' ancora arrivato: allora decide il gioco.</summary>
    public MateState? StateOf(CharacterId who) => _mates.GetValueOrDefault(who);

    /// <summary>Dal mondo: i personaggi dei giocatori nelle fazioni <paramref name="factions"/>.</summary>
    public static Dictionary<CharacterId, MateState> Read(World world, HashSet<int> factions)
    {
        var mates = new Dictionary<CharacterId, MateState>();
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
            if (table.Cold(slot) is { IsPlayer: true } cold && factions.Contains(cold.Faction))
                mates[table.IdOf(slot)] = new(Read(cold), FirstAidSystem.MedkitAtHand(cold), cold.Medical is { Crawling: true },
                    cold.OrderQueue.Front is { } front && Follows(front.Row),
                    // A cinquantesimi: per la barra di un compagno basta, e in rete non si rimanda tutto mentre guarisce.
                    MathF.Round(FightWatch.HoldOf(cold) * 50) / 50);
        return mates;
    }

    static Stance? Read(CharacterCold cold)
    {
        foreach (var order in cold.OrderQueue)
            if (Follows(order.Row) && !order.Target.IsNone) return new(order.Target, order.Row == TaskType.Bodyguard, false);
        foreach (var job in cold.Jobs)
            if (Follows(job.Type) && !job.Character.IsNone) return new(job.Character, job.Type == TaskType.Bodyguard, true);
        return null;
    }

    static bool Follows(TaskType row) => row is TaskType.StayCloseToTarget or TaskType.Bodyguard;
}
