namespace MeitouDirectControl;

/// <summary>Cosa ha chiesto il giocatore davanti all'elenco del loot.</summary>
enum LootWish { Nothing, Take, TakeAll, Actions, Window }

/// <summary>
/// La scelta nell'elenco del loot. Di norma un tocco prende e il tasto tenuto apre le altre azioni; quando e' un furto si scambiano, cosi' un
/// tocco non e' mai un reato: per rubare si tiene premuto. Conta solo una pressione cominciata con l'elenco gia' in vista.
/// </summary>
sealed class LootPick
{
    /// <summary>Oltre questi secondi la pressione non e' piu' un tocco.</summary>
    public const float TapSeconds = 0.3f;

    /// <summary>Il valore di una pila; null se l'oggetto non ha un prezzo o non vale niente.</summary>
    public static long? StackValue(int? each, int quantity) => each is > 0 and var one ? (long)one * Math.Max(1, quantity) : null;

    /// <summary>I soldi come li scrive il gioco.</summary>
    public static string Money(long cats) => "c." + cats.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// L'elenco e' gia' quello di dopo l'ultima presa. Prima no: gli stessi posti possono essere di altri oggetti. Un elenco
    /// letto dopo (<paramref name="later"/>) basta solo nel mondo di questo gioco (<paramref name="local"/>): dalla rete la presa puo' essere ancora in viaggio.
    /// </summary>
    public static bool Settled(bool changed, bool local, bool later, double seconds) => changed || local && later || seconds >= AnswerSeconds;

    /// <summary>Quanto si aspetta che il gioco risponda a una presa, che puo' anche non cambiare niente.</summary>
    const double AnswerSeconds = 1;

    enum Button { None, One, All, Window }

    Button _button;
    bool _oneWas = true, _allWas = true, _windowWas = true;
    float _held, _scroll;

    public int Selected { get; private set; }

    /// <summary>Quanto manca al furto, da 0 a 1; zero se non se ne sta facendo uno.</summary>
    public float Progress { get; private set; }

    public bool Pressing => _button != Button.None;

    /// <summary>La rotella: verso l'alto sale. Gli scatti parziali si sommano.</summary>
    public void Wheel(float steps, int count)
    {
        _scroll -= steps;
        int whole = (int)_scroll;
        _scroll -= whole;
        int next = Math.Clamp(Selected + whole, 0, Math.Max(0, count - 1));
        if (next != Selected && _button == Button.One) Drop();   // la conferma vale per la voce su cui e' cominciata
        Selected = next;
    }

    /// <summary>L'elenco si e' accorciato: la scelta resta dov'era, o sull'ultima voce.</summary>
    public void Fit(int count) => Selected = Math.Clamp(Selected, 0, Math.Max(0, count - 1));

    /// <summary>Una volta a fotogramma con lo stato dei tre tasti. <paramref name="window"/> chiede la finestra del gioco.</summary>
    public LootWish Update(bool one, bool all, bool theft, float dt, bool window = false)
    {
        bool oneFell = one && !_oneWas, allFell = all && !_allWas, windowFell = window && !_windowWas;
        (_oneWas, _allWas, _windowWas) = (one, all, window);
        if (_button == Button.None)
        {
            if (oneFell || allFell || windowFell) (_button, _held) = (oneFell ? Button.One : allFell ? Button.All : Button.Window, 0);
            return LootWish.Nothing;
        }

        bool down = _button switch { Button.One => one, Button.All => all, _ => window }, single = _button == Button.One;
        var asked = _button switch { Button.One => LootWish.Take, Button.All => LootWish.TakeAll, _ => LootWish.Window };
        if (down) _held += dt;
        Progress = theft ? Math.Clamp(_held / ActionList.HoldSeconds, 0, 1) : 0;
        if (theft)
        {
            if (down) return _held < ActionList.HoldSeconds ? LootWish.Nothing : Done(asked);
            return Done(single && _held < TapSeconds ? LootWish.Actions : LootWish.Nothing);
        }
        if (down) return single && _held >= TapSeconds ? Done(LootWish.Actions) : LootWish.Nothing;
        return Done(asked);
    }

    LootWish Done(LootWish wish)
    {
        Drop();
        return wish;
    }

    void Drop() => (_button, _held, Progress) = (Button.None, 0, 0);
}
