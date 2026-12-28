using System.Diagnostics;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace MeitouDirectControl;

/// <summary>
/// Segnala agli altri giocatori il punto sotto il mirino, con il ping del gioco: lo disegna e lo fa suonare lui, per la propria fazione e gli alleati.
/// Il gioco lo da' solo in rete con Alt e trascinando; da soli resta un segno che dura qualche secondo.
/// </summary>
sealed class Ping(Controller control)
{
    /// <summary>Il gioco scarta i ping piu' fitti di cosi'.</summary>
    const double WaitSeconds = 1.5;

    bool _down = true;
    long _sentAt;

    /// <summary>L'azione da tasti del mod; senza un tasto scelto dal giocatore vale il tasto centrale del mouse, che qui non gira la visuale.</summary>
    public ModKeyAction? Key { get; set; }

    public void Step(ModFrame frame)
    {
        if (control.Host is not { } host) return;
        bool down = Interaction.Rebound(host, Key) is { } action ? host.Session.Bindings.IsHeld(action, host.Session.Input)
            : host.Session.Input.IsHeld(Binding.Of(MouseButton.Middle));
        bool fell = down && !_down;
        _down = down;
        if (!fell || !control.LookLocked || control.Interaction.Busy || control.Wheel.Open) return;
        if (_sentAt != 0 && Stopwatch.GetElapsedTime(_sentAt).TotalSeconds < WaitSeconds) return;

        var player = host.Player;
        if (Aim(player) is not var (kind, at, what))
        {
            frame.Notify("Nothing to ping there", error: true);
            return;
        }
        _sentAt = Stopwatch.GetTimestamp();
        player.Say(new TacticalPingCommand(kind, at.X, at.Y, at.Z) { Tick = player.Session.CommandTick });
        frame.Notify($"Ping: {what}");
    }

    /// <summary>Un nemico in piedi e' un bersaglio, un proprio personaggio a terra chiede aiuto, il resto e' un punto dove andare.</summary>
    (PingKind Kind, System.Numerics.Vector3 At, string What)? Aim(PlayerInterface player)
    {
        if (control.Interaction.Pointed(player) is { } who)
        {
            if (player.PointerPanel.StandingHostile(who)) return (PingKind.Target, who.Position, $"attack {who.Name}");
            if (player.IsViewers(who) && who.Down) return (PingKind.Medic, who.Position, $"help {who.Name}");
            return (PingKind.Rally, who.Position, who.Name);
        }
        return player.Ray(player.Mouse) is { } ray && player.Picking.MoveHit(ray.Origin, ray.Direction) is { } ground ? (PingKind.Rally, ground, "over here") : null;
    }
}
