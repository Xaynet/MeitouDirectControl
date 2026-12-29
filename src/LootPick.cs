namespace MeitouDirectControl;

/// <summary>Cosa ha chiesto il giocatore davanti all'elenco del loot.</summary>
enum LootWish { Nothing, Take, TakeAll, Actions, Window }

/// <summary>Quanto conviene un oggetto per il posto che occupa, dal peggiore al migliore.</summary>
enum LootWorth { Poor, Low, Fair, Good, Great }

/// <summary>
/// La scelta nell'elenco del loot. Ogni tasto fa sempre la stessa cosa: prendi, prendi tutto, apri la finestra, altre azioni. Un furto non cambia i
/// tasti, chiede solo di tenere premuti i primi tre: un tocco non e' mai un reato. Conta solo una pressione cominciata con l'elenco gia' in vista.
/// </summary>
sealed class LootPick
{
    /// <summary>Per quanto si ricorda che il tasto va tenuto premuto.</summary>
    const float ReminderSeconds = 1.2f;

    /// <summary>Sotto questo peso non vale la pena di farlo notare; sopra conta quanto rende ogni chilo.</summary>
    const float HeavyKg = 5;

    /// <summary>Il valore per casella e per chilo; il secondo e' null se non pesa.</summary>
    public static (float Cell, float? Kg) Rates(long value, int width, int height, float weight) =>
        (value / (float)Math.Max(1, width * height), weight > 0.05f ? value / weight : null);

    /// <summary>
    /// Il livello di un oggetto: conviene da <paramref name="good"/> monete a casella, e le altre soglie sono un quinto, il triplo e dieci volte
    /// tanto. Chi pesa troppo per quello che vale scende di un livello.
    /// </summary>
    public static LootWorth Worth(float cell, float good, bool heavy = false)
    {
        var worth = cell >= good * 10 ? LootWorth.Great : cell >= good * 3 ? LootWorth.Good : cell >= good ? LootWorth.Fair
            : cell * 5 >= good ? LootWorth.Low : LootWorth.Poor;
        return heavy && worth > LootWorth.Poor ? worth - 1 : worth;
    }

    /// <summary>Pesa molto per quello che vale.</summary>
    public static bool Heavy(float weight, float? perKg, float good) => weight >= HeavyKg && perKg is { } rate && rate * 2 < good;

    /// <summary>Un numero corto: con un decimale solo sotto dieci.</summary>
    public static string Short(float n) => n.ToString(n < 10 ? "0.#" : "#,0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Il valore di una pila; null se l'oggetto non ha un prezzo o non vale niente.</summary>
    public static long? StackValue(int? each, int quantity) => each is > 0 and var one ? (long)one * Math.Max(1, quantity) : null;

    /// <summary>I soldi come li scrive il gioco.</summary>
    public static string Money(long cats) => "c." + cats.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// L'elenco e' gia' quello di dopo l'ultima presa. Prima no: gli stessi posti possono essere di altri oggetti. Un elenco
    /// letto dopo (<paramref name="later"/>) basta solo nel mondo di questo gioco (<paramref name="local"/>): dalla rete la presa puo' essere ancora in viaggio.
    /// </summary>
    public static bool Settled(bool changed, bool local, bool later, double seconds) => changed || local && later || seconds >= AnswerSeconds;

    /// <summary>
    /// Il gioco ha risposto e non ha dato niente: nel mondo di questo gioco si vede dopo qualche tick (l'elenco si rilegge ogni tre), dalla rete si
    /// aspetta il tempo intero.
    /// </summary>
    public static bool Refused(bool changed, bool local, long ticks, double seconds) => !changed && (local && ticks > 4 || seconds >= AnswerSeconds);

    /// <summary>Quanto si aspetta che il gioco risponda a una presa, che puo' anche non cambiare niente.</summary>
    const double AnswerSeconds = 1;

    enum Button { None, One, All, Window, More }

    Button _button;
    bool _oneWas = true, _allWas = true, _windowWas = true, _moreWas = true;
    float _held, _scroll, _reminder;

    public int Selected { get; private set; }

    /// <summary>Quanto manca al furto, da 0 a 1; zero se non se ne sta facendo uno.</summary>
    public float Progress { get; private set; }

    /// <summary>Si e' appena toccato un tasto che per un furto va tenuto.</summary>
    public bool Reminds => _reminder > 0;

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

    /// <summary>Una volta a fotogramma con lo stato dei tasti: prendi, prendi tutto, apri la finestra, altre azioni.</summary>
    public LootWish Update(bool one, bool all, bool theft, float dt, bool window = false, bool more = false)
    {
        bool oneFell = one && !_oneWas, allFell = all && !_allWas, windowFell = window && !_windowWas, moreFell = more && !_moreWas;
        (_oneWas, _allWas, _windowWas, _moreWas) = (one, all, window, more);
        _reminder = theft ? MathF.Max(0, _reminder - dt) : 0;
        if (_button == Button.None)
        {
            if (oneFell || allFell || windowFell || moreFell)
                (_button, _held) = (oneFell ? Button.One : allFell ? Button.All : windowFell ? Button.Window : Button.More, 0);
            return LootWish.Nothing;
        }

        var (down, asked) = _button switch
        {
            Button.One => (one, LootWish.Take),
            Button.All => (all, LootWish.TakeAll),
            Button.Window => (window, LootWish.Window),
            _ => (more, LootWish.Actions),
        };
        bool hold = theft && _button != Button.More;
        if (down) _held += dt;
        Progress = hold ? Math.Clamp(_held / ActionList.HoldSeconds, 0, 1) : 0;
        // Tenere premuto vale sempre, anche dove basterebbe un tocco: chi ha preso l'abitudine non deve cambiarla.
        if (down) return _held < ActionList.HoldSeconds ? LootWish.Nothing : Done(asked);
        if (!hold) return Done(asked);
        _reminder = ReminderSeconds;
        return Done(LootWish.Nothing);
    }

    LootWish Done(LootWish wish)
    {
        Drop();
        // Ora i tasti sono della lista delle azioni, e qui non si vedono: quando si chiude, quello che l'ha confermata e' ancora premuto e non e'
        // una pressione nuova.
        if (wish == LootWish.Actions) _oneWas = _allWas = _windowWas = _moreWas = true;
        return wish;
    }

    void Drop() => (_button, _held, Progress) = (Button.None, 0, 0);
}
