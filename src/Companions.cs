using System.Diagnostics;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Localisation;
using Meitou.Game;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Movement.Formations;
using Meitou.Simulation.Player;

namespace MeitouDirectControl;

/// <summary>
/// Gli ordini ai compagni dalla ruota. Sono quelli del gioco, che altrimenti chiedono di selezionare il compagno e cliccare su chi si guida.
/// Valgono per il compagno sotto il mirino, oppure per quello scelto nell'elenco, oppure per tutta la squadra li' vicino.
/// </summary>
sealed class Companions(Controller control, Settings settings, FightWatch fights, SquadWatch squad)
{
    /// <summary>Fin dove si sente un ordine (unita' del gioco, 10 al metro): chi lavora in una base lontana resta dov'e'.</summary>
    const float Hearing = 2000;

    CharacterId? _aimed, _cursor;
    readonly Party _party = new();
    bool _overruled;
    IdleNotice<CharacterId> _idle = new();
    double _watched;
    Vector3? _ground;

    /// <summary>Guarda cosa c'e' sotto il mirino mentre la ruota si apre.</summary>
    public void Aim(PlayerInterface player)
    {
        _overruled = false;
        _aimed = player.Picking.PickWhereAt(player.Mouse, _ => true)?.Id;
        _cursor = _aimed ?? _cursor;
        _ground = player.Ray(player.Mouse) is { } ray ? player.Picking.MoveHit(ray.Origin, ray.Direction) : null;
    }

    /// <summary>L'ordine e' per tutti, chiunque sia sotto il mirino.</summary>
    public void AimAtNobody() => _aimed = null;

    /// <summary>Sotto il mirino c'e' un compagno che puo' ricevere ordini.</summary>
    public bool AimsAtMate(PlayerInterface player) =>
        Controller.Character(player.Session.CurrentSnapshot, _aimed) is { } aimed && Controller.Character(player.Session.CurrentSnapshot, control.Who) is { } self
        && Able(aimed) && Mates(player, self).Any(c => c.Id == aimed.Id);

    /// <summary>Il punto a terra sotto il mirino.</summary>
    public Vector3? Ground => _ground;

    /// <summary>I compagni di squadra di chi si guida, vicini o lontani, in piedi o a terra.</summary>
    public static IEnumerable<CharacterSnapshot> Mates(PlayerInterface player, CharacterSnapshot self) =>
        player.Session.CurrentSnapshot.Characters.Where(c => c.Id != self.Id && c.SquadId == self.SquadId && Mine(player, c));

    public static bool Mine(PlayerInterface player, CharacterSnapshot c) =>
        player.IsViewers(c) && c.Body is not { Dead: true } && !player.Independent(c.Id);

    static bool Able(CharacterSnapshot c) => c.Conscious && c.CarriedBy.IsNone && !c.Imprisoned;

