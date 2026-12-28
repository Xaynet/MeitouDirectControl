using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Data.World;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace MeitouDirectControl;

/// <summary>
/// Lo stato del controllo diretto. Gira tutto sul thread del gioco che disegna: non tocca mai il mondo, gli manda soltanto gli ordini
/// che darebbe il giocatore (cosi' salvataggi, percorsi e collisioni restano quelli del gioco).
/// </summary>
sealed class Controller(ModContext context, Settings settings, FightWatch fights, LootWatch loot, SquadWatch squad) : ICameraModifier
{
    /// <summary>Ogni quanti tick (30 al secondo) si ripete l'ordine di movimento, e la svolta che lo ripete subito.</summary>
    const int OrderEvery = 3;
    const float TurnCos = 0.995f;

    /// <summary>Per quanti tick, tornati ad andare dritti, ci si ricorda da che lato si stava girando attorno a qualcosa.</summary>
    const int EdgeMemory = 30;
    const float IndoorReach = 30, LockRange = 400, KeyTurn = 2.2f, WallGap = 2, GroundGap = 2.5f;

    static readonly InputAction[] s_taken =
    [
        InputAction.MoveForward, InputAction.MoveBack, InputAction.MoveLeft, InputAction.MoveRight, InputAction.RotateLeft,
        InputAction.RotateRight, InputAction.PitchUp, InputAction.PitchDown, InputAction.ZoomIn, InputAction.ZoomOut, InputAction.Orbit,
    ];

    /// <summary>La versione, detta all'accensione: cosi' si vede subito quale copia sta usando il gioco.</summary>
    static readonly string s_version = typeof(Controller).Assembly.GetName().Version?.ToString(3) ?? "";

    GameHost? _host;
    bool _active, _moving, _autorun, _placed, _yield;
    int _world = -1, _side = 1;
    CharacterId? _who, _target;
    float _yaw, _pitch = 0.25f, _wanted = 38, _distance = 38, _pivotY;
    Vector2 _mouse, _sent;
    float _wheel;
    long _sentTick = long.MinValue;
    (string Building, int Floor)? _floor;
    readonly LiveCamera _live = new();
    CameraMood _mood;
    FightWatch.Blow? _felt;
    readonly BlockNotice _edge = new();
    readonly Trail _trail = new();
    int _edgeSide;
    long _edgeTick = long.MinValue, _turnTick;

    /// <summary>Perche' il personaggio non va avanti, da mostrare adesso.</summary>
    public BlockReason Blocked => _host is null ? BlockReason.None : _edge.Shown(context.Tick);

    /// <summary>Il controllo diretto guida la camera e il personaggio in questo momento.</summary>
    public bool Engaged { get; private set; }

    /// <summary>Il mouse gira la visuale (falso con Alt, una finestra o un menu aperti).</summary>
    public bool LookLocked { get; private set; }

    /// <summary>Il personaggio controllato.</summary>
    public CharacterId? Who => _who;

    public GameHost? Host => _host;

    /// <summary>Il mirino e il tasto Interagisci.</summary>
    public Interaction Interaction => _interaction ??= new Interaction(this, settings, fights);

    Interaction? _interaction;

    /// <summary>Chi attacca, e il tasto per il bersaglio successivo.</summary>
    public Threats Threats => _threats ??= new Threats(this, settings, fights);

    Threats? _threats;

    /// <summary>Gli ordini ai compagni, e i tasti per darli al volo e per cambiare personaggio.</summary>
    public Companions Squad => _squad ??= new Companions(this, settings, fights, squad);
    public Command Command => _command ??= new Command(this, settings, Squad);

    Companions? _squad;
    Command? _command;

    /// <summary>La ruota delle azioni rapide.</summary>
    public QuickWheel Wheel => _quick ??= new QuickWheel(this, settings, Squad);

    QuickWheel? _quick;

    /// <summary>Il contenuto di corpi e casse sotto il mirino.</summary>
    public QuickLoot Loot => _loot ??= new QuickLoot(this, settings, loot);

    QuickLoot? _loot;

    /// <summary>La bussola in alto.</summary>
    public Compass Compass => _compass ??= new Compass(this, settings);

    Compass? _compass;
    CleanHud? _cleanHud;

    /// <summary>I pannelli del gioco sono nascosti in questo momento (mai con Alt, una finestra o un dialogo aperti).</summary>
    public bool CleanView { get; private set; }

