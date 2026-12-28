namespace MeitouDirectControl;

/// <summary>Quanto e' urgente guardare un compagno; l'ordine e' quello delle righe.</summary>
enum MateGrade { Down, Bad, Hurt, Well, Far }

/// <summary>
/// Cio' che si sa di un compagno. <paramref name="Hold"/>: quanto manca perche' svenga (1 niente di fatto, 0 si sviene); <paramref name="Ko"/>: i
/// secondi al risveglio, zero se il gioco non li sa.
/// </summary>
readonly record struct MateSigns(float Hold, bool Down = false, bool PlayingDead = false, bool Carried = false, bool Eaten = false, bool Crawling = false,
    bool Bleeding = false, bool Starving = false, bool Fighting = false, float Ko = 0);

/// <summary>La riga di un compagno nel riquadro: cosa scrivere, quanto riempire la barra, quanto e' urgente.</summary>
readonly record struct MateCard(string Note, float Share, MateGrade Grade)
{
    /// <summary>Di chi e' lontano, in rete, il server non manda piu' niente: meglio dirlo che lasciare un valore vecchio.</summary>
    public static readonly MateCard Far = new("Far away", 0, MateGrade.Far);

    public static MateCard Of(in MateSigns s)
    {
        float hold = Math.Clamp(s.Hold, 0, 1);
        if (s.Eaten) return new("Being eaten", s.Down ? 0 : hold, MateGrade.Down);
        if (s.PlayingDead) return new("Playing dead", hold, MateGrade.Down);
        if (s.Down) return new(s.Carried ? "Carried" : s.Ko >= 1 ? $"Down  {Clock(s.Ko)}" : "Down", 0, MateGrade.Down);

        string note = s.Bleeding ? "Bleeding" : s.Crawling ? "Crippled" : s.Starving ? "Starving" : s.Fighting ? "Fighting" : "";
        bool bad = s.Bleeding || s.Crawling || s.Starving || hold < 0.3f;
        return new(note, hold, bad ? MateGrade.Bad : hold < 0.95f || s.Fighting ? MateGrade.Hurt : MateGrade.Well);
    }

    static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
}
