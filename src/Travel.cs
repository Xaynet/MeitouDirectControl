using System.Diagnostics;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Movement;

namespace MeitouDirectControl;

/// <summary>
/// Il viaggio automatico: tenendo il tasto della corsa automatica si va al luogo che la bussola ha davanti, con lo stesso ordine del clic destro sulla
/// mappa. La visuale resta libera. Ci si ferma arrivando, premendo un tasto di movimento, o se qualcuno attacca.
/// </summary>
sealed class Travel(Controller control, FightWatch fights, SquadWatch squad)
{
    /// <summary>Un compagno come meta si muove: spostandosi di tanto, e non piu' spesso di cosi', gli si va dietro.</summary>
    const float MateMoved = 100;
    const long MateTicks = 60;

    readonly TapHold _press = new();
    readonly HashSet<CharacterId> _fighting = [];
    Journey? _journey;
    Compass.Place _place;
    CharacterId _who;
    long _frameAt, _orderedAt;
    float _left;
    double? _seconds;

    public ModKeyAction? Key { get; set; }

    public bool Active => _journey is not null;

    /// <summary>E' il luogo dove si sta andando.</summary>
    public bool Goes(in Compass.Place place) => Active && (_place.Who is { } mate ? place.Who == mate : place.Who is null && place.At == _place.At && place.Name == _place.Name);

    /// <summary>Lascia perdere senza fermare nessuno: un altro ordine prende il posto di questo. Falso se non si viaggiava.</summary>
    public bool Drop()
    {
        bool was = Active;
        _journey = null;
        return was;
    }

    /// <summary>Lascia perdere e ferma il personaggio.</summary>
    public void Halt(Action<SimCommand> enqueue, long tick)
    {
        if (Drop()) enqueue(new StopCommand([_who]) { Tick = tick });
    }

    public void Step(ModFrame frame, CharacterSnapshot self)
    {
        if (control.Host is not { } host) return;
        float dt = _frameAt == 0 ? 0 : (float)Math.Min(Stopwatch.GetElapsedTime(_frameAt).TotalSeconds, 0.1);
        _frameAt = Stopwatch.GetTimestamp();

        Watch(frame, host, self);

        if (!control.Engaged || frame.ModalOpen || frame.TextInputFocused || frame.DialogueOpen || control.Wheel.Open || control.Interaction.ListOpen)
        {
            _press.Cancel();
            return;
        }
        var press = _press.Update(Interaction.Rebound(host, Key) is { } action && host.Session.Bindings.IsHeld(action, host.Session.Input), dt);
        if (press == Press.Hold) Begin(frame, host, self);
        else if (press == Press.Tap)
        {
            if (Active) Stop(frame, "Travel stopped");
            else control.ToggleAutorun();
        }
    }

    void Begin(ModFrame frame, GameHost host, CharacterSnapshot self)
    {
        if (!self.Conscious || !self.CarriedBy.IsNone || Interaction.PlaysDead(self))
        {
            frame.Notify(control.Interaction.WhyDown(host, self), error: true);
            return;
        }
        if (Danger(frame.Snapshot, self) is not null)
        {
            frame.Notify("You can't travel during a fight", error: true);
            return;
        }
        if (control.Compass.Ahead(host.Player) is not { } place)
        {
            frame.Notify("Turn towards a place on the compass first", error: true);
            return;
        }

        // Chi combatte gia' non ferma la partenza; se smette e ricomincia si'.
        _fighting.Clear();
        foreach (var mate in Followers(frame.Snapshot, self))
            if (mate.InCombat) _fighting.Add(mate.Id);
        control.YieldToOrder();
        (_place, _who, _seconds) = (place, self.Id, null);
        _journey = new Journey(Flat(place.At), place.Closest, Flat(self.Position), frame.Snapshot.Tick);
        _left = place.Distance;
        Order(host.Player, frame.Snapshot.Tick);
        frame.Notify($"Travelling to {place.Name}");
    }

    void Order(PlayerInterface player, long now)
    {
        _orderedAt = now;
        var to = _place.At;
        // Come il clic destro sulla mappa: segnalini e luoghi non hanno un'altezza sicura.
        if (_place.Who is null) to.Y = MathF.Max(player.Ground(to.X, to.Z), 100);
        player.Say(new MoveOrder([_who], to) { Tick = player.Session.CommandTick, Points = new Dictionary<CharacterId, Vector3> { [_who] = to } });
    }

