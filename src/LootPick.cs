namespace MeitouDirectControl;

/// <summary>Cosa ha chiesto il giocatore davanti all'elenco del loot.</summary>
enum LootWish { Nothing, Take, TakeAll, Actions }

/// <summary>
/// La scelta nell'elenco del loot. Di norma un tocco prende e il tasto tenuto apre le altre azioni; quando e' un furto si scambiano, cosi' un
/// tocco non e' mai un reato: per rubare si tiene premuto. Conta solo una pressione cominciata con l'elenco gia' in vista.
/// </summary>
sealed class LootPick
{
    /// <summary>Oltre questi secondi la pressione non e' piu' un tocco.</summary>
    public const float TapSeconds = 0.3f;

    enum Button { None, One, All }

    Button _button;
    bool _oneWas = true, _allWas = true;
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

    /// <summary>Una volta a fotogramma con lo stato dei due tasti.</summary>
    public LootWish Update(bool one, bool all, bool theft, float dt)
    {
        bool oneFell = one && !_oneWas, allFell = all && !_allWas;
        (_oneWas, _allWas) = (one, all);
        if (_button == Button.None)
        {
            if (oneFell || allFell) (_button, _held) = (oneFell ? Button.One : Button.All, 0);
            return LootWish.Nothing;
        }

        bool down = _button == Button.One ? one : all, single = _button == Button.One;
        if (down) _held += dt;
        Progress = theft ? Math.Clamp(_held / ActionList.HoldSeconds, 0, 1) : 0;
        if (theft)
        {
            if (down) return _held < ActionList.HoldSeconds ? LootWish.Nothing : Done(single ? LootWish.Take : LootWish.TakeAll);
            return Done(single && _held < TapSeconds ? LootWish.Actions : LootWish.Nothing);
        }
        if (down) return single && _held >= TapSeconds ? Done(LootWish.Actions) : LootWish.Nothing;
        return Done(single ? LootWish.Take : LootWish.TakeAll);
    }

    LootWish Done(LootWish wish)
    {
        Drop();
        return wish;
    }

    void Drop() => (_button, _held, Progress) = (Button.None, 0, 0);
}
