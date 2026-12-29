using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;

namespace MeitouDirectControl;

/// <summary>L'elenco dei tasti a sinistra della ruota: quelli scelti dal giocatore, dove li ha cambiati.</summary>
sealed class KeyList
{
    /// <summary>
    /// Un tasto e cosa fa; senza <paramref name="Key"/> e con <paramref name="Usual"/> vuoto e' il titolo di un gruppo. Con
    /// <paramref name="Shown"/> c'e' solo quando un'opzione lo vuole.
    /// </summary>
    sealed record Line(string Text, string Usual = "", ModKeyAction? Key = null, Func<bool>? Shown = null);

    readonly List<Line> _all = [];

    public void Title(string text) => _all.Add(new(text));

    /// <summary>Con <paramref name="usual"/> il tasto che vale finche' il giocatore non ne sceglie uno; senza, l'azione puo' non averne.</summary>
    public void Add(string text, ModKeyAction? key, string usual = "not set", Func<bool>? shown = null) => _all.Add(new(text, usual, key, shown));

    /// <summary>Tra il bordo dello schermo e <paramref name="right"/>, rimpicciolito se non ci sta; il fondo e' a <paramref name="bottom"/>.</summary>
    public void Draw(List<UiControl> controls, GameHost host, float right, float bottom, float s)
    {
        // La colonna dei tasti tiene "Middle mouse" e i nomi accorciati a 13 lettere.
        const float wide = 380, line = 21, edge = 10, keys = 110, gap = 4;
        var lines = _all.FindAll(l => l.Shown?.Invoke() != false);
        float margin = 8 * s;
        s *= MathF.Min(1, MathF.Min((right - margin) / (wide * s), (bottom - margin) / ((lines.Count * line + edge * 2) * s)));
        if (s <= 0) return;
        float width = wide * s, row = line * s, pad = edge * s, height = lines.Count * row + pad * 2, x = right - width, y = bottom - height;
        Interaction.Plate(controls, "keys", x, y, width, height, Interaction.s_plate);
        y += pad;
        for (int i = 0; i < lines.Count; i++, y += row)
        {
            var (text, usual, key, _) = lines[i];
            if (usual.Length == 0)
            {
                Cell($"title-{i}", text, 0, wide - edge * 2, s_title);
                continue;
            }
            Cell($"key-{i}", Companions.Short(Interaction.KeyName(host, key, usual), 13), 0, keys, s_key);
            Cell($"text-{i}", text, keys + gap, wide - edge * 2 - keys - gap, s_ink);
        }

        void Cell(string name, string text, float from, float cell, Vector4 colour) =>
            Interaction.Text(controls, $"keys-{name}", text, x + pad + (from + cell / 2) * s, y, s * 0.8f, colour, cell * s, "Left");
    }

    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 0.85f), s_key = new(0.95f, 0.93f, 0.85f, 1), s_title = new(0.98f, 0.78f, 0.35f, 1);
}