    void Watch(ModFrame frame, GameHost host, CharacterSnapshot self)
    {
        if (_journey is not { } journey) return;
        var snapshot = frame.Snapshot;
        if (!self.Conscious || !self.CarriedBy.IsNone)
        {
            Drop();   // a terra non c'e' niente da fermare
            return;
        }
        if (Danger(snapshot, self) is { } danger)
        {
            Stop(frame, $"Travel stopped: {danger}", error: true);
            return;
        }

        if (_place.Who is { } mate && Controller.Character(snapshot, mate) is { } goal)
        {
            bool moved = Vector3.Distance(goal.Position, _place.At) > MateMoved && snapshot.Tick - _orderedAt >= MateTicks;
            if (moved)
            {
                _place = _place with { At = goal.Position };
                journey.To = Flat(goal.Position);
                Order(host.Player, snapshot.Tick);
            }
        }

        var at = Flat(self.Position);
        switch (journey.Step(at, snapshot.Tick, self.Task == CharacterTask.GoTo, self.Task is CharacterTask.Idle or CharacterTask.Wander,
            (float)(host.Session.RoundTripSeconds ?? 0) * 30))
        {
            case JourneyEnd.Arrived:
                Stop(frame, $"Arrived: {_place.Name}");
                return;
            case JourneyEnd.Blocked:
                Stop(frame, $"Travel stopped: no way to get closer to {_place.Name}", error: true);
                return;
            case JourneyEnd.Replaced:
                Drop();
                frame.Notify("Travel stopped: the character has another order");
                return;
        }
        _left = Journey.Length(at, journey.To, self.Path);
        _seconds = journey.Seconds(_left, frame.Speed);
    }

    void Stop(ModFrame frame, string notice, bool error = false)
    {
        var player = control.Host!.Player;
        Halt(player.Say, player.Session.CommandTick);
        frame.Notify(notice, error);
    }

    /// <summary>Chi attacca, o quale compagno si e' messo a combattere; null se va tutto bene.</summary>
    string? Danger(WorldSnapshot snapshot, CharacterSnapshot self)
    {
        foreach (var id in fights.AttackersOf(self.Id))
            if (Controller.Character(snapshot, id) is { Conscious: true } foe) return $"{foe.Name} is attacking you";
        if (self.InCombat) return "you are in a fight";
        if (!Active) return null;
        foreach (var mate in Followers(snapshot, self))
            if (!mate.InCombat) _fighting.Remove(mate.Id);
            else if (!_fighting.Contains(mate.Id)) return $"{mate.Name} is in a fight";
        return null;
    }

    IEnumerable<CharacterSnapshot> Followers(WorldSnapshot snapshot, CharacterSnapshot self) =>
        snapshot.Characters.Where(c => c.Id != self.Id && c.IsPlayer && squad.Of(c.Id)?.Of == self.Id);

    static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    #region Disegno

    bool Shown => Active && control.LookLocked && !control.Interaction.TargetShown;

    /// <summary>Quanto posto prende sotto la bussola.</summary>
    public float Height(PlayerInterface player) => Shown ? 66 * control.Scale(player) : 0;

    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (!Shown) return;
        float s = control.Scale(player), middle = MathF.Round(player.Width / 2f), top = MathF.Round(control.Compass.Bottom(player) + 2 * s);
        var ink = new Vector4(0.95f, 0.93f, 0.85f, 1);
        Interaction.Text(controls, "travel-to", $"Travelling to {_place.Name}", middle, top, s, Compass.Goal);
        string time = _seconds is { } seconds ? $"   {Journey.TimeText(seconds)}" : "";
        Interaction.Text(controls, "travel-left", $"{ControlMath.DistanceText(_left)}{time}", middle, top + 22 * s, s * 0.85f, ink);
        string key = control.Host is { } host && Interaction.Rebound(host, Key) is not null ? $" or [{Interaction.KeyName(host, Key, "U")}]" : "";
        Interaction.Text(controls, "travel-stop", $"Any movement key{key} to stop", middle, top + 42 * s, s * 0.7f, ink with { W = 0.6f });
    }

    #endregion
}
