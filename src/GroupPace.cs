using Meitou.Simulation;

namespace MeitouDirectControl;

/// <summary>
/// Il passo di gruppo: chi guida non va piu' forte del piu' lento che lo segue. Il gioco lo fa solo tra chi riceve insieme lo stesso ordine di
/// movimento; chi segue qualcuno resta fuori dal suo gruppo.
/// </summary>
static class GroupPace
{
    /// <summary>Uno del gruppo: la velocita' massima che ha adesso, e quanto e' lontano da chi guida.</summary>
    public readonly record struct Mover(CharacterId Who, float Speed, float Away);

    /// <summary>Piu' in la' di cosi' non si aspetta nessuno (unita' del gioco, 10 al metro).</summary>
    public const float Reach = 2000;

    /// <summary>Oltre la distanza che chi segue tiene comunque (nel gioco cresce con la velocita'), la fila si sta allungando.</summary>
    const float Slack = 60;

    /// <summary>
    /// Il piu' lento, chi guida compreso, e il limite per chi guida (null: nessuno). Con qualcuno rimasto indietro si rallenta ancora, fino a
    /// quattro quinti: la stessa misura della velocita' di gruppo del gioco. Null se non segue nessuno.
    /// </summary>
    public static (CharacterId Slowest, float? Cap)? Of(Mover leader, IEnumerable<Mover> followers)
    {
        // Chi per un momento non puo' muoversi non deve inchiodare tutti.
        var moving = followers.Where(m => m.Speed > 1 && m.Away <= Reach).ToList();
        if (moving.Count == 0) return null;
        var slowest = moving.MinBy(m => m.Speed);
        if (leader.Speed <= slowest.Speed) return (leader.Who, null);
        float behind = moving.Where(m => m.Speed <= slowest.Speed * 1.1f).Max(m => m.Away) - slowest.Speed - Slack;
        return (slowest.Who, slowest.Speed * Math.Clamp(1 - 0.001f * behind, 0.8f, 1));
    }
}