    /// <summary>Cambia l'opzione "Interfaccia pulita" come farebbe il giocatore, cosi' il gioco la salva.</summary>
    public Action<bool>? KeepCleanUi { get; set; }

    /// <summary>Dove guarda la visuale.</summary>
    public float Yaw => _yaw;

    /// <summary>Se la visuale e' agganciata a qualcuno, passa a <paramref name="id"/>.</summary>
    public void LockTo(CharacterId id)
    {
        if (_target is not null) _target = id;
    }
    bool _drawFailed, _drawTold, _greeted, _voiceTold;

    /// <summary>Quanto ingrandire cio' che disegna il mod.</summary>
    public float Scale(PlayerInterface player) => ControlMath.HudScale(player.UiScale, settings.HudSize, player.Height);

    /// <summary>Il ping sul punto mirato.</summary>
    public Ping Ping => _ping ??= new Ping(this);

    Ping? _ping;

    /// <summary>Il viaggio automatico verso un luogo della bussola.</summary>
    public Travel Travel => _travel ??= new Travel(this, fights, squad);

    Travel? _travel;

    /// <summary>Come stanno i compagni, con l'interfaccia pulita.</summary>
    MateStrip Mates => _strip ??= new MateStrip(this, settings, squad);

    MateStrip? _strip;

    /// <summary>Disegna mirino e scritte; un errore le spegne fino alla prossima partita caricata, e lo si dice, senza fermare il gioco.</summary>
    public void DrawInteraction(List<UiControl> controls)
    {
        if (_drawFailed) return;
        int before = controls.Count;
        try
        {
            Interaction.Draw(controls);
            if (_host is null) return;
            if (LookLocked) Threats.Draw(controls, _host.Player);
            Compass.Draw(controls, _host.Player);
            if (LookLocked) Wheel.Draw(controls, _host.Player);
            Travel.Draw(controls, _host.Player);
            Mates.Draw(controls, _host.Player);
            (_cleanHud ??= new CleanHud(this)).Draw(controls, _host.Player);
        }
        catch (Exception e)
        {
            (_drawFailed, _drawTold) = (true, false);
            controls.RemoveRange(before, controls.Count - before);
            context.Log($"crosshair turned off after an error: {e}");
        }
    }

    public void Log(string line) => context.Log(line);

    /// <summary>
    /// Lascia al personaggio l'ordine appena dato: i tasti di movimento gia' premuti non lo annullano, serve lasciarli e premerli di nuovo.
    /// </summary>
    public void YieldToOrder()
    {
        Travel.Drop();
        (_yield, _moving, _autorun) = (true, false, false);
    }

    #region Tasti

    public void Toggle(ModKeyContext key)
    {
        if (_active)
        {
            TurnOff(key.Enqueue);
            key.Frame?.Notify("Direct control: off");
            return;
        }
        if (key.Frame is not { } frame) return;
        _who = null;
        if (Lead(frame) is null)
        {
            frame.Notify("Select one of your characters first", error: true);
            return;
        }
        _active = true;
        _placed = false;
        // La prima volta si dice anche dove trovare il resto.
        frame.Notify($"Direct control {s_version}: on" + (_greeted ? "" : $"  -  hold [{Interaction.KeyName(frame._host, Wheel.Key, "Tab")}] for actions and keys"));
        _greeted = true;
    }

    public void ToggleCleanUi(ModKeyContext key)
    {
        if (!Engaged) return;
        bool clean = !settings.CleanUi;
        KeepCleanUi?.Invoke(clean);
        key.Frame?.Notify(clean ? "Clean interface: hold Alt for the panels" : "Full interface");
    }

    public void ToggleWalk(ModKeyContext key)
    {
        if (Engaged && key.Frame is { } frame && _host is { } host && Character(key.Snapshot, _who) is { } c) NextSpeed(frame, host, c);
    }

    (CharacterId Who, int Mode, long At) _speed;

