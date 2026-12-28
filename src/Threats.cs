using System.Diagnostics;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace MeitouDirectControl;

/// <summary>Chi sta attaccando il personaggio controllato: le frecce verso chi non si vede, e il tasto per passare al bersaglio successivo.</summary>
sealed class Threats(Controller control, Settings settings, FightWatch fights)
{
    /// <summary>Fin dove il tasto cerca i nemici che non stanno gia' attaccando (unita' del gioco, 10 al metro).</summary>
    const float Reach = 300;
    const int MostArrows = 8;

    readonly TargetCycle<CharacterId> _cycle = new();
    bool _down;

    /// <summary>L'azione da tasti del mod; senza un tasto scelto dal giocatore vale Q.</summary>
    public ModKeyAction? Key { get; set; }

    /// <summary>Il nemico su cui si e' appena cliccato.</summary>
    public CharacterId? Clicked { get; set; }

    public void Step(ModFrame frame)
    {
        if (control.Host is not { } host) return;
        var clicked = Clicked;
        Clicked = null;
        bool down = !(frame.ModalOpen || frame.TextInputFocused || frame.DialogueOpen)
            && Interaction.KeyHeld(host, Key, Meitou.Game.Host.Input.Key.Q);
        bool fell = down && !_down;
        _down = down;
        if (!fell && clicked is null || !control.LookLocked || control.Interaction.ListOpen || control.Wheel.Open || control.Who is not { } who) return;

        var player = host.Player;
        if (Controller.Character(frame.Snapshot, who) is not { } self) return;
        if (!self.Conscious)
        {
            frame.Notify(control.Interaction.WhyDown(host, self), error: true);
            return;
        }

        if (clicked is { } chosen)
        {
            if (fights.TargetOf(who) != chosen && Controller.Character(frame.Snapshot, chosen) is { Conscious: true } picked) Attack(player, who, picked);
            return;
        }

        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        var current = fights.TargetOf(who);
        if (_cycle.Next(Foes(player, frame.Snapshot, self), current, now) is not { } id || Controller.Character(frame.Snapshot, id) is not { } foe)
        {
            frame.Notify(current is null ? "No enemy nearby" : "No other enemy nearby");
            return;
        }
        Attack(player, who, foe);
    }

    void Attack(PlayerInterface player, CharacterId who, CharacterSnapshot foe)
    {
        control.YieldToOrder();
        control.LockTo(foe.Id);
        player.Say(new AttackOrder([who], foe.Id) { Tick = player.Session.CommandTick, Picked = true, Defensive = foe.FightsPlayer });
    }

    /// <summary>Prima chi ti attacca, poi gli ostili in vista; a parita', dal piu' vicino. Mai chi non e' ostile.</summary>
    List<CharacterId> Foes(PlayerInterface player, WorldSnapshot snapshot, CharacterSnapshot self)
    {
        var attackers = fights.AttackersOf(self.Id);
        return [.. snapshot.Characters
            .Where(c => c.Id != self.Id && c.Conscious && !c.IsPlayer
                && (attackers.Contains(c.Id) || (Interaction.StandingHostile(player, c) && Near(c, self) && Seen(player, c))))
            .OrderBy(c => attackers.Contains(c.Id) ? 0 : 1)
            .ThenBy(c => Vector3.DistanceSquared(c.Position, self.Position))
            .Select(c => c.Id)];
    }

    static bool Near(CharacterSnapshot c, CharacterSnapshot self) => Vector3.Distance(c.Position, self.Position) <= Reach;

    /// <summary>Sullo schermo e non dietro un muro: il tasto non deve rivelare chi il giocatore non vede.</summary>
    static bool Seen(PlayerInterface player, CharacterSnapshot c)
    {
        if (player.StealthView.HiddenInWorld?.Invoke(c.Id) == true) return false;
        var middle = player.Where(c) + new Vector3(0, PlayerInterface.CharacterHeight / 2, 0);
        if (player.Project(middle) is not { } pixel || !OnScreen(player, pixel) || player.Ray(pixel) is not { } ray) return false;
        return !player.Obscured(ray, Vector3.Dot(middle - ray.Origin, ray.Direction), drawn: true);
    }

    static bool OnScreen(PlayerInterface player, Vector2 p) => p.X >= 0 && p.Y >= 0 && p.X <= player.Width && p.Y <= player.Height;

    /// <summary>Si vede almeno la testa, il busto o i piedi.</summary>
    static bool Visible(PlayerInterface player, CharacterSnapshot c)
    {
        var feet = player.Where(c);
        for (int i = 0; i <= 2; i++)
            if (player.Project(feet + new Vector3(0, PlayerInterface.CharacterHeight * i / 2, 0)) is { } pixel && OnScreen(player, pixel)) return true;
        return false;
    }

    /// <summary>Una freccia rossa intorno al mirino per ogni attaccante fuori dallo schermo: in alto davanti, in basso alle spalle, piu' grande da vicino.</summary>
    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (!settings.ShowThreats || control.Who is not { } who) return;
        var attackers = fights.AttackersOf(who);
        if (attackers.Count == 0) return;
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, who) is not { } self) return;

        float s = control.Scale(player), radius = MathF.Max(player.Height * 0.21f, control.Wheel.Open ? 190 * s : 0);
        var centre = new Vector2(player.Width, player.Height) / 2;
        int drawn = 0;
        foreach (var c in snapshot.Characters)
        {
            if (!attackers.Contains(c.Id) || !c.Conscious) continue;
            if (Visible(player, c)) continue;

            float bearing = ControlMath.Bearing(control.Yaw, self.Position, c.Position);
            Arrow(controls, drawn, centre, new Vector2(MathF.Sin(bearing), -MathF.Cos(bearing)), radius,
                s * ControlMath.Nearness(Vector3.Distance(self.Position, c.Position)));
            if (++drawn == MostArrows) return;
        }
    }

    /// <summary>Una punta piena rivolta verso l'esterno, con un bordo scuro. I controlli del gioco non si ruotano: si riempie riga per riga.</summary>
    static void Arrow(List<UiControl> controls, int index, Vector2 centre, Vector2 way, float radius, float s)
    {
        var middle = centre + way * radius;
        Fill($"threat-{index}-edge", 2.5f * s, new Vector4(0, 0, 0, 0.6f));
        Fill($"threat-{index}", 0, Interaction.Red);

        void Fill(string name, float grow, Vector4 colour)
        {
            var side = new Vector2(-way.Y, way.X) * (12 * s + grow * 1.6f);
            var tip = middle + way * (9 * s + grow * 1.8f);
            var back = middle - way * (7 * s + grow);
            int row = 0;
            foreach (var (y, from, to) in ControlMath.TriangleRows(tip, back + side, back - side))
                Interaction.Plate(controls, $"{name}-{row++}", from, y, to - from, 1, colour);
        }
    }
}
