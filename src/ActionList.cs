namespace MeitouDirectControl;

/// <summary>Una voce della lista: testo, probabilita' di riuscita se il gioco la da', se e' un'azione ostile, e l'ordine.</summary>
sealed record ActionRow(string Caption, string Chance, bool Hostile, Action Give);

/// <summary>
/// La lista delle azioni: resta aperta finche' non si conferma o si annulla. Una voce normale parte alla pressione del tasto, una ostile solo
/// tenendolo premuto. La pressione che ha aperto la lista non conferma niente.
/// </summary>
sealed class ActionList
{
    /// <summary>Per quanti secondi si tiene premuto per confermare un'azione ostile; lo decide un'opzione, una sola per tutto il mod.</summary>
    public static float HoldSeconds { get; set; } = 0.5f;

    bool _wasDown = true, _holding;
    float _held, _scroll;

    public ActionList(string title, IReadOnlyList<ActionRow> rows)
    {
        (Title, Rows) = (title, rows);
        // Mai un'azione ostile gia' scelta, se ce n'e' un'altra.
        for (int i = rows.Count - 1; i >= 0; i--)
            if (!rows[i].Hostile) Selected = i;
    }

    public string Title { get; }
    public IReadOnlyList<ActionRow> Rows { get; }
    public int Selected { get; private set; }

    /// <summary>Quanto manca alla conferma, da 0 a 1.</summary>
    public float Progress => _holding ? Math.Clamp(_held / HoldSeconds, 0, 1) : 0;

    /// <summary>La rotella: verso l'alto sale. Gli scatti parziali si sommano.</summary>
    public void Wheel(float steps)
    {
        _scroll -= steps;
        int whole = (int)_scroll;
        if (whole == 0) return;
        _scroll -= whole;
        Step(whole);
    }

    /// <summary>Sposta la scelta e fa ripartire la conferma; agli estremi si ferma.</summary>
    public void Step(int by)
    {
        int next = Math.Clamp(Selected + by, 0, Rows.Count - 1);
        if (next == Selected) return;
        Selected = next;
        _holding = false;
    }

    /// <summary>Una volta a fotogramma con lo stato del tasto; la voce confermata, o null.</summary>
    public ActionRow? Update(bool down, float dt)
    {
        bool fell = down && !_wasDown;
        _wasDown = down;
        var row = Rows[Selected];
        if (fell && !row.Hostile) return row;
        if (fell) (_holding, _held) = (true, 0);
        else if (!down) _holding = false;
        else if (_holding) _held += dt;
        return _holding && _held >= HoldSeconds ? row : null;
    }
}