    /// <summary>La velocita' dopo, nell'ordine del gioco: al passo, corsa leggera, corsa, gruppo.</summary>
    public void NextSpeed(ModFrame frame, GameHost host, CharacterSnapshot c)
    {
        // Nel gioco cambiare velocita' fa anche rialzare chi si finge morto: qui ci si alza solo con E.
        if (Interaction.PlaysDead(c))
        {
            frame.Notify(Interaction.WhyDown(host, c), error: true);
            return;
        }
        // In rete il cambio torna dopo un po': premendo in fretta si conta dall'ultimo chiesto.
        bool recent = _speed.Who == c.Id && System.Diagnostics.Stopwatch.GetElapsedTime(_speed.At).TotalSeconds < 1;
        int mode = ((recent ? _speed.Mode : c.RunSpeed) + 1) % SpeedMode.Count;
        _speed = (c.Id, mode, System.Diagnostics.Stopwatch.GetTimestamp());
        host.Player.Say(new RunSpeedCommand([c.Id], 1) { Tick = host.Player.Session.CommandTick });
        string pace = mode != SpeedMode.Group ? "" : fights.Slowest is not { } slowest ? ", but nobody is following you"
            : slowest == c.Id ? ", you are the slowest" : Character(frame.Snapshot, slowest) is { } mate ? $", at {mate.Name}'s pace" : "";
        frame.Notify($"Speed: {SpeedName(mode)}{pace}");
    }

    public static string SpeedName(int mode) => mode switch { SpeedMode.Walk => "walk", SpeedMode.Run => "jog", SpeedMode.Free => "run", _ => "group" };

    public void ToggleSneak(ModKeyContext key)
    {
        if (Engaged && _who is { } id) key.Enqueue(new OrdersCommand([id], CharacterOrders.Sneak) { Tick = key.Tick });
    }

    public void ToggleAutorun() => _autorun = !_autorun;

    /// <summary>Destra, sinistra, centro.</summary>
    public void NextShoulder(ModKeyContext key)
    {
        if (Engaged) _side = _side switch { 1 => -1, -1 => 0, _ => 1 };
    }

    public void ToggleLockOn(ModKeyContext key)
    {
        if (!Engaged || key.Frame is not { } frame) return;
        if (_target is not null)
        {
            _target = null;
            frame.Notify("Target released");
            return;
        }
        _target = FindTarget(frame);
        if (Character(key.Snapshot, _target) is { } found) frame.Notify($"Target: {found.Name}");
        else frame.Notify("No target in front of you", error: true);
    }

    #endregion

    #region Fotogramma

    /// <summary>Una volta a fotogramma: chi si controlla, chi ha il mouse, e l'ordine di movimento.</summary>
    public void Frame(ModFrame frame)
    {
        _host = frame._host;
        if (_world != frame.WorldNumber)
        {
            // Partita nuova o caricata: gli identificativi di prima non valgono piu'.
            _world = frame.WorldNumber;
            _active = _moving = _autorun = _yield = false;
            _edge.Update(BlockReason.None, 0);
            _edgeTick = long.MinValue;
            _who = _target = null;
            _floor = null;
            Squad.Reset();
            Mates.Reset();
            Travel.Drop();
            (_drawFailed, _voiceTold) = (false, false);
        }
        ActionList.HoldSeconds = settings.HoldSeconds;
        if (_drawFailed && !_drawTold)
        {
            _drawTold = true;
            frame.Notify("Direct control: its display stopped after an error (see log.txt). It comes back when you load a game", error: true);
        }

        // Prima di cambiare personaggio: i compagni di quello di prima si leggono da qui.
        var watched = FightWatch.ViewsOf(frame.Snapshot);
        fights.Take(watched);
        squad.Take(watched);

        var c = _active ? Lead(frame) : null;
        if (_active && c is null) TurnOff(context.Enqueue);

        bool engaged = c is not null && !frame.TitleOpen && !frame.PhotoModeActive && !frame.BuildModeActive
            && !_host.Session.Camera.IsFree && !_host.Transitions.Covered;
        if (engaged && !Engaged) _placed = false;
        if (!engaged && _moving) Halt(context.Enqueue);
        Engaged = engaged;
        fights.Follow(_host.Player, engaged ? c!.Id : null, engaged ? Squad.Party(_host.Player, c!) : []);
        Interaction.TakeMenu();   // prima di guardare i menu aperti: quello del tasto Interagisci diventa la lista
        bool playing = engaged && !frame.Alt && !frame.ModalOpen && !frame.TextInputFocused && !frame.DialogueOpen
            && frame.UiVisible && frame.OpenScreens.Count == 0;
        LookLocked = playing && !frame.ContextMenuOpen && !_host.Player.UiCapturesPointer;
        CleanView = playing && settings.CleanUi;
        Interaction.Step(frame);
        Threats.Step(frame);
        Wheel.Step(frame);
        Command.Step(frame);
        Ping.Step(frame);
        if (c is not null) Travel.Step(frame, c);
        if (!engaged) return;
        WarnAboutVoice(frame);

        _host.Player.Follow = null;   // la visuale e' del mod: quella del gioco le toglierebbe il bersaglio
        Squad.Watch(frame, _host.Player, c!);
        ShowFloor(frame, c!);
        Move(frame, c!);
    }

