using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Game.Rendering.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Game.Ui.Hud;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace MeitouDirectControl;

/// <summary>
/// La ruota delle azioni rapide: si tiene il tasto, si muove il mouse verso una voce e si lascia. Da' gli stessi ordini dei pulsanti del gioco,
/// che con l'interfaccia pulita non si vedono.
/// </summary>
sealed class QuickWheel(Controller control, Settings settings, Companions squad)
{
    Companions Squad => squad;

    delegate void Act(QuickWheel wheel, ModFrame frame, PlayerInterface player, CharacterSnapshot self);

    /// <summary>Una voce: con <paramref name="Order"/> accende o spegne quell'ordine, altrimenti fa <paramref name="Do"/>.</summary>
    sealed record Entry(string Name, string Hint, CharacterOrders Order = CharacterOrders.None, Act? Do = null, Need Need = Need.Nothing);

    /// <summary>In che stato deve essere chi si guida: le finestre e gli ordini permanenti si usano anche da svenuti, come nel gioco.</summary>
    enum Need { Nothing, Awake, Standing }

    sealed record Page(string Name, Entry[] Entries, bool Squad = false);

    static readonly Entry s_heal = new("Heal", "Bandage or repair: needs a kit, and standing still", Need: Need.Awake,
        Do: (wheel, frame, player, self) => wheel.Treat(frame, player, self));

    static readonly Entry s_speed = new("Speed", "Walk, jog, run, or group: no faster than the slowest companion following you", Do: (wheel, frame, _, self) =>
    {
        if (wheel.Host is { } host) wheel.NextSpeed(frame, host, self);
    });

    /// <summary>Le stesse voci del pannello del gioco, con gli stessi nomi; l'ordine e' quello delle icone in art/wheel.py.</summary>
    static readonly Page[] s_pages =
    [
        new("Orders",
        [
            s_heal,
            new("Block", "Defends only: +20 melee defence, no attacks", CharacterOrders.Block),
            new("Hold", "Holds position, doesn't chase enemies", CharacterOrders.Hold),
            new("Passive", "Never attacks first, only defends", CharacterOrders.Passive),
            new("Jobs", "Does the assigned jobs when idle", CharacterOrders.Jobs),
            new("Ranged", "Uses the crossbow, if there is one", CharacterOrders.Ranged),
            new("Taunt", "Draws enemies to this character", CharacterOrders.Taunt),
            new("Sneak", "Slower, harder to see and hear", CharacterOrders.Sneak),
        ]),
        new("Companions",
        [
            new("Follow", "Follows you, sneaks when you sneak and defends you", Do: (wheel, frame, player, _) => wheel.Squad.Follow(frame, player, guard: false)),
            new("Guard", "Follows you as a bodyguard: also fights whoever attacks them", Do: (wheel, frame, player, _) => wheel.Squad.Follow(frame, player, guard: true)),
            new("Wait", "Stops here and drops every order", Do: (wheel, frame, player, _) => wheel.Squad.Wait(frame, player)),
            new("Go there", "Goes to the point under the crosshair and stays", Do: (wheel, frame, player, _) => wheel.Squad.GoThere(frame, player)),
            new("Attack", "The enemy under the crosshair, or the one you are fighting", Do: (wheel, frame, player, _) => wheel.Squad.Attack(frame, player)),
            new("Medic", "Treats the wounded nearby: needs a kit, and you standing still", Do: (wheel, frame, player, _) => wheel.Squad.Medic(frame, player)),
            new("Carry", "Picks up a downed ally, or puts them down", Do: (wheel, frame, player, _) => wheel.Squad.Carry(frame, player)),
            new("Passive", "Never attacks first, only defends", Do: (wheel, frame, player, _) => wheel.Squad.Passive(frame, player)),
            new("Formation", "How the squad lines up while it follows: picks the next one", Do: (wheel, frame, player, self) => wheel.Squad.Formation(frame, player, self)),
        ], Squad: true),
        new("Menus",
        [
            new("Inventory", "Opens the inventory", Do: (_, _, player, _) => player.ExecuteUiAction("inventory", "")),
            new("Stats", "Opens the character's stats", Do: (_, _, player, _) => player.ExecuteUiAction("stats", "")),
            new("Map", "Opens the world map", Do: (_, _, player, _) => Overview(player, 0)),
            new("Tech", "Opens the research window", Do: (_, _, player, _) => Overview(player, 2)),
            new("Squad", "Opens the squad window", Do: (_, _, player, _) => Overview(player, 4)),
            new("Wiki", "Opens the Kenshi wiki in your web browser", Do: (_, _, _, _) => CommandDock.OpenWiki()),
            new("Rescue", "Picks up the nearest downed ally", Need: Need.Standing, Do: (wheel, frame, player, self) =>
                wheel.Send(frame, player, "Rescue: looking for a downed ally", new RescueJobCommand([self.Id], false) { Tick = player.Session.CommandTick })),
            new("Medic", "Treats the nearest wounded ally", Need: Need.Standing, Do: (wheel, frame, player, self) =>
                wheel.Send(frame, player, "Medic: looking for a wounded ally", new MedicJobCommand([self.Id], false) { Tick = player.Session.CommandTick })),
            new("Prospect", "Shows the resources of this place", Need: Need.Standing, Do: (_, _, player, _) => player.ExecuteUiAction("prospect", "")),
            s_speed,
        ]),
    ];

