using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.FirstAid;

namespace MeitouDirectControl;

/// <summary>Chi segue un compagno, anche se prima deve finire altro; con <paramref name="Job"/> e' un lavoro fisso, che riprende da solo.</summary>
sealed record Stance(CharacterId Of, bool Guard, bool Job);

/// <summary>Un personaggio del giocatore: chi segue, se ha un kit per curare e se striscia (allora non puo' portare nessuno); <paramref name="Follows"/>: seguire e' cio' che fa adesso.</summary>
sealed record MateState(Stance? Stance, bool Kit, bool Crawling, bool Follows);

/// <summary>
/// Chi segue chi, e chi puo' curare, tra i personaggi del giocatore. Il gioco non lo pubblica per l'interfaccia, quindi lo legge un sistema del mondo, che guarda
/// soltanto. Sul server di un altro non c'e' un mondo da leggere: gli ordini valgono lo stesso, ma dopo un attacco il compagno non torna da solo.
/// </summary>
sealed class SquadWatch
{
    static readonly Dictionary<CharacterId, MateState> s_none = [];

    // Pubblicato intero e mai piu' cambiato: un thread lo scrive, l'altro lo legge.
    volatile Dictionary<CharacterId, MateState> _mates = s_none;

    public Stance? Of(CharacterId who) => StateOf(who)?.Stance;

    /// <summary>Null se non si puo' leggere: allora decide il gioco.</summary>
    public MateState? StateOf(CharacterId who) => _mates.GetValueOrDefault(who);

    public ITickSystem ForWorld()
    {
        _mates = s_none;
        return new Reader(this);
    }

    sealed class Reader(SquadWatch watch) : ITickSystem
    {
        public void SlowWorld(World world)
        {
            if (world.Tick % 5 != 0) return;
            var mates = new Dictionary<CharacterId, MateState>();
            var table = world.Characters;
            for (int slot = 0; slot < table.HighWater; slot++)
                if (table.Cold(slot) is { IsPlayer: true } cold)
                    mates[table.IdOf(slot)] = new(Read(cold), FirstAidSystem.MedkitAtHand(cold), cold.Medical is { Crawling: true },
                        cold.OrderQueue.Front is { } front && Follows(front.Row));
            watch._mates = mates;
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
}