    /// <summary>In rete il tasto che comanda i compagni e' anche quello per parlare: lo si dice una volta a partita, se e' davvero cosi'.</summary>
    void WarnAboutVoice(ModFrame frame)
    {
        if (_voiceTold || !_host!.Player.Chat.OnServer) return;
        _voiceTold = true;
        if (!_host.Config.VoiceChatEnabled || _host.Config.VoiceActivation) return;
        var bindings = _host.Session.Bindings;
        var talk = bindings.Get(InputAction.PushToTalk);
        bool same = Interaction.Rebound(_host, Command.Key) is { } own ? bindings.Get(own).Any(talk.Contains) : talk.Contains(Binding.Of(Key.V));
        if (same) frame.Notify($"[{Interaction.KeyName(_host, Command.Key, "V")}] commands companions and is also push to talk: change one on the Controls page", error: true);
    }

    void Move(ModFrame frame, CharacterSnapshot c)
    {
        if (Interaction.ListOpen) return;
        bool typing = frame.ModalOpen || frame.TextInputFocused || frame.DialogueOpen;
        float forward = typing ? 0 : Axis(InputAction.MoveForward, InputAction.MoveBack);
        float right = typing ? 0 : Axis(InputAction.MoveRight, InputAction.MoveLeft);
        if (_yield && (forward != 0 || right != 0)) return;
        _yield = false;
        // Lo si tratta come un movimento gia' in corso: se di la' non si passa, o lasciando il tasto, ci si ferma invece di proseguire il viaggio.
        if ((forward != 0 || right != 0) && Travel.Drop()) _moving = true;
        if (forward != 0) _autorun = false;
        if (_autorun && !typing) forward = 1;

        var heading = ControlMath.Heading(_yaw, forward, right);
        if (heading == Vector2.Zero || !c.Conscious || !c.CarriedBy.IsNone)
        {
            if (_moving) Halt(context.Enqueue);
            if (!c.Conscious) _autorun = false;   // rialzandosi non si riparte da soli
            _edge.Update(BlockReason.None, 0);
            _trail.Drop();
            return;
        }
        if (frame.Paused) return;

        _host!.Player.Steering = false;   // i tasti vincono sul tasto destro tenuto premuto
        long tick = frame.Tick;
        bool turned = Vector2.Dot(heading, _sent) < TurnCos;
        if (_moving && tick >= _sentTick && tick - _sentTick < (turned ? 1 : OrderEvery)) return;

        if (tick == _edgeTick) return;   // fermo contro un bordo: si riprova una volta a tick, non a fotogramma

        var from = c.Position;
        float lag = ControlMath.OrderLag(tick - frame.Snapshot.Tick, _host.Session.RoundTripSeconds, frame.Speed), speed = Speed(frame, c);
        // Con un ritardo si conta la velocita' che avra', non quella che si vede: da fermi il primo punto sarebbe raggiunto prima del secondo ordine.
        if (lag > 0.2f) speed = MathF.Max(speed, c.Hud?.Skill?.Athletics is { TotalSpeed: > 0 } legs ? legs.TotalSpeed : 100);
        float ahead = ControlMath.LookAhead(speed, lag), inside = MathF.Min(ahead, IndoorReach + speed * lag);
        var to = new Vector3(from.X + heading.X * ahead, from.Y, from.Z + heading.Y * ahead);
        if (Indoors(from, heading, inside) is { } step)
        {
            _trail.Drop();
            // Contro un muro, o sull'orlo di un vuoto: si scivola di lato, o si resta li' invece di cercare un'altra strada.
            if (Vector3.Distance(step, from) < 1.5f)
            {
                if (AlongEdge(from, heading, inside, tick, around: false) is not { Blocked: false } way)
                {
                    Stand(tick);
                    return;
                }
                step = way.To;
            }
            else _edge.Update(BlockReason.None, tick);
            to = step;
        }
        else if (_trail.Next(from, heading, ahead, tick) is { } trail)
        {
            _edge.Update(BlockReason.None, tick);
            to = trail with { Y = _host.Session.Walkability.TryStand(trail.X, trail.Z, trail.Y, out float y) ? y : trail.Y };
        }
        else if (AlongEdge(from, heading, ahead, tick) is { } way)
        {
            // Una deviazione piccola basta da se'; per il resto su un pendio puo' esserci un passaggio che da qui non si vede.
            if (way.Blocked || MathF.Abs(way.Turn) > 30 || Vector3.Distance(way.To, from) < 18) SeekTrail(from, heading, tick);
            if (way.Blocked)
            {
                Stand(tick);
                return;
            }
            to = way.To;
        }
        else
        {
            // Su un pendio il punto segue il terreno; su un ponte resta all'altezza del personaggio.
            float ground = _host.Session.Camera.GroundAt(to.X, to.Z, from.Y + 10);
            if (MathF.Abs(ground - from.Y) < ahead) to.Y = ground;
        }

        context.Enqueue(new MoveOrder([c.Id], to) { Tick = tick, Points = new Dictionary<CharacterId, Vector3> { [c.Id] = to } });
        (_moving, _sent, _sentTick) = (true, heading, tick);
    }