    /// <summary>Chi riceve l'ordine.</summary>
    public List<CharacterSnapshot> Listeners(PlayerInterface player)
    {
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, control.Who) is not { } self) return [];
        if (!_overruled && Controller.Character(snapshot, _aimed) is { } aimed && aimed.Id != self.Id && Mine(player, aimed) && Able(aimed)) return [aimed];
        if (Party(player, self) is { Count: > 0 } party) return [.. Mates(player, self).Where(c => Able(c) && party.Contains(c.Id))];
        return [.. Mates(player, self).Where(c => Able(c) && Vector3.Distance(c.Position, self.Position) <= Hearing)];
    }

    #region Elenco

    /// <summary>Gli spuntati nell'elenco che sono ancora in squadra; vuoto: tutti.</summary>
    public IReadOnlyList<CharacterId> Party(PlayerInterface player, CharacterSnapshot self) =>
        _party.Present(_party.Any ? Mates(player, self).Select(c => c.Id) : []);

    /// <summary>I compagni nell'ordine dei ritratti.</summary>
    static List<CharacterSnapshot> Roll(PlayerInterface player, CharacterSnapshot self)
    {
        var order = player.Session.CurrentSnapshot.PlayerSquads.FirstOrDefault(s => s.Members.Contains(self.Id))?.Members.ToList() ?? [];
        return [.. Mates(player, self).OrderBy(c => order.IndexOf(c.Id))];
    }

    /// <summary>La riga evidenziata: 0 e' "tutta la squadra".</summary>
    int Row(List<CharacterSnapshot> roll) => roll.FindIndex(c => c.Id == _cursor) + 1;

    /// <summary>Evidenzia la riga dopo o prima.</summary>
    public void Choose(PlayerInterface player, int step)
    {
        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;
        var roll = Roll(player, self);
        int count = roll.Count + 1, row = ((Row(roll) + step) % count + count) % count;
        _cursor = row == 0 ? null : roll[row - 1].Id;
    }

    /// <summary>
    /// Mette o toglie la spunta alla riga evidenziata. Da qui contano le spunte e non piu' chi sta sotto il mirino; restano anche per il tasto che
    /// comanda al volo e per la velocita' di gruppo.
    /// </summary>
    public void Tick(PlayerInterface player)
    {
        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;
        int row = Row(Roll(player, self));
        _overruled = true;
        _party.Toggle(row == 0 ? null : _cursor);
    }

    static string Doing(CharacterSnapshot c) =>
        !c.CarriedBy.IsNone ? "Carried" : Interaction.PlaysDead(c) ? "Playing dead" : !c.Conscious ? "Down" : PortraitBar.IsIdle(c) ? "Idle"
        : c.Activity is { Length: > 0 } activity ? Loc.Tr(activity) : HudPanels.TaskText(c.Task);

    /// <summary>Chi c'e', cosa fa e quanto e' lontano, a destra di <paramref name="x"/>.</summary>
    public void Draw(List<UiControl> controls, PlayerInterface player, float x, float middle, float s, string keys)
    {
        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;
        const int most = 10;
        var roll = Roll(player, self);
        int chosen = Row(roll), rows = roll.Count + 1, count = Math.Min(most, rows), first = Math.Clamp(chosen - most / 2, 0, rows - count);
        float width = MathF.Min(360 * s, player.Width - x - 8 * s), row = 25 * s, pad = 10 * s, inner = width - pad * 2;
        float height = row * (count + 1) + pad * 2, y = MathF.Round(middle - height / 2);
        var party = Party(player, self);
        CharacterId? only = _overruled ? null : roll.Find(c => c.Id == _aimed && Able(c))?.Id;   // chi sta sotto il mirino, da solo
        Interaction.Plate(controls, "squad", x, y, width, height, Interaction.s_plate);
        y += pad;
        for (int i = first; i < first + count; i++, y += row)
        {
            if (i == chosen) Interaction.Plate(controls, "squad-chosen", x + pad / 2, y - 1, width - pad, row - 2, Interaction.s_chosen);
            var ink = new Vector4(0.95f, 0.93f, 0.85f, i == chosen ? 1 : 0.7f);
            Box(i, i == 0 ? only is null && party.Count == 0 : only is { } one ? roll[i - 1].Id == one : party.Contains(roll[i - 1].Id));
            if (i == 0)
            {
                Cell("name", "Whole squad (nearby)", 0.07f, 0.7f, ink, "Left");
                continue;
            }
            var c = roll[i - 1];
            string doing = Doing(c);
            Cell("name", Short(c.Name, 14), 0.07f, 0.33f, ink, "Left");
            Cell("doing", Short(doing, 22), 0.41f, 0.41f, doing is "Down" or "Carried" or "Playing dead" ? Interaction.Red : doing == "Idle" ? s_idle : ink, "Left");
            Cell("far", Away(Vector3.Distance(c.Position, self.Position)), 0.82f, 0.18f, ink, "Right");
        }
        Interaction.Text(controls, "squad-help", $"{keys} Move    [Left click] Select", x + width / 2, y + 2 * s, s * 0.8f, new(0.95f, 0.93f, 0.85f, 0.55f), inner);

        void Box(int row, bool ticked)
        {
            float side = MathF.Round(11 * s), top = MathF.Round(y + 6 * s), edge = MathF.Max(1, MathF.Round(s));
            var ink = new Vector4(0.95f, 0.93f, 0.85f, 0.7f);
            Interaction.Plate(controls, $"squad-box-{row}", x + pad, top, side, side, ink);
            Interaction.Plate(controls, $"squad-box-in-{row}", x + pad + edge, top + edge, side - edge * 2, side - edge * 2, new(0.04f, 0.035f, 0.03f, 1));
            if (ticked) Interaction.Plate(controls, $"squad-tick-{row}", x + pad + edge * 2, top + edge * 2, side - edge * 4, side - edge * 4, s_idle);
        }

        void Cell(string name, string text, float from, float share, Vector4 colour, string align) =>
            Interaction.Text(controls, $"squad-{name}-{y:0}", text, x + pad + inner * (from + share / 2), y + s, s * 0.85f, colour, inner * share, align);
    }

    static string Away(float units) => units < 1000 ? $"{units / 10:0} m" : ControlMath.DistanceText(units);

    static readonly Vector4 s_idle = new(0.98f, 0.78f, 0.35f, 1);

    public static string Short(string text, int most) => text.Length <= most ? text : text[..(most - 1)].TrimEnd() + "...";

    #endregion

    #region Chi resta fermo

    static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>Partita nuova o caricata: gli identificativi di prima non valgono piu'.</summary>
    public void Reset()
    {
        (_aimed, _cursor, _idle) = (null, null, new());
        _party.Clear();
    }

    /// <summary>Avvisa quando un compagno che lavorava resta fermo; guarda due volte al secondo.</summary>
    public void Watch(ModFrame frame, PlayerInterface player, CharacterSnapshot self)
    {
        double now = Now;
        if (!settings.IdleNotices || frame.Paused || now - _watched < 0.5) return;
        _watched = now;
        foreach (var c in Mates(player, self))
        {
            bool working = c.Task is CharacterTask.Operate or CharacterTask.Build or CharacterTask.Dismantle or CharacterTask.DeliverMaterials
                or CharacterTask.FetchMaterials or CharacterTask.Haul;
            if (_idle.Update(c.Id, working, PortraitBar.IsIdle(c), c.Task == CharacterTask.Follow, now)) frame.Notify($"{c.Name} is idle");
        }
    }

    void Expected(List<CharacterSnapshot> who)
    {
        foreach (var c in who) _idle.Forget(c.Id, Now);
    }

    #endregion

    /// <summary>Fino a tre per nome, poi quanti sono.</summary>
    public static string Names(List<CharacterSnapshot> who) => who.Count is > 0 and <= 3 ? string.Join(", ", who.Select(c => c.Name)) : Crowd(who);

    /// <summary>Dove c'e' poco posto.</summary>
    public static string Crowd(List<CharacterSnapshot> who) => who.Count switch { 0 => "nobody", 1 => who[0].Name, _ => $"{who.Count} companions" };

    /// <summary>Tutti seguono gia' chi si guida, in quel modo.</summary>
    public bool Following(List<CharacterSnapshot> who, bool guard) =>
        who.Count > 0 && who.All(c => squad.Of(c.Id) is { } stance && stance.Of == control.Who && stance.Guard == guard);

    public void Follow(ModFrame frame, PlayerInterface player, bool guard)
    {
        var who = Listeners(player);
        if (control.Who is not { } lead || Nobody(frame, who)) return;
        player.Say(new FollowOrder(Ids(who), lead) { Guard = guard, Tick = player.Session.CommandTick });
        frame.Notify($"{(guard ? "Guard me" : "Follow me")}: {Names(who)}");
    }

    public void Wait(ModFrame frame, PlayerInterface player)
    {
        var who = Listeners(player);
        if (Nobody(frame, who)) return;
        Expected(who);
        player.Say(new StopCommand(Ids(who)) { Tick = player.Session.CommandTick });
        // Un lavoro fisso di scorta (Shift nel gioco) riprende subito: meglio dirlo che sembrare sordi.
        if (who.Find(c => squad.Of(c.Id) is { Job: true }) is { } bound) frame.Notify($"{bound.Name} has a permanent follow job: remove it in the squad window", error: true);
        else frame.Notify($"Wait here: {Names(who)}");
    }

    /// <summary>Un ordine che dura finche' non li si richiama; con <paramref name="people"/> non vale per gli animali.</summary>
    public void Send(ModFrame frame, PlayerInterface player, string what, Action<CharacterId[]> give, bool people = false)
    {
        var who = Listeners(player).FindAll(c => !people || !c.Animal);
        if (Nobody(frame, who)) return;
        give(Ids(who));
        frame.Notify($"{what} - {Names(who)}");
    }

    /// <summary>
    /// Si passa a guidare <paramref name="now"/>. Se seguiva quello di prima, la squadra resta unita: chi seguiva il vecchio segue il nuovo, il
    /// vecchio compreso, e tiene la velocita' di gruppo. Chi sta combattendo o lavorando finisce quello che fa.
    /// </summary>
    public void HandOver(PlayerInterface player, CharacterId before, CharacterId now)
    {
        _party.Swap(before, now);
        if (squad.StateOf(now) is not { Stance: { Job: false } bond } || bond.Of != before) return;
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, before) is { RunSpeed: SpeedMode.Group } && Controller.Character(snapshot, now) is { } next
            && next.RunSpeed != SpeedMode.Group && !Interaction.PlaysDead(next))
            player.Say(new RunSpeedCommand([now], SpeedMode.Group - next.RunSpeed) { Tick = player.Session.CommandTick });
        foreach (var c in snapshot.Characters)
        {
            if (c.Id == now || !Mine(player, c) || !Able(c) || c.InCombat) continue;
            bool guard = false, queued = false;
            if (c.Id == before)
            {
                if (fights.TargetOf(before) is not null) continue;
                // Una cura, o un altro ordine in corso, si finisce: senza coda l'ordine di seguire la cancellerebbe. Solo il seguire non finisce mai.
                queued = squad.StateOf(before) is not { Follows: true };
            }
            else if (squad.StateOf(c.Id) is { Stance: { Job: false } stance, Follows: true } && stance.Of == before) guard = stance.Guard;
            else continue;
            player.Say(new FollowOrder([c.Id], now) { Guard = guard, Queued = queued, Tick = player.Session.CommandTick });
        }
    }

    public void GoThere(ModFrame frame, PlayerInterface player)
    {
        var who = Listeners(player);
        if (Nobody(frame, who)) return;
        if (_ground is not { } to)
        {
            frame.Notify("Aim at the ground first", error: true);
            return;
        }
        Expected(who);
        player.Say(new MoveOrder(Ids(who), to) { Tick = player.Session.CommandTick });
        player.MoveMarker.PlaceMarker(to, false);
        frame.Notify($"Go there: {Names(who)}");
    }

    /// <summary>Il nemico sotto il mirino, altrimenti quello che si sta gia' attaccando. Mai chi non e' ostile: sarebbe un reato per sbaglio.</summary>
    public CharacterSnapshot? Foe(PlayerInterface player)
    {
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, _aimed) is { } aimed && Interaction.StandingHostile(player, aimed)) return aimed;
        return Controller.Character(snapshot, fights.TargetOf(control.Who)) is { Conscious: true } mine && !player.IsViewers(mine) ? mine : null;
    }

    public void Attack(ModFrame frame, PlayerInterface player)
    {
        var who = Listeners(player);
        if (Nobody(frame, who)) return;
        if (Foe(player) is not { } foe)
        {
            frame.Notify("Aim at an enemy, or attack one first", error: true);
            return;
        }
        player.Say(new AttackOrder(Ids(who), foe.Id) { Tick = player.Session.CommandTick, Picked = true, Defensive = foe.FightsPlayer });
        ThenFollow(player, who);
        frame.Notify($"Attack {foe.Name}: {Names(who)}");
    }

    public void Medic(ModFrame frame, PlayerInterface player)
    {
        var who = Listeners(player).FindAll(c => !c.Animal);
        if (Nobody(frame, who)) return;
        if (who.FindAll(c => squad.StateOf(c.Id) is null or { Kit: true }) is not { Count: > 0 } medics)
        {
            frame.Notify($"No first aid kit: {Names(who)}", error: true);
            return;
        }
        player.Say(new MedicJobCommand(Ids(medics), false) { Tick = player.Session.CommandTick });
        ThenFollow(player, medics);
        frame.Notify($"Treat the wounded: {Names(medics)}");
    }

    /// <summary>Chi raccogliere e chi lo fa; oppure chi sta gia' portando qualcuno e deve posarlo.</summary>
    public (List<CharacterSnapshot> Loaded, CharacterSnapshot? Carrier, CharacterSnapshot? Fallen) Load(PlayerInterface player)
    {
        var who = Porters(player);
        var loaded = who.FindAll(c => !c.Carrying.IsNone);
        var snapshot = player.Session.CurrentSnapshot;
        // Puntando un ferito lo raccoglie chi ha le mani libere, anche se un altro sta gia' portando qualcuno.
        if (loaded.Count < who.Count && Controller.Character(snapshot, _aimed) is { } pointed && Fallen(player, pointed))
        {
            who.RemoveAll(c => !c.Carrying.IsNone);
            loaded = [];
        }
        if (loaded.Count > 0 || who.Count == 0 || Controller.Character(snapshot, control.Who) is not { } self) return (loaded, null, null);

        // Anche chi si guida, se e' svenuto: e' il momento in cui serve di piu'.
        var fallen = Controller.Character(snapshot, _aimed) is { } aimed && Fallen(player, aimed) ? aimed
            : Mates(player, self).Append(self).Where(c => Fallen(player, c) && Vector3.Distance(c.Position, self.Position) <= Hearing)
                .MinBy(c => Vector3.DistanceSquared(c.Position, self.Position));
        return (loaded, fallen is null ? null : who.MinBy(c => Vector3.DistanceSquared(c.Position, fallen.Position)), fallen);
    }

    List<CharacterSnapshot> Porters(PlayerInterface player) =>
        Listeners(player).FindAll(c => !c.Animal && squad.StateOf(c.Id) is not { Crawling: true });

    public static bool Fallen(PlayerInterface player, CharacterSnapshot c) => Mine(player, c) && c.Down && c.CarriedBy.IsNone;

    public void Carry(ModFrame frame, PlayerInterface player)
    {
        if (Nobody(frame, Porters(player))) return;
        var (loaded, carrier, fallen) = Load(player);
        long tick = player.Session.CommandTick;
        if (loaded.Count > 0)
        {
            player.Say(new PutDownOrder(Ids(loaded)) { Tick = tick });
            ThenFollow(player, loaded);
            frame.Notify($"Put down: {Names(loaded)}");
            return;
        }
        if (carrier is null || fallen is null)
        {
            frame.Notify("No downed ally nearby");
            return;
        }
        player.Say(new PickUpOrder([carrier.Id], fallen.Id) { Tick = tick });
        ThenFollow(player, [carrier], except: fallen.Id);
        frame.Notify($"{carrier.Name} picks up {fallen.Name}");
    }

    public static bool Has(List<CharacterSnapshot> who, CharacterOrders order) => who.Count > 0 && who.All(c => (c.Orders & order) != 0);

    public void Passive(ModFrame frame, PlayerInterface player)
    {
        var who = Listeners(player);
        if (Nobody(frame, who)) return;
        bool on = !Has(who, CharacterOrders.Passive);
        player.Say(new OrdersCommand(Ids(who), CharacterOrders.Passive, on) { Tick = player.Session.CommandTick });
        frame.Notify($"Passive {(on ? "on" : "off")}: {Names(who)}");
    }

    #region Formazione

    static readonly SquadFormation[] s_formations = [SquadFormation.Random, SquadFormation.Military, SquadFormation.Caravan];

    /// <summary>
    /// La formazione di adesso e la prossima. Le forme per squadra ci sono solo con le due opzioni del gioco accese (Formation drag e Advanced
    /// squad formations); altrimenti il gioco tiene una sola formazione per tutta la fazione.
    /// </summary>
    static (string Now, string Next, SimCommand Order)? Formed(PlayerInterface player, CharacterSnapshot self)
    {
        var snapshot = player.Session.CurrentSnapshot;
        long tick = player.Session.CommandTick;
        if (player is { FormationDrag: true, SquadFormations: true })
        {
            if (snapshot.PlayerSquads.FirstOrDefault(s => s.Members.Contains(self.Id)) is not { } mine) return null;
            var shapes = Enum.GetValues<FormationShape>();
            var next = shapes[(Array.IndexOf(shapes, mine.Shape) + 1) % shapes.Length];
            return ($"{mine.Shape}", $"{next}", new SquadShapeCommand(mine.Id, Shape: next) { Tick = tick });
        }
        // Un valore sconosciuto per il gioco vale Random.
        int now = Math.Max(0, Array.IndexOf(s_formations, (SquadFormation)snapshot.FactionFormation));
        var then = s_formations[(now + 1) % s_formations.Length];
        return ($"{s_formations[now]}", $"{then}", new SquadFormationCommand(then) { Tick = tick });
    }

    public string Formations(PlayerInterface player, CharacterSnapshot self) => Formed(player, self) is var (now, next, _) ? $"{now} > {next}" : "";

    public void Formation(ModFrame frame, PlayerInterface player, CharacterSnapshot self)
    {
        if (Formed(player, self) is not var (_, next, order)) return;
        player.Say(order);
        // Il gioco la dispone dietro al capo della squadra, o dietro a chi il capo segue.
        var snapshot = player.Session.CurrentSnapshot;
        var leader = Controller.Character(snapshot, snapshot.PlayerSquads.FirstOrDefault(s => s.Members.Contains(self.Id))?.Leader);
        bool behind = leader is null || leader.Id == self.Id || squad.Of(leader.Id)?.Of == self.Id;
        frame.Notify(behind ? $"Formation: {next}" : $"Formation: {next}  -  to line up behind you, {leader!.Name} has to follow you");
    }

    #endregion

    /// <summary>Un ordine nuovo cancella quello di seguire: lo si rimette in coda, cosi' finito il compito il compagno torna da solo.</summary>
    void ThenFollow(PlayerInterface player, List<CharacterSnapshot> who, CharacterId? except = null)
    {
        foreach (var c in who)
            if (squad.Of(c.Id) is { Job: false } stance && stance.Of != except)
                player.Say(new FollowOrder([c.Id], stance.Of) { Guard = stance.Guard, Queued = true, Tick = player.Session.CommandTick });
    }

    static CharacterId[] Ids(List<CharacterSnapshot> who) => [.. who.Select(c => c.Id)];

    static bool Nobody(ModFrame frame, List<CharacterSnapshot> who)
    {
        if (who.Count > 0) return false;
        frame.Notify("No companion can hear you", error: true);
        return true;
    }
}
