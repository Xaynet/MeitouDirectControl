using System.Diagnostics;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Building;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace MeitouDirectControl;

/// <summary>
/// Due tasti per la squadra. Uno comanda i compagni su cio' che sta sotto il mirino: il tocco fa la cosa ovvia (attaccare, minare, raccogliere
/// un ferito, andare li'), tenuto li richiama tutti. L'altro passa a guidare il prossimo della squadra.
/// </summary>
sealed class Command(Controller control, Settings settings, Companions squad)
{
    /// <summary>Un ordine possibile: come si chiama, su cosa, e come si da'.</summary>
    sealed record Order(string Verb, string On, Action<ModFrame, PlayerInterface> Give);

    readonly TapHold _command = new(), _switch = new();
    Order? _shown;
    string _who = "";
    long _shownAt, _frameAt;

    /// <summary>Le azioni da tasti del mod; senza un tasto scelto dal giocatore valgono V e X.</summary>
    public ModKeyAction? Key { get; set; }
    public ModKeyAction? SwitchKey { get; set; }

    public void Step(ModFrame frame)
    {
        if (control.Host is not { } host) return;
        float dt = _frameAt == 0 ? 0 : (float)Math.Min(Stopwatch.GetElapsedTime(_frameAt).TotalSeconds, 0.1);
        _frameAt = Stopwatch.GetTimestamp();

        if (!control.LookLocked || control.Interaction.Busy || control.Wheel.Open)
        {
            _command.Cancel();
            _switch.Cancel();
            return;
        }
        if (_switch.Update(Down(host, SwitchKey, Meitou.Game.Host.Input.Key.X), dt) != Press.Nothing) Next(frame, host.Player);
        var press = _command.Update(Down(host, Key, Meitou.Game.Host.Input.Key.V), dt);
        if (press == Press.Hold)
        {
            squad.AimAtNobody();
            squad.Follow(frame, host.Player, guard: false);
        }
        else if (press == Press.Tap)
        {
            squad.Aim(host.Player);
            if (Read(host.Player) is { } order) order.Give(frame, host.Player);
            else frame.Notify("Nothing your companions can do there");
            _shownAt = 0;
        }
    }

    /// <summary>Con un modificatore il tasto di fabbrica e' un altro comando: Shift+X cambia spalla.</summary>
    static bool Down(GameHost host, ModKeyAction? key, Meitou.Game.Host.Input.Key usual) =>
        Interaction.KeyHeld(host, key, usual) && (Interaction.Rebound(host, key) is not null || host.Session.Input.ModifiersHeld() == KeyModifiers.None);

    /// <summary>Il prossimo della squadra, nell'ordine dei ritratti; il resto lo fa <see cref="Controller"/> quando vede la nuova selezione.</summary>
    void Next(ModFrame frame, PlayerInterface player)
    {
        var snapshot = player.Session.CurrentSnapshot;
        if (control.Who is not { } who) return;
        var members = snapshot.PlayerSquads.FirstOrDefault(s => s.Members.Contains(who))?.Members
            .Where(id => Controller.Character(snapshot, id) is { Body: not { Dead: true } } c && player.IsViewers(c) && !player.Independent(id)).ToList();
        if (members is not { Count: > 1 })
        {
            frame.Notify("Nobody else in this squad");
            return;
        }
        player.Select([members[(members.IndexOf(who) + 1) % members.Count]], false);
        player.Inspect(CharacterId.None);
    }

    /// <summary>Cosa farebbero adesso i compagni; null se niente.</summary>
    Order? Read(PlayerInterface player)
    {
        var at = player.Mouse;
        var picking = player.Picking;
        picking.BeginShared();
        try
        {
            var (kind, distance) = picking.PickAt(at);
            if (picking.PickWhereAt(at, _ => true) is { } hit && (kind == WorldPicking.Picked.Character || hit.T <= distance)
                && Controller.Character(player.Session.CurrentSnapshot, hit.Id) is { } who)
                return OnCharacter(player, who);

            switch (kind)
            {
                case WorldPicking.Picked.Rock when player.Furniture.PickRock(at) is { } rock:
                    return Work("Mine", player.Build.Services?.ShownName(rock.Record) ?? "", player.Furniture.RockSiteId(rock));
                case WorldPicking.Picked.TownMachine when player.TownMachines.PickAt(at) is { Automatic: false, CorpseDisposal: false } machine:
                    return Work(player.TownMachines.Pointer(at) == "mine" ? "Mine" : "Work", machine.Shown.Name, machine.Site);
                case WorldPicking.Picked.Site when player.Build.PickSite(at) is { } site:
                    string name = player.Build.Services?.ShownName(site.Record) ?? "";
                    if (BuildMode.QuickConstruction(site))
                        return new Order("Build", name, (frame, p) => squad.Send(frame, p, $"Build {name}", ids => p.Build.OrderConstruction(site, ids)));
                    return player.Production.Machine(site.Id) is { Operable: true, IsAutomatic: false } ? Work("Work", name, site.Id) : null;
                case WorldPicking.Picked.None:
                    return squad.Ground is null ? null : new Order("Go there", "", squad.GoThere);
                default:
                    return null;   // porte, casse, letti: sono cose di chi si guida
            }
        }
        finally
        {
            picking.EndShared();
        }
    }

    Order? OnCharacter(PlayerInterface player, CharacterSnapshot who)
    {
        if (squad.Foe(player) is { } foe && foe.Id == who.Id) return new Order("Attack", who.Name, squad.Attack);
        if (!Companions.Mine(player, who)) return null;
        if (Companions.Fallen(player, who)) return new Order("Carry", who.Name, squad.Carry);
        var listeners = squad.Listeners(player);
        if (listeners is not [var only] || only.Id != who.Id) return null;
        return squad.Following(listeners, guard: false) || squad.Following(listeners, guard: true)
            ? new Order("Wait here", "", squad.Wait) : new Order("Follow me", "", (frame, p) => squad.Follow(frame, p, guard: false));
    }

    Order Work(string verb, string name, string site) => new(verb, name, (frame, player) =>
        squad.Send(frame, player, name.Length > 0 ? $"{verb}: {name}" : verb,
            ids => player.Say(new OperateOrder(ids, site) { Tick = player.Session.CommandTick }), people: true));

    /// <summary>Sotto il mirino, cosa farebbe il tocco. Per il terreno non si scrive niente: sarebbe sempre li'.</summary>
    public void Draw(List<UiControl> controls, PlayerInterface player, float x, float y, float s, bool named)
    {
        if (!settings.Prompts || control.Host is not { } host) return;
        if (_shownAt == 0 || Stopwatch.GetElapsedTime(_shownAt).TotalSeconds > 0.15)
        {
            _shownAt = Stopwatch.GetTimestamp();
            _shown = null;
            squad.Aim(player);
            var listeners = squad.Listeners(player);
            if (listeners.Count > 0 && Read(player) is { Verb: not "Go there" } order) (_shown, _who) = (order, Companions.Names(listeners));
        }
        if (_shown is not { } now) return;
        if (!named && now.On.Length > 0)
        {
            Interaction.Text(controls, "command-on", now.On, x, y, s * 1.1f, new(0.95f, 0.93f, 0.85f, 0.95f));
            y += 24 * s;
        }
        Interaction.Text(controls, "command", $"[{Interaction.KeyName(host, Key, "V")}]  {_who}: {now.Verb}", x, y, s * 0.9f, Compass.Mate);
    }
}