    /// <summary>Cerca con i percorsi del gioco un passaggio che da qui salga o scenda il pendio: la risposta arriva entro qualche tick.</summary>
    void SeekTrail(Vector3 from, Vector2 heading, long tick)
    {
        var walk = _host!.Session.Walkability;
        if (!settings.SlideAlongEdges || walk.AwaitsMesh(from.X, from.Z) || !TrailWalk.OnSlope(from, heading, walk.TerrainHeight)) return;
        if (!_trail.Free(heading, tick)) return;
        var goals = TrailWalk.Goals(from, heading, walk.TerrainHeight, p => walk.TryStand(p.X, p.Z, p.Y, out float y) ? y : null);
        _trail.Ask(heading, tick, () => TrailWalk.Choose(from, heading, goals,
            (a, b) => walk.FindPath(a, b) is { Found: true, IsProvisional: false } path ? path.Points : null));
    }

    void Stand(long tick)
    {
        _edgeTick = tick;
        if (_moving) Halt(context.Enqueue);
    }

    /// <summary>
    /// La strada lungo il bordo di dove il gioco fa camminare, e l'avviso se non si passa; null dove il gioco non lo sa ancora (zona che si
    /// carica, personaggio finito fuori): li' si ordina il punto dritto davanti e ci pensa lui.
    /// </summary>
    EdgeWalk.Way? AlongEdge(Vector3 from, Vector2 heading, float reach, long tick, bool around = true)
    {
        var walk = _host!.Session.Walkability;
        var way = !settings.SlideAlongEdges || walk.AwaitsMesh(from.X, from.Z) ? null
            : EdgeWalk.Find(from, heading, reach, _edgeSide, p => walk.TryStand(p.X, p.Z, p.Y, out float y) ? y : null, around);
        if (way is not { } found)
        {
            _edge.Update(BlockReason.None, tick);
            return null;
        }

        if (found.Turn != 0) (_edgeSide, _turnTick) = (found.Turn > 0 ? 1 : -1, tick);
        else if (tick < _turnTick || tick - _turnTick > EdgeMemory) _edgeSide = 0;
        // Chi scivola quasi di traverso su un pendio deve sapere perche' non sale; lungo un muro si vede da se'.
        var why = found.Blocked || MathF.Abs(found.Turn) is >= 45 and < 90 ? EdgeWalk.Why(from, heading, walk.TerrainHeight) : BlockReason.None;
        _edge.Update(found.Blocked || why == BlockReason.Steep ? why : BlockReason.None, tick);
        return way;
    }