    static void Overview(PlayerInterface player, int tab)
    {
        CommandDock.ToggleOverviewTab(player, tab);
        player.UpdateMenuPause();
    }

    /// <summary>Un ordine che fa muovere il personaggio: i tasti di movimento gia' premuti non lo annullano.</summary>
    void Send(ModFrame frame, PlayerInterface player, string notice, OrderCommand order)
    {
        control.YieldToOrder();
        player.Say(order);
        frame.Notify(notice);
    }

    GameHost? Host => control.Host;

    void NextSpeed(ModFrame frame, GameHost host, CharacterSnapshot self) => control.NextSpeed(frame, host, self);

    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 1), s_on = new(0.98f, 0.78f, 0.35f, 1);

    WheelPick? _pick;
    CharacterId? _patient;
    bool _down, _mates, _next, _previous;
    int _page, _last;   // quella aperta e l'ultima scelta dal giocatore
    float _scroll;

    /// <summary>L'azione da tasti del mod; senza un tasto scelto dal giocatore vale Tab.</summary>
    public ModKeyAction? Key { get; set; }

    public bool Open => _pick is not null;

    /// <summary>Tab apre la ruota, finche' si guida e il giocatore non sceglie un altro tasto.</summary>
    public bool OwnsTab(GameHost host) => control.LookLocked && Interaction.Rebound(host, Key) is null;

    public void Step(ModFrame frame)
    {
        if (control.Host is not { } host) return;
        bool down = !(frame.ModalOpen || frame.TextInputFocused || frame.DialogueOpen)
            && Interaction.KeyHeld(host, Key, Meitou.Game.Host.Input.Key.Tab);
        bool fell = down && !_down;
        _down = down;
        bool next = Interaction.KeyHeld(host, control.Interaction.Key, Meitou.Game.Host.Input.Key.E);
        bool previous = Interaction.KeyHeld(host, control.Threats.Key, Meitou.Game.Host.Input.Key.Q);
        int choose = Open && s_pages[_page].Squad ? (next && !_next ? 1 : 0) - (previous && !_previous ? 1 : 0) : 0;
        (_next, _previous) = (next, previous);
        if (choose != 0) squad.Choose(host.Player, choose);

        if (_pick is { } pick)
        {
            if (control.LookLocked && down) return;
            _pick = null;
            if (!control.LookLocked || pick.Chosen is not { } chosen) return;
            _last = _page;
            Give(frame, host.Player, s_pages[_page].Entries[chosen]);
        }
        else if (fell && control.LookLocked && !control.Interaction.Busy)
        {
            _patient = Patient(host.Player, frame.Snapshot);
            squad.Aim(host.Player);
            _mates = Controller.Character(frame.Snapshot, control.Who) is { } self && Companions.Mates(host.Player, self).Any();
            // Puntando un compagno si vuole quasi sempre comandarlo; altrimenti si riparte da dove si era.
            Show(squad.AimsAtMate(host.Player) ? Array.FindIndex(s_pages, p => p.Squad) : Has(_last) ? _last : 0);
        }
    }

    /// <summary>Il mouse, finche' la ruota e' aperta.</summary>
    public void Move(Vector2 mouse) => _pick?.Move(mouse);

    /// <summary>La rotella, finche' la ruota e' aperta: uno scatto cambia pagina, in giu' la successiva. Gli scatti parziali si sommano.</summary>
    public void Scroll(float steps)
    {
        _scroll += steps;
        if (MathF.Abs(_scroll) < 1) return;
        Show(_last = Next(_scroll < 0 ? 1 : -1));
    }

    /// <summary>La pagina dei compagni c'e' solo quando se ne ha uno.</summary>
    int Next(int step) => ControlMath.NextPage(_page, step, s_pages.Length, Has);

    bool Has(int page) => _mates || !s_pages[page].Squad;

    /// <summary>Mostra una pagina, sempre col puntatore al centro.</summary>
    void Show(int page)
    {
        (_page, _scroll) = (page, 0);
        _pick = new WheelPick(s_pages[page].Entries.Length);
    }

    /// <summary>Il clic sinistro, finche' la ruota e' aperta: nella pagina dei compagni mette o toglie la spunta al nome evidenziato.</summary>
    public void Click()
    {
        if (Open && s_pages[_page].Squad && control.Host is { } host) squad.Tick(host.Player);
    }

    /// <summary>Chiude senza fare niente; falso se non era aperta.</summary>
    public bool Close()
    {
        bool open = Open;
        _pick = null;
        return open;
    }

    /// <summary>Il ferito sotto il mirino, se non e' un nemico ed e' a portata; altrimenti ci si cura da soli.</summary>
    CharacterId? Patient(PlayerInterface player, WorldSnapshot snapshot)
    {
        if (Controller.Character(snapshot, control.Who) is not { } self || player.Picking.PickWhereAt(player.Mouse, _ => true) is not { } hit) return null;
        return Controller.Character(snapshot, hit.Id) is { HostileToPlayer: false, Body: { Dead: false } body } other
            && (body.NeedsAid || body.NeedsSplint) && Vector3.Distance(other.Position, self.Position) <= settings.Reach ? other.Id : null;
    }

    void Give(ModFrame frame, PlayerInterface player, Entry entry)
    {
        if (Controller.Character(frame.Snapshot, control.Who) is not { } self) return;
        if (control.Host is { } host && !self.Conscious && (entry.Need == Need.Standing || entry.Need == Need.Awake && !Interaction.PlaysDead(self)))
        {
            frame.Notify(control.Interaction.WhyDown(host, self), error: true);
            return;
        }
        if (entry.Do is { } act)
        {
            act(this, frame, player, self);
            return;
        }
        bool on = (self.Orders & entry.Order) == 0;
        player.Say(new OrdersCommand([self.Id], entry.Order, on) { Tick = player.Session.CommandTick });
        frame.Notify($"{entry.Name}: {(on ? "on" : "off")}");
    }

    void Treat(ModFrame frame, PlayerInterface player, CharacterSnapshot self)
    {
        bool lying = Interaction.PlaysDead(self);
        var patient = lying ? self : Controller.Character(frame.Snapshot, _patient) ?? self;
        string whom = patient.Id == self.Id ? "you" : patient.Name;
        if (patient.Body is not { Dead: false } body) return;

        // Kenshi ha due cure: bende (o riparazioni, le sceglie il gioco) e stecche, che servono solo a chi ha il kit.
        bool splint = !lying && body.NeedsSplint && self.HasSplintKit;
        if (!body.NeedsAid && !splint)
        {
            frame.Notify(lying && body.NeedsSplint ? "Get up first to use a splint" : body.NeedsSplint ? "A splint kit is needed" : patient.Id == self.Id ? "You have no wounds to treat" : $"{whom} has no wounds to treat");
            return;
        }
        if (self.InCombat)
        {
            frame.Notify("You can't heal while fighting", error: true);
            return;
        }
        // Del kit il gioco dice qualcosa solo per i personaggi selezionati.
        if (!splint && !self.HasMedkit && player.SelectedIds().Contains(self.Id))
        {
            frame.Notify(body.NeedsRobotAid ? "You have no repair kit" : "You have no first aid kit", error: true);
            return;
        }
        control.YieldToOrder();
        long tick = player.Session.CommandTick;
        if (lying)
        {
            // Un ordine di cura farebbe rialzare chi si finge morto; il lavoro da medico, dato cosi', lo fa curare da sdraiato.
            player.Say(new MedicJobCommand([self.Id], false) { Tick = tick });
            frame.Notify("Healing yourself while playing dead");
            return;
        }
        if (body.NeedsAid) player.Say(new TreatOrder([self.Id], patient.Id) { Tick = tick, Robot = body.NeedsRobotAid });
        if (splint) player.Say(new SplintOrder([self.Id], patient.Id) { Tick = tick, Queued = body.NeedsAid });
        frame.Notify(patient.Id == self.Id ? "Healing: stand still" : $"Healing {whom}: stand still");
    }

    #region Disegno

    /// <summary>Le misure di wheel.png, come le scrive art/wheel.py: una riga di celle grandi per pagina, poi due di icone.</summary>
    const float Cell = 640, Icon = 128, SheetWidth = Cell * 4, SheetHeight = Cell * 3 + Icon * 2;
    const int IconsInRow = (int)(SheetWidth / Icon);

    /// <summary>Le celle grandi: l'anello, e le tre parti disegnate in alto che si girano verso la voce.</summary>
    enum Part { Ring, Wedge, Arc, Tip }

    /// <summary>Il file con le immagini, nella cartella del mod.</summary>
    public string Sheet { get; set; } = "";

    /// <summary>I tasti della mod, scritti a sinistra.</summary>
    public KeyList Keys { get; } = new();

    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (_pick is not { } pick || Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;

        float s = control.Scale(player), size = MathF.Round(330 * s);
        var centre = new Vector2(MathF.Round(player.Width / 2f), MathF.Round(player.Height / 2f));
        int? chosen = pick.Chosen;
        var entries = s_pages[_page].Entries;
        var listeners = s_pages[_page].Squad ? squad.Listeners(player) : [];
        int firstIcon = s_pages.Take(_page).Sum(p => p.Entries.Length);

        Turned("ring", Part.Ring, 0, Vector4.One);
        if (chosen is { } to) Turned("wedge", Part.Wedge, Angle(to), new(0.62f, 0.5f, 0.28f, 0.75f));
        for (int i = 0; i < entries.Length; i++)
        {
            bool on = Lit(entries[i]);
            var ink = on ? s_on : s_ink;
            if (on) Turned($"arc-{i}", Part.Arc, Angle(i), s_on);
            var at = centre + pick.Way(i) * 113 * s;
            float icon = MathF.Round(34 * s);
            Image(controls, $"icon-{i}", new(MathF.Round(at.X - icon / 2), MathF.Round(at.Y - 7 * s - icon / 2), icon, icon),
                new((firstIcon + i) % IconsInRow * Icon, Cell * 3 + (firstIcon + i) / IconsInRow * Icon, Icon, Icon), 0, ink);
            Interaction.Text(controls, $"wheel-name-{i}", entries[i].Name, at.X, at.Y + 10 * s, s * 0.7f, ink, 90 * s);
        }
        if (s_pages[_page].Squad && control.Host is { } host)
            squad.Draw(controls, player, centre.X + size / 2 + 20 * s, centre.Y, s,
                $"[{Interaction.KeyName(host, control.Threats.Key, "Q")}] [{Interaction.KeyName(host, control.Interaction.Key, "E")}]");
        if (settings.KeyList && control.Host is { } keyed) Keys.Draw(controls, keyed, centre.X - size / 2 - 20 * s, centre.Y + size / 2, s);
        if (chosen is not null) Turned("tip", Part.Tip, MathF.Atan2(pick.At.X, -pick.At.Y), s_on);

        if (chosen is not { } picked)
        {
            Interaction.Text(controls, "wheel-picked", s_pages[_page].Name, centre.X, centre.Y - 20 * s, s * 1.05f, s_ink, 130 * s);
            Interaction.Text(controls, "wheel-state", s_pages[_page].Squad ? Companions.Crowd(listeners) : $"{Enumerable.Range(0, _page + 1).Count(Has)} / {Enumerable.Range(0, s_pages.Length).Count(Has)}", centre.X, centre.Y + 2 * s, s * 0.8f, s_ink with { W = 0.65f }, 126 * s);
            Interaction.Text(controls, "wheel-hint", $"Move the mouse, then release    Wheel: {s_pages[Next(1)].Name}", centre.X, centre.Y + size / 2 + 6 * s, s * 0.85f, s_ink with { W = 0.8f }, 600 * s);
            return;
        }
        var entry = entries[picked];
        bool lit = Lit(entry);
        string state = entry.Order != CharacterOrders.None ? lit ? "on" : "off"
            : s_pages[_page].Squad ? About(entry)
            : entry == s_heal && Interaction.PlaysDead(self) ? self.Name
            : entry == s_heal ? Controller.Character(player.Session.CurrentSnapshot, _patient)?.Name ?? self.Name
            : entry == s_speed ? Controller.SpeedName(self.RunSpeed) : "";
        Interaction.Text(controls, "wheel-picked", entry.Name, centre.X, centre.Y - 20 * s, s * 1.05f, s_ink, 130 * s);
        Interaction.Text(controls, "wheel-state", state, centre.X, centre.Y + 2 * s, s * 0.8f, lit ? s_on : s_ink with { W = 0.65f }, 126 * s);
        Interaction.Text(controls, "wheel-hint", entry.Hint, centre.X, centre.Y + size / 2 + 6 * s, s * 0.85f, s_ink, 600 * s);

        bool Lit(Entry entry) => On(self, entry) || s_pages[_page].Squad && entry.Name switch
        {
            "Follow" => squad.Following(listeners, guard: false),
            "Guard" => squad.Following(listeners, guard: true),
            "Passive" => Companions.Has(listeners, CharacterOrders.Passive),
            _ => false,
        };

        // A chi, o contro chi.
        string About(Entry entry) => entry.Name switch
        {
            "Attack" => squad.Foe(player)?.Name ?? "no enemy",
            "Formation" => squad.Formations(player, self),
            "Carry" => squad.Load(player) is var load && load.Loaded.Count > 0 ? "put down" : load.Fallen?.Name ?? "nobody down",
            _ => Companions.Crowd(listeners),
        };

        float Angle(int index) => index * MathF.Tau / entries.Length;
        void Turned(string name, Part part, float angle, Vector4 colour) =>
            Image(controls, name, new(centre.X - size / 2, centre.Y - size / 2, size, size), new((int)part * Cell, _page * Cell, Cell, Cell), angle, colour);
    }

    static bool On(CharacterSnapshot self, Entry entry) => entry.Order != CharacterOrders.None && (self.Orders & entry.Order) != 0;

    /// <summary>Un pezzo di wheel.png, colorato e girato in senso orario; il gioco non disegna niente finche' il file non e' caricato.</summary>
    void Image(List<UiControl> controls, string name, UiRect at, UiRect from, float angle, Vector4 colour)
    {
        static string Number(float value) => value.ToString("0.#####", CultureInfo.InvariantCulture);
        controls.Add(new($"directcontrol-wheel-{name}", "ImageBox", at, "", "", "", true, new Dictionary<string, string>
        {
            ["ImageTexture"] = UiPainter.IconTexture(Sheet),
            ["ImageUv"] = $"{Number(from.X / SheetWidth)} {Number(from.Y / SheetHeight)} {Number(from.Width / SheetWidth)} {Number(from.Height / SheetHeight)}",
            ["ImageAngle"] = Number(angle),
            ["Colour"] = $"{Number(colour.X)} {Number(colour.Y)} {Number(colour.Z)}",
            ["Alpha"] = Number(colour.W),
        }, Vector4.Zero, Pickable: false));
    }

    #endregion
}
