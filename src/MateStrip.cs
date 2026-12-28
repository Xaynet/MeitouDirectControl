using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Simulation;

namespace MeitouDirectControl;

/// <summary>
/// Con i pannelli del gioco nascosti, come stanno i compagni: a sinistra, prima chi sta peggio. Chi sta bene si vede appena, e solo se e' vicino o
/// segue chi si guida: chi lavora in una base lontana compare soltanto quando ha bisogno.
/// </summary>
sealed class MateStrip(Controller control, Settings settings, SquadWatch squad)
{
    const int Most = 6;

    /// <summary>Fin dove si mostra anche chi sta bene (unita' del gioco, 10 al metro).</summary>
    const float Near = 2000;

    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 1);

    readonly Dictionary<CharacterId, string> _names = [];

    /// <summary>Partita nuova o caricata: gli identificativi di prima non valgono piu'.</summary>
    public void Reset() => _names.Clear();

    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (!settings.MateHealth || !control.CleanView || control.Wheel.Open) return;
        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;
        var rows = Rows(player, self);
        if (rows.Count == 0) return;

        float s = control.Interaction.Scale(player), width = 196 * s, line = 44 * s, high = 38 * s, pad = 10 * s, x = MathF.Round(18 * s), bar = MathF.Max(3, MathF.Round(4 * s));
        int shown = Math.Min(Most, rows.Count);
        float y = MathF.Round((player.Height - shown * line) / 2);
        for (int i = 0; i < shown; i++, y += line)
        {
            var (name, card) = rows[i];
            bool quiet = card.Grade is MateGrade.Well or MateGrade.Far;
            float ink = quiet ? 0.65f : 1, inner = width - pad * 2, note = card.Note.Length > 0 ? inner * 0.48f : 0;
            Interaction.Plate(controls, $"mate-{i}", x, y, width, high, Interaction.s_plate with { W = quiet ? 0.4f : Interaction.s_plate.W });
            Interaction.Text(controls, $"mate-name-{i}", Companions.Short(name, note > 0 ? 12 : 24), x + pad + (inner - note) / 2, y + 4 * s, s * 0.85f, s_ink with { W = ink }, inner - note, "Left");
            if (note > 0)
                Interaction.Text(controls, $"mate-note-{i}", card.Note, x + pad + inner - note / 2, y + 5 * s, s * 0.75f,
                    card.Grade switch { MateGrade.Down => Interaction.Red, MateGrade.Bad => Compass.Goal, _ => s_ink with { W = ink } }, note, "Right");
            if (card.Grade == MateGrade.Far) continue;
            float at = MathF.Round(y + high - pad), full = MathF.Round(inner);
            Interaction.Plate(controls, $"mate-bar-{i}", x + pad, at, full, bar, new(0, 0, 0, 0.6f));
            Interaction.Plate(controls, $"mate-fill-{i}", x + pad, at, MathF.Round(full * card.Share), bar, Interaction.Tint(card.Share) with { W = quiet ? 0.6f : 0.95f });
        }
        if (rows.Count > shown)
            Interaction.Text(controls, "mate-more", $"and {rows.Count - shown} more", x + width / 2, y, s * 0.75f, s_ink with { W = 0.6f }, width);
    }

    List<(string Name, MateCard Card)> Rows(PlayerInterface player, CharacterSnapshot self)
    {
        var snapshot = player.Session.CurrentSnapshot;
        var rows = new List<(string Name, MateCard Card)>();
        foreach (var id in snapshot.PlayerSquads.FirstOrDefault(s => s.Members.Contains(self.Id))?.Members ?? [])
        {
            if (id == self.Id) continue;
            var state = squad.StateOf(id);
            bool follows = state?.Stance?.Of == self.Id;
            if (Controller.Character(snapshot, id) is not { } c)
            {
                if (follows && _names.TryGetValue(id, out string? known)) rows.Add((known, MateCard.Far));
                continue;
            }
            _names[id] = c.Name;
            if (!Companions.Mine(player, c)) continue;
            var card = MateCard.Of(Signs(c, state));
            if (card.Grade != MateGrade.Well || follows || Vector3.Distance(c.Position, self.Position) <= Near) rows.Add((c.Name, card));
        }
        // A parita' resta l'ordine dei ritratti: le righe non si scambiano per un graffio.
        return [.. rows.OrderBy(r => r.Card.Grade)];
    }

    /// <summary>La tenuta arriva con chi segue chi; per il momento in cui manca vale il sangue, che il gioco da' a tutti.</summary>
    static MateSigns Signs(CharacterSnapshot c, MateState? state)
    {
        var body = c.Body.GetValueOrDefault();
        return new MateSigns(state?.Hold ?? (c.Body is { } known ? known.Blood : 1), Down: !c.Conscious, PlayingDead: Interaction.PlaysDead(c),
            Carried: !c.CarriedBy.IsNone, Eaten: body.BeingEaten, Crawling: body.Crawling, Bleeding: body.Bleeding > 0,
            Starving: c.Body is not null && body.Hunger < 1, Fighting: c.InCombat, Ko: body.KoTimer);
    }
}