    /// <summary>
    /// Il punto davanti seguendo i pavimenti dell'edificio, scale comprese; null all'aperto. Con un punto alla quota di partenza le scale
    /// porterebbero sotto la rampa, e il gioco farebbe tornare indietro il personaggio per arrivarci.
    /// </summary>
    Vector3? Indoors(Vector3 from, Vector2 heading, float reach)
    {
        var up = new Vector3(0, 2, 0);
        var near = from + new Vector3(heading.X, 0, heading.Y) * 8;
        var interiors = _host!.Interiors;
        if ((interiors.InteriorAt(from + up) ?? interiors.InteriorAt(near + up)) is not { } room) return null;

        var floor = ControlMath.FollowFloor(from, heading, reach, p =>
        {
            if (room.SurfaceUnder(p) is { } floor) return floor.Y;
            float ground = _host.Session.Camera._ground(p.X, p.Z);
            return MathF.Abs(ground - p.Y) < 4 ? ground : null;   // uscendo si prosegue sul terreno
        });
        var walk = _host.Session.Walkability;
        if (floor is not { } goal || walk.AwaitsMesh(from.X, from.Z)) return floor;
        // Il pavimento continua sotto un bancone o un tavolo: il gioco non ci passa, e per arrivare di la' ci girerebbe attorno.
        return ControlMath.StopAtHole(from, goal, p => walk.TryStand(p.X, p.Z, p.Y, out float y) ? y : null,
            (a, b) => walk.FindPath(a, b) is { Found: true } path ? path.Points : null);
    }

    void Halt(Action<SimCommand> enqueue)
    {
        _moving = false;
        if (settings.StopOnRelease && _who is { } id) enqueue(new StopCommand([id]) { Tick = context.Tick });
    }

    void TurnOff(Action<SimCommand> enqueue)
    {
        if (_moving) Halt(enqueue);
        Travel.Halt(enqueue, context.Tick);
        if (Engaged && _host is not null) _host.Player.Follow = _who;   // il gioco continua a seguire lo stesso personaggio
        _active = _autorun = _yield = Engaged = LookLocked = CleanView = false;
        _target = null;
    }

    /// <summary>Legge la situazione per la visuale e mostra il piano del personaggio, solo quando cambia: PagSu e PagGiu' restano utilizzabili.</summary>
    void ShowFloor(ModFrame frame, CharacterSnapshot c)
    {
        (string, int)? now = frame.InteriorAt(c.Position + new Vector3(0, 2, 0)) is { } room ? (room.Building, room.Floor) : null;
        _mood = new CameraMood(
            Combat: settings.CombatCamera && c.Conscious && (c.InCombat || fights.TargetOf(c.Id) is not null || fights.AttackersOf(c.Id).Count > 0),
            Sneak: settings.SneakCamera && (c.Orders & CharacterOrders.Sneak) != 0,
            Indoors: settings.IndoorCamera && now is not null,
            Speed: settings.RunCamera ? Speed(frame, c) : 0);
        if (!settings.FollowFloor) return;
        if (now == _floor) return;
        _floor = now;
        if (now is { } inside) frame.ViewedFloor = inside.Item2;
    }

    #endregion

    #region Visuale

    /// <summary>Da un tick di controllo: raccoglie mouse e rotella e toglie i tasti alla camera strategica.</summary>
    public void TakeCameraInput(ActionState actions)
    {
        if (!Engaged) return;
        if (LookLocked) _mouse += actions.Input.MouseDelta;
        _wheel += actions.Input.Wheel;
        actions.Input.MouseDelta = Vector2.Zero;
        actions.Input.Wheel = 0;
        foreach (var action in s_taken) actions.Set(action, false, false, false);
    }

    /// <summary>Il puntatore e' stato messo al centro: anche il gioco deve cercare li' cio' che sta sotto.</summary>
    public void PointerCentred(Vector2 window, Vector2 pixels)
    {
        if (_host is null) return;
        _host.Session.Input.SetMousePosition(window.X, window.Y);
        _host.Player.MouseMove(pixels);
    }

