using Meitou.Modding;

namespace MeitouDirectControl;

/// <summary>Le opzioni mostrate nella pagina Mods delle impostazioni.</summary>
public sealed class Settings
{
    [Setting("Sensibilita' mouse", Min = 0.1, Max = 3, Step = 0.05, SubGroup = "Visuale")]
    public float Sensitivity { get; set; } = 1f;

    [Setting("Inverti asse Y", SubGroup = "Visuale")]
    public bool InvertY { get; set; }

    [Setting("Campo visivo", Hint = "Gradi in verticale; il gioco usa 45.", Min = 35, Max = 90, Step = 1, SubGroup = "Visuale")]
    public int FieldOfView { get; set; } = 55;

    [Setting("Altezza della visuale", Hint = "In proporzione alla statura del personaggio.", Min = 0.4, Max = 1.4, Step = 0.05, SubGroup = "Visuale")]
    public float Height { get; set; } = 0.8f;

    [Setting("Distanza dalla spalla", Min = 0, Max = 12, Step = 0.5, SubGroup = "Visuale")]
    public float Shoulder { get; set; } = 5f;

    [Setting("Evita muri e terreno", Hint = "Avvicina la visuale quando qualcosa la copre.", SubGroup = "Visuale")]
    public bool Collision { get; set; } = true;

    [Setting("Segui il piano", Hint = "Negli edifici mostra il piano su cui si trova il personaggio.", SubGroup = "Visuale")]
    public bool FollowFloor { get; set; } = true;

    [Setting("Fermati al rilascio", Hint = "Ferma il personaggio appena lasci i tasti.", SubGroup = "Movimento")]
    public bool StopOnRelease { get; set; } = true;
}