    public void ModifyCamera(ref CameraModifierContext view)
    {
        if (!Engaged || _host is null || view.IsFreeCamera || view.IsCinemaActive || view.IsPhotoModeActive) return;
        if (Character(_host.Session.CurrentSnapshot, _who) is not { } c) return;

        float dt = (float)Math.Min(view.DeltaTime, 0.1);
        var feet = _host.Characters.TrackedPosition(c);
        _live.Step(_mood, _wanted, dt);
        if (fights.LastBlow is { } blow && !ReferenceEquals(blow, _felt))
        {
            // Quello che c'era gia' quando si accende il controllo non si sente.
            if (_placed && blow.Who == c.Id && settings.HitShake > 0) _live.Hit(blow.Damage, settings.HitShake / 100f);
            _felt = blow;
        }
        float height = c.TagHeight * settings.Height * (c.Down ? 0.4f : 1) + _live.Lift;
        if (!_placed)
        {
            _live.Reset();
            // Si parte da dove guardava il gioco, alla distanza lasciata l'ultima volta.
            (_yaw, _distance, _pivotY, _placed) = (view.Camera.Yaw, _wanted, feet.Y + height, true);
            (_mouse, _wheel) = (Vector2.Zero, 0);
        }

        Turn(c, feet, dt);
        float y = feet.Y + height;
        // Gradini e cadute si smorzano, uno spostamento netto (scale, teletrasporto) no.
        _pivotY = MathF.Abs(y - _pivotY) > 12 ? y : _pivotY + (y - _pivotY) * ControlMath.Blend(14, dt);

        var pivot = Shoulder(new Vector3(feet.X, _pivotY, feet.Z));
        float room = Room(pivot, ControlMath.Back(_yaw, _pitch), ControlMath.Zoom(_wanted * _live.Distance, 0));
        // Un ostacolo avvicina la visuale subito, poi ci si riallontana con calma.
        _distance = room < _distance ? room : _distance + (room - _distance) * ControlMath.Blend(8, dt);

        view.Camera.Target = pivot;
        view.Camera.Yaw = _yaw + _live.Shake.Yaw;
        view.Camera.Pitch = _pitch + _live.Shake.Pitch;
        view.Camera.Distance = _distance;
        view.FieldOfViewOverride = (settings.FieldOfView + _live.Widen) * MathF.PI / 180;

        // La camera del gioco resta sul personaggio: da li' si caricano le zone, e da li' riparte quando si spegne il mod.
        _host.Session.Camera.Place(new Vector2(feet.X, feet.Z), _yaw, _pitch, _wanted, feet.Y);
    }

    void Turn(CharacterSnapshot c, Vector3 feet, float dt)
    {
        var input = _host!.Session.Input;
        // Anche il movimento che il prossimo tick non ha ancora preso: la visuale risponde a ogni fotogramma, non 30 volte al secondo.
        if (LookLocked) _mouse += input._pending.MouseDelta;
        input._pending.MouseDelta = Vector2.Zero;
        _wheel += input._pending.Wheel;
        input._pending.Wheel = 0;

        if (Interaction.ListOpen)
        {
            Interaction.Wheel(_wheel);
            _wheel = 0;
        }

        if (Loot.TakesWheel && !Wheel.Open)
        {
            Loot.Wheel(_wheel);
            _wheel = 0;
        }

        if (Wheel.Open)
        {
            Wheel.Move(_mouse * settings.Sensitivity);
            Wheel.Scroll(_wheel);
            (_mouse, _wheel) = (Vector2.Zero, 0);
        }

        float speed = 0.003f * settings.Sensitivity;
        _yaw -= _mouse.X * speed;
        _pitch += _mouse.Y * speed * (settings.InvertY ? -1 : 1);
        if (!_host.Player.UiEditing)
        {
            _pitch += Axis(InputAction.PitchUp, InputAction.PitchDown) * KeyTurn * 0.5f * dt;
            _wheel += Axis(InputAction.ZoomIn, InputAction.ZoomOut) * 6 * dt;
        }
        if (_wheel != 0) _wanted = ControlMath.Zoom(_live.TakeOver(_wanted), _wheel);
        (_mouse, _wheel) = (Vector2.Zero, 0);

        if (_target is not null)
        {
            if (Character(_host.Session.CurrentSnapshot, _target) is { } foe && !Dead(foe) && foe.Id != c.Id
                && Vector3.Distance(foe.Position, c.Position) < LockRange * 1.5f)
                _yaw = ControlMath.EaseAngle(_yaw, ControlMath.YawTowards(feet, _host.Characters.TrackedPosition(foe)), 10, dt);
            else _target = null;
        }
        _yaw = ControlMath.Wrap(_yaw);
        _pitch = Math.Clamp(_pitch, ControlMath.MinPitch, ControlMath.MaxPitch);
    }

    /// <summary>Il punto guardato, spostato verso la spalla scelta senza finire dentro un muro.</summary>
    Vector3 Shoulder(Vector3 pivot)
    {
        float side = settings.Shoulder * _side;
        if (side == 0) return pivot;
        var right = ControlMath.Right(_yaw) * MathF.Sign(side);
        var way = new Vector3(right.X, 0, right.Y);
        float reach = MathF.Abs(side);
        if (settings.Collision && _host!.Player.Picking.FaceHit(pivot, way, reach + WallGap) is { } wall)
            reach = Math.Clamp(wall - WallGap, 0, reach);
        return pivot + way * reach;
    }

    /// <summary>Quanto ci si puo' allontanare da <paramref name="pivot"/> prima di un muro o del terreno.</summary>
    float Room(Vector3 pivot, Vector3 back, float wanted)
    {
        if (!settings.Collision) return wanted;
        float room = wanted;
        if (_host!.Player.Picking.FaceHit(pivot, back, wanted + WallGap) is { } wall) room = MathF.Min(room, wall - WallGap);

        var rig = _host.Session.Camera;
        const int steps = 12;
        for (int i = 1; i <= steps; i++)
        {
            float at = room * i / steps;
            var p = pivot + back * at;
            float ground = rig.BasementFloors?.Invoke(p.X, p.Z) ?? rig._ground(p.X, p.Z);
            if (p.Y >= ground + GroundGap) continue;
            room = room * (i - 1) / steps;
            break;
        }
        return MathF.Max(room, 3);
    }

    #endregion

    #region Personaggi

    /// <summary>Il personaggio da controllare: il primo selezionato se e' tuo, altrimenti quello di prima.</summary>
    CharacterSnapshot? Lead(ModFrame frame)
    {
        var selected = frame.Selected;
        if (selected.Count > 0 && selected[0] != _who && Character(frame.Snapshot, selected[0]) is { IsPlayer: true } lead && !Dead(lead))
        {
            if (_moving) Halt(context.Enqueue);
            Travel.Halt(context.Enqueue, context.Tick);
            if (_who is { } before && _host is { } host)
            {
                Squad.HandOver(host.Player, before, lead.Id);
                frame.Notify($"Now controlling {lead.Name}");
            }
            (_who, _target, _autorun) = (lead.Id, null, false);
            return lead;
        }
        return Character(frame.Snapshot, _who) is { IsPlayer: true } same && !Dead(same) ? same : null;
    }

    /// <summary>Chi sta sotto il mirino, altrimenti il piu' vicino al centro dello schermo.</summary>
    CharacterId? FindTarget(ModFrame frame)
    {
        if (Character(frame.Snapshot, _who) is not { } self) return null;
        if (Character(frame.Snapshot, frame.Hovered) is { IsPlayer: false } pointed && !Dead(pointed)) return pointed.Id;

        var centre = frame.ScreenSize / 2;
        float best = frame.ScreenSize.Y * 0.35f;
        CharacterId? found = null;
        foreach (var c in frame.Snapshot.Characters)
        {
            if (c.IsPlayer || Dead(c) || !c.Conscious || Vector3.Distance(c.Position, self.Position) > LockRange) continue;
            if (frame.Project(c.Position + new Vector3(0, KenshiCamera.TrackHeight, 0)) is not { } pixel) continue;
            float off = Vector2.Distance(pixel, centre);
            if (off < best) (best, found) = (off, c.Id);
        }
        return found;
    }

    public static CharacterSnapshot? Character(WorldSnapshot snapshot, CharacterId? id)
    {
        if (id is not { } wanted) return null;
        foreach (var c in snapshot.Characters)
            if (c.Id == wanted) return c;
        return null;
    }

    static bool Dead(CharacterSnapshot c) => c.Body is { Dead: true };

    static float Speed(ModFrame frame, CharacterSnapshot c)
    {
        if (Character(frame.PreviousSnapshot, c.Id) is not { } before) return 0;
        var step = c.Position - before.Position;
        // In rete tra le due posizioni passano piu' tick.
        return new Vector2(step.X, step.Z).Length() * 30 / Math.Max(frame.Snapshot.Tick - frame.PreviousSnapshot.Tick, 1);
    }

    float Axis(InputAction plus, InputAction minus) => (Held(plus) ? 1 : 0) - (Held(minus) ? 1 : 0);

    bool Held(InputAction action) => _host is not null && _host.Session.Bindings.IsHeld(action, _host.Session.Input);

    #endregion
}
