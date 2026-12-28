using System.Diagnostics;
using System.Numerics;
using Meitou.Localisation;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host.Input;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace MeitouDirectControl;

/// <summary>
/// Il mirino, la scritta con nome e azione, e il tasto Interagisci. Il tasto fa quello che farebbe il tasto destro del gioco sullo stesso
/// punto: un tocco da' l'azione mostrata, tenuto apre la lista con tutte le altre (<see cref="ActionList"/>).
/// </summary>
sealed class Interaction(Controller control, Settings settings, FightWatch fights)
{
    /// <summary>Ogni quanti secondi si rilegge cio' che sta sotto il mirino, se non cambia prima.</summary>
    const double RefreshSeconds = 0.1;
    const string Font = "Kenshi_StandardFont_Medium";

    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 0.95f), s_faint = new(0.95f, 0.93f, 0.85f, 0.55f), s_edge = new(0, 0, 0, 0.55f);

    /// <summary>Cio' che sta sotto il mirino: nome, azione del tocco e se si arriva a usarlo da qui.</summary>
    /// <remarks><paramref name="List"/>: il tocco apre la lista; <paramref name="Loot"/>: l'oggetto altrui da rubare tenendo premuto.</remarks>
    /// <remarks><paramref name="Holder"/>: il corpo o la cassa di cui si puo' mostrare il contenuto da qui.</remarks>
    sealed record Aim(string Name, string Verb, Vector4 Colour, bool InReach, bool List, bool Theft, int? Loot, object? Holder, bool Far);

    /// <summary>Da quanto vicino si vede cosa c'e' dentro.</summary>
    const float LootReach = 35;

    /// <summary>Le voci del gioco (in inglese, come le tiene lui) che sono un'aggressione o un reato.</summary>
    static readonly HashSet<string> s_hostile = ["Attack Unprovoked", "Steal", "Kidnap", "Stealth KO", "Stealth Kill", "Knock Out", "Smash"];

    public static readonly Vector4 Red = new(0.95f, 0.27f, 0.2f, 1), s_plate = new(0.04f, 0.035f, 0.03f, 0.82f), s_chosen = new(0.95f, 0.93f, 0.85f, 0.2f);

    Aim? _aim;
    (string Pointer, CharacterId? Who) _aimOf;
    long _aimAt;
    bool _down, _pressed, _theft, _up, _back, _aside;
    ActionList? _list;
    (int Item, float Held)? _steal;
    long _frameAt;

    /// <summary>L'azione da tasti del mod; senza un tasto scelto dal giocatore vale E.</summary>
    public ModKeyAction? Key { get; set; }

    /// <summary>Sotto il mirino c'e' qualcosa che avrebbe l'elenco del loot.</summary>
    public bool AtLoot => _aim?.Holder is not null;

    public bool HidesCursor => settings.Crosshair;

    /// <summary>La lista delle azioni e' aperta: rotella e tasti di movimento scorrono le voci.</summary>
    public bool ListOpen => _list is not null;

    /// <summary>Il tasto Interagisci sta gia' facendo qualcosa.</summary>
    public bool Busy => _list is not null || _steal is not null || _pressed || control.Loot.Pressing;

    /// <summary>Una volta a fotogramma: pressione e rilascio del tasto.</summary>
    public void Step(ModFrame frame)
    {
        if (control.Host is not { } host) return;
        var player = host.Player;

        bool typing = frame.ModalOpen || frame.TextInputFocused || frame.DialogueOpen;
        bool down = !typing && KeyHeld(host, Key, Meitou.Game.Host.Input.Key.E);
        bool fell = down && !_down, rose = !down && _down;
        _down = down;
        float dt = _frameAt == 0 ? 0 : (float)Math.Min(Stopwatch.GetElapsedTime(_frameAt).TotalSeconds, 0.1);
        _frameAt = Stopwatch.GetTimestamp();

        control.Loot.Tend(frame, player, dt);
        if (_list is not null)
        {
            StepList(host, down, dt);
            return;
        }
        if (_steal is { } steal)
        {
            StepSteal(player, steal.Item, steal.Held + dt, down);
            return;
        }

        var wish = control.Loot.Step(frame, host, !_pressed && control.LookLocked ? Look(player)?.Holder : null, down, dt);
        if (wish == LootWish.Actions)
        {
            ShowActions(player);
            return;
        }
        if (wish != LootWish.Nothing || control.Loot.Shown) return;

        if (fell && control.LookLocked && !control.Wheel.Open)
        {
            if (PlayingDead(player) is { } lying)
            {
                // Nel gioco si rialza con un ordine qualunque: questo lo lascia dov'e'. Non coi tasti di movimento, che si tengono premuti
                // anche cadendo e lo farebbero alzare in mezzo ai nemici.
                // Il gioco fa rialzare solo chi e' selezionato.
                if (!frame.Selected.Contains(lying.Id)) player.Say(new SelectCommand([lying.Id]) { Tick = player.Session.CommandTick });
                player.Say(new MoveOrder([lying.Id], lying.Position)
                {
                    Tick = player.Session.CommandTick, Points = new Dictionary<CharacterId, Vector3> { [lying.Id] = lying.Position },
                });
                return;
            }
            _aimAt = 0;
            if (Look(player) is not { InReach: true } aim) return;
            control.YieldToOrder();
            if (aim.Loot is { } item)
            {
                _steal = (item, 0);
                return;
            }
            (_pressed, _theft) = (true, aim.Theft);
            player.MouseDown(MouseButton.Right, player.Mouse, shift: false);
            if (aim.List) OpenNow(player.ContextMenuWindow);
        }
        else if (_pressed && (rose || !control.Engaged))
        {
            _pressed = false;
            _aimAt = 0;
            if (control.Engaged) control.YieldToOrder();
            player.MouseUp(MouseButton.Right, player.Mouse, shift: false);
        }
    }

    /// <summary>Chi si controlla, se si finge morto: e' sveglio e puo' rialzarsi, chi e' svenuto no.</summary>
    CharacterSnapshot? PlayingDead(PlayerInterface player) =>
        Controller.Character(player.Session.CurrentSnapshot, control.Who) is { } self && PlaysDead(self) ? self : null;

    public static bool PlaysDead(CharacterSnapshot c) => c is { Body: { PlayingDead: true, Dead: false }, CarriedBy.IsNone: true };

    /// <summary>Perche' chi e' a terra non puo' farlo.</summary>
    public string WhyDown(GameHost host, CharacterSnapshot self) =>
        PlaysDead(self) ? $"You are playing dead: press {KeyName(host)} to get up first"
        : !self.CarriedBy.IsNone ? "You can't do it while carried" : "You can't do it while knocked out";

    #region Lista delle azioni

    /// <summary>Dall'elenco del loot alla lista con tutte le azioni, finestra completa compresa.</summary>
    void ShowActions(PlayerInterface player)
    {
        control.Loot.Close(player);
        control.YieldToOrder();
        (_pressed, _theft) = (true, control.Loot.Theft);
        player.MouseDown(MouseButton.Right, player.Mouse, shift: false);
        OpenNow(player.ContextMenuWindow);
        if (player.ContextMenuWindow.OpenMenu is not null) return;
        _pressed = false;   // niente menu: si lascia il tasto senza dare ordini
        player.MouseUp(MouseButton.Right, player.Mouse, shift: false);
    }

    /// <summary>Il menu del gioco che aspetta il tasto tenuto si apre subito, senza un ordine al rilascio.</summary>
    static void OpenNow(ContextMenuWindow window)
    {
        if (window._contextPending is not { } pending) return;
        window._contextPending = null;
        window.OpenMenu = pending.Menu(pending.At);
    }

    /// <summary>Il menu che il gioco ha appena aperto per il nostro tasto diventa la lista del mod. I menu aperti col mouse restano suoi.</summary>
    public void TakeMenu()
    {
        if (!_pressed || control.Host is not { } host || host.Player.ContextMenuWindow.OpenMenu is not { } menu) return;

        host.Player.ContextMenuWindow.CloseContextMenu();
        _pressed = false;
        var rows = menu.Verbs.Concat(menu.Beside?.Verbs ?? []).Select(v => Row(v.Caption, v.Give)).ToList();
        if (rows.Count == 0) return;

        _list = new ActionList(menu.Title, rows);
        (_up, _back, _aside) = (Held(host, InputAction.MoveForward), Held(host, InputAction.MoveBack), Aside(host));
        control.YieldToOrder();
    }

    ActionRow Row(string caption, Action give)
    {
        // Il gioco mette la probabilita' dopo una tabulazione.
        var (name, chance) = ContextMenuWindow.SplitChance(caption);
        bool hostile = s_hostile.Contains(name) || (_theft && (name is "Loot" or "Pick Lock"));
        return new ActionRow(name, chance is { } c ? $"{c:0}%" : "", hostile, give);
    }

    void StepList(GameHost host, bool down, float dt)
    {
        if (!control.LookLocked)
        {
            CloseList();
            return;
        }
        bool up = Held(host, InputAction.MoveForward), back = Held(host, InputAction.MoveBack), aside = Aside(host);
        if (up && !_up) _list!.Step(-1);
        if (back && !_back) _list!.Step(1);
        bool leave = aside && !_aside;
        (_up, _back, _aside) = (up, back, aside);
        if (leave)
        {
            CloseList();
            return;
        }

        if (_list!.Update(down, dt) is not { } row) return;
        CloseList();
        row.Give();
    }

    public void Wheel(float steps) => _list?.Wheel(steps);

    /// <summary>Un nemico in piedi, di un'altra fazione. Il gioco aveva lo stesso metodo, tolto in Meitou 0.56.</summary>
    public static bool StandingHostile(PlayerInterface player, CharacterSnapshot c) => !player.IsViewers(c) && c.Conscious && c.HostileToPlayer;

    /// <summary>Il personaggio che si vede sotto il mirino, non chi sta dietro un muro o una cassa.</summary>
    public CharacterSnapshot? Pointed(PlayerInterface player)
    {
        player.Picking.BeginShared();
        try
        {
            return player.Picking.PickAt(player.Mouse).Kind == WorldPicking.Picked.Character && player.Picking.PickWhereAt(player.Mouse, _ => true) is { } hit
                ? Controller.Character(player.Session.CurrentSnapshot, hit.Id) : null;
        }
        finally
        {
            player.Picking.EndShared();
        }
    }

    /// <summary>
    /// Il clic sinistro mentre si guida: su un ostile attacca, su uno dei propri non fa niente, perche' selezionarlo vorrebbe dire passare a guidarlo.
    /// Vero se il gioco non lo deve vedere.
    /// </summary>
    public bool Click()
    {
        if (!settings.ClickAttacks || !control.LookLocked || control.Host is not { } host || Pointed(host.Player) is not { } who) return false;
        if (StandingHostile(host.Player, who))
        {
            if (!Busy) control.Threats.Clicked = who.Id;
            return true;
        }
        return host.Player.IsViewers(who);
    }

    /// <summary>Chiude la lista senza fare niente; falso se non era aperta.</summary>
    public bool CloseList()
    {
        if (_list is null) return false;
        _list = null;
        _aimAt = 0;
        control.YieldToOrder();
        return true;
    }

    /// <summary>Un oggetto altrui si prende solo tenendo premuto fino in fondo.</summary>
    void StepSteal(PlayerInterface player, int item, float held, bool down)
    {
        if (!down || !control.LookLocked)
        {
            _steal = null;
            return;
        }
        _steal = (item, held);
        if (held < ActionList.HoldSeconds) return;

        _steal = null;
        control.YieldToOrder();
        player.Say(new PickUpItemOrder([], item) { Tick = player.Session.CommandTick, Alt = true });
    }

    static bool Held(GameHost host, InputAction action) => host.Session.Bindings.IsHeld(action, host.Session.Input);

    static bool Aside(GameHost host) => Held(host, InputAction.MoveLeft) || Held(host, InputAction.MoveRight);

    #endregion

    /// <summary>Il tasto di un'azione del mod: quello scelto dal giocatore, o <paramref name="usual"/> finche' non ne sceglie uno.</summary>
    public static bool KeyHeld(GameHost host, ModKeyAction? key, Meitou.Game.Host.Input.Key usual) =>
        Rebound(host, key) is { } action ? Held(host, action) : host.Session.Input.IsHeld(Binding.Of(usual));

    /// <summary>L'azione quando il giocatore le ha dato un tasto suo.</summary>
    public static InputAction? Rebound(GameHost host, ModKeyAction? key) => key is not null && host.Session.Bindings.Get(key.Action).Count > 0 ? key.Action : null;

    #region Bersaglio

    /// <summary>Cio' che sta sotto il mirino, o null.</summary>
    Aim? Look(PlayerInterface player)
    {
        var point = player.PointerPanel.Point();
        var now = (point.Name, point.Target);
        if (now == _aimOf && _aimAt != 0 && Stopwatch.GetElapsedTime(_aimAt).TotalSeconds < RefreshSeconds) return _aim;

        (_aimOf, _aimAt) = (now, Stopwatch.GetTimestamp());
        return _aim = Read(player, point.Name);
    }

    Aim? Read(PlayerInterface player, string pointer)
    {
        var at = player.Mouse;
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, control.Who) is not { } self || player.Ray(at) is not { } ray) return null;

        player.Picking.BeginShared();
        try
        {
            var (kind, distance) = player.Picking.PickAt(at);
            if (kind == WorldPicking.Picked.None) return null;

            string name = Name(player, kind, at);
            string? verb = Verb(pointer) ?? (kind == WorldPicking.Picked.Character ? "Actions" : null);
            if (verb is null) return null;

            var who = kind == WorldPicking.Picked.Character && player.Picking.PickWhereAt(at, _ => true) is { } hit
                ? Controller.Character(snapshot, hit.Id) : null;
            // Un tocco non deve mai cominciare un reato: su questi apre la lista, dove si conferma.
            bool list = verb == "Actions" || pointer is "lockpick" or "door_escape" || pointer == "knockout" && who is { HostileToPlayer: false };
            bool theft = who is { IsPlayer: false, HostileToPlayer: false, Conscious: true }
                || kind == WorldPicking.Picked.Container && player.Furniture.PickContainer(at) is { Owner: >= 0 } box && box.Owner != player.Viewer.Faction;
            int? loot = null;
            if (pointer == "steal" && player.GroundItemPicks.PickGroundItem(at) is { } item)
            {
                // Una borsa ha un menu suo (ruba o guarda dentro), gli altri oggetti no.
                if (snapshot.GroundItems.Any(g => g.Id == item && g.HasInventory)) list = true;
                else loot = item;
            }

            float away = Vector3.Distance(ray.Origin + ray.Direction * distance, self.Position);
            object? holder = null;
            if (who is { IsPlayer: false, Down: true, CanOpenInventory: true } && (pointer is "search" or "scavenge")) holder = who.Id;
            else if (kind == WorldPicking.Picked.Container && player.Furniture.PickContainer(at) is { Locked: false } open
                && !player.TownMachines.IsBench(open)) holder = open.Id;
            bool far = holder is not null && !ControlMath.AtHand(ray.Origin + ray.Direction * distance, self.Position, LootReach)
                && !(who is not null && ControlMath.AtHand(who.Position, self.Position, LootReach));
            return new Aim(name, verb, PointerView.PointerColour(pointer), away <= settings.Reach, list, theft, loot, far ? null : holder, far);
        }
        finally
        {
            player.Picking.EndShared();
        }
    }

    static string Name(PlayerInterface player, WorldPicking.Picked kind, Vector2 at)
    {
        string Record(string? record) => record is null ? "" : player.Build.Services?.ShownName(record) ?? "";
        switch (kind)
        {
            case WorldPicking.Picked.Character:
                return player.Picking.PickWhereAt(at, _ => true) is { } hit
                    ? Controller.Character(player.Session.CurrentSnapshot, hit.Id)?.Name ?? "" : "";
            case WorldPicking.Picked.GroundItem:
                int? item = player.GroundItemPicks.PickGroundItem(at);
                foreach (var g in player.Session.CurrentSnapshot.GroundItems)
                    if (g.Id == item) return player.GroundItemPicks.LabelName(g);
                return "";
            case WorldPicking.Picked.Container: return Record(player.Furniture.PickContainer(at)?.Record);
            case WorldPicking.Picked.Bed: return Record(player.Furniture.PickBed(at)?.Record);
            case WorldPicking.Picked.Seat: return Record(player.Furniture.PickSeat(at)?.Record);
            case WorldPicking.Picked.Cage: return Record(player.Furniture.PickCageAt(at)?.Cage.Record);
            case WorldPicking.Picked.Site: return Record(player.Build.PickSite(at)?.Record);
            case WorldPicking.Picked.Rock: return Record(player.Furniture.PickRock(at)?.Record);
            case WorldPicking.Picked.TownMachine: return player.TownMachines.PickAt(at)?.Shown.Name ?? "";
            case WorldPicking.Picked.Door: return "Door";
            default: return "";
        }
    }

    /// <summary>L'azione del tocco, dal puntatore che il gioco mostrerebbe; null quando non ce n'e' una.</summary>
    static string? Verb(string pointer) => pointer switch
    {
        "talk" or "s_talk" => "Talk",
        "attk" => "Attack",
        "med" => "Heal",
        "lift" => "Pick up",
        "search" or "scavenge" => "Search",
        "steal" => "Steal",
        "pick_item" => "Take",
        "door" => "Open or close",
        "lock" => "Locked door",
        "lockpick" => "Pick lock",
        "door_escape" => "Cage",
        "knockout" => "Knock out",
        "mine" => "Mine",
        "build" => "Build",
        "spanner" => "Repair",
        "use" => "Use",
        _ => null,
    };

    #endregion

    #region Disegno

    /// <summary>Aggiunge mirino e scritte ai controlli dell'interfaccia di questo fotogramma; nessuno prende i clic.</summary>
    public void Draw(List<UiControl> controls)
    {
        if (!control.LookLocked || control.Host is not { } host) return;

        var player = host.Player;
        DrawTarget(controls, player);
        DrawOwn(controls, player);
        var centre = new Vector2(MathF.Round(player.Width / 2f), MathF.Round(player.Height / 2f));
        float s = control.Scale(player);
        if (_list is { } list)
        {
            DrawList(controls, list, centre, s, KeyName(host));
            return;
        }
        if (control.Wheel.Open) return;
        if (settings.HitMarker) HitMark(controls, centre, s);
        if (settings.EdgeNotice && control.Blocked is var blocked and not BlockReason.None)
            Text(controls, "blocked", blocked == BlockReason.Steep ? "Too steep" : "Blocked", centre.X, centre.Y - 46 * s, s, s_ink with { W = 0.75f });
        if (PlayingDead(player) is not null)
        {
            // Il mirino resta: serve per comandare i compagni.
            if (settings.Crosshair) Crosshair(controls, centre, s, null);
            if (settings.Prompts)
            {
                Text(controls, "name", "Playing dead", centre.X, centre.Y + 26 * s, s * 1.25f, s_ink);
                Text(controls, "verb", $"[{KeyName(host)}]  Get up", centre.X, centre.Y + 52 * s, s, s_ink);
            }
            control.Command.Draw(controls, player, centre.X, centre.Y + 76 * s, s, named: true);
            return;
        }
        var aim = Look(player);
        if (settings.Crosshair) Crosshair(controls, centre, s, aim);
        if (!settings.Prompts || aim is not { InReach: true })
        {
            control.Command.Draw(controls, player, centre.X, centre.Y + 26 * s, s, named: false);
            return;
        }
        // Del bersaglio che si sta gia' attaccando dice tutto la scritta in alto.
        if (settings.ShowTarget && _aimOf.Pointer == "attk" && Attacked is { } attacked && _aimOf.Who == attacked.Id)
        {
            control.Command.Draw(controls, player, centre.X, centre.Y + 26 * s, s, named: true);
            return;
        }

        if (control.Loot.Shown)
        {
            control.Loot.Draw(controls, player, aim.Name, centre, s, KeyName(host), KeyName(host, control.Loot.AllKey, "R"),
                KeyName(host, control.Loot.WindowKey, "F"), KeyName(host, control.Loot.MoreKey, "T"));
            return;
        }
        float top = centre.Y + 26 * s;
        if (aim.Name.Length > 0)
        {
            Text(controls, "name", control.Loot.Empty ? $"{aim.Name} (empty)" : aim.Name, centre.X, top, s * 1.25f, aim.Colour);
            top += 26 * s;
        }
        string verb = aim.Loot is null ? $"[{KeyName(host)}]  {aim.Verb}" : $"Hold [{KeyName(host)}]  {aim.Verb}";
        Text(controls, "verb", verb, centre.X, top, s, s_ink);
        if (_steal is { } steal)
            Progress(controls, centre.X - 60 * s, top + 26 * s, 120 * s, s, steal.Held / ActionList.HoldSeconds);
        else
        {
            if (control.Loot.WhyNot(player, aim.Far) is { } why)
            {
                Text(controls, "loot-why", why, centre.X, top + 22 * s, s * 0.8f, s_ink with { W = 0.6f });
                top += 20 * s;
            }
            control.Command.Draw(controls, player, centre.X, top + 24 * s, s, named: aim.Name.Length > 0);
        }
    }

    string KeyName(GameHost host) => KeyName(host, Key, "E");

    public static string KeyName(GameHost host, ModKeyAction? key, string usual) => Rebound(host, key) is { } action ? host.Session.Bindings.Format(action) : usual;

    /// <summary>La lista a destra del mirino: la voce scelta e' evidenziata, quelle ostili sono rosse e si riempiono mentre si conferma.</summary>
    static void DrawList(List<UiControl> controls, ActionList list, Vector2 centre, float s, string key)
    {
        const int most = 8;
        int count = Math.Min(most, list.Rows.Count), first = Math.Clamp(list.Selected - most / 2, 0, list.Rows.Count - count);
        float width = 330 * s, row = 28 * s, pad = 10 * s, x = centre.X + 40 * s;
        float height = row * (count + 2) + pad * 2, y = centre.Y - height / 2, inner = width - pad * 2;

        Plate(controls, "list", x, y, width, height, s_plate);
        Text(controls, "list-title", list.Title, x + width / 2, y + pad, s * 1.1f, s_ink, inner);
        y += pad + row;
        for (int i = 0; i < count; i++, y += row)
        {
            var item = list.Rows[first + i];
            bool chosen = first + i == list.Selected;
            if (chosen)
            {
                Plate(controls, "list-chosen", x + pad / 2, y, width - pad, row - 2, s_chosen);
                if (item.Hostile && list.Progress > 0)
                    Plate(controls, "list-hold", x + pad / 2, y, (width - pad) * list.Progress, row - 2, Red with { W = 0.55f });
            }
            var ink = item.Hostile ? Red : s_ink;
            if (!chosen) ink.W = 0.65f;
            Text(controls, $"list-{i}", Loc.Tr(item.Caption), x + width / 2, y + 2 * s, s, ink, inner - pad, "Left");
            if (item.Chance.Length > 0) Text(controls, $"list-chance-{i}", item.Chance, x + width / 2, y + 2 * s, s, ink, inner - pad, "Right");
        }
        string confirm = list.Rows[list.Selected].Hostile ? $"Hold [{key}]" : $"[{key}] Confirm";
        Text(controls, "list-help", $"{confirm}    Wheel: scroll    Esc: cancel", x + width / 2, y + 4 * s, s * 0.8f, s_faint, inner);
    }

    /// <summary>La scritta del bersaglio e' in vista.</summary>
    public bool TargetShown => settings.ShowTarget && control.LookLocked && Attacked is not null;

    /// <summary>Quanto posto prende in alto, sagoma e causa comprese; zero quando non c'e'.</summary>
    public float TargetHeight(PlayerInterface player) => TargetShown ? 60 * Scale(player) : 0;

    /// <summary>Chi si sta attaccando: nome e distanza in alto, e un segno rosso sopra la sua testa.</summary>
    void DrawTarget(List<UiControl> controls, PlayerInterface player)
    {
        if (!settings.ShowTarget || Attacked is not { } foe) return;
        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self) return;

        float s = Scale(player), middle = MathF.Round(player.Width / 2f), width = 200 * s;
        float top = MathF.Round(control.Compass.Bottom(player) + 4 * s);
        const float metre = 10;   // unita' del gioco
        float distance = Vector3.Distance(foe.Position, self.Position) / metre;
        float heading = Heading(controls, player, "Attacking", $"{foe.Name}  -  {distance:0} m", middle, top, s);
        if (fights.ConditionOf(foe.Id) is { } condition)
        {
            float below = top + 24 * s;
            if (settings.FoeHold) HoldBar(controls, "foe", condition, middle - width / 2, below, width, s);
            // La sagoma solo quando ha qualcosa da mostrare, e oltre la fine del nome: uno lungo supera la barra.
            if (condition.Wounded) Body(controls, "foe", condition, MathF.Round(middle + MathF.Max(width, heading) / 2 + 24 * s), top + 4 * s, s * 0.6f);
        }

        if (player.Project(AboveHead(control.Host!, player, foe)) is not { } head) return;
        // Una freccia rivolta in basso, fatta di righe sempre piu' corte.
        const int rows = 6;
        for (int i = 0; i < rows; i++)
        {
            float half = (rows - i) * 2 * s;
            Plate(controls, $"foe-mark-{i}", MathF.Round(head.X - half), MathF.Round(head.Y - (rows - i) * 2 * s), half * 2, 2 * s, Red);
        }
    }

    /// <summary>Appena sopra la testa com'e' disegnata adesso, anche se e' chino; se non e' disegnato, sopra la sua altezza.</summary>
    static Vector3 AboveHead(GameHost host, PlayerInterface player, CharacterSnapshot c) =>
        host.ActiveCharacters?.BonePosition(host.Characters.DrawKey(c.Id), "Bip01 Head") is { } head
            ? head + new Vector3(0, 4, 0) : player.Where(c) + new Vector3(0, c.TagHeight, 0);

    /// <summary>Una parola in rosso e il resto in chiaro, centrate insieme e con un contorno scuro: si leggono su qualunque sfondo. Restituisce la larghezza.</summary>
    static float Heading(List<UiControl> controls, PlayerInterface player, string label, string text, float middle, float top, float s)
    {
        float first = Width(label), second = Width(text), gap = 7 * s, left = middle - (first + gap + second) / 2;
        Outlined("foe-label", label, left + first / 2, first, new Vector4(1, 0.45f, 0.36f, 1));
        Outlined("foe-name", text, left + first + gap + second / 2, second, s_ink with { W = 1 });
        return first + gap + second;

        float Width(string what) => player.CanMeasureUiText && player.MeasureUiText(Font, what, 0, player.StandardPixels, s) is { } size
            ? size.Width + 2 : what.Length * 9 * s;

        void Outlined(string name, string what, float at, float width, Vector4 colour)
        {
            // Un po' di margine: il testo non deve andare a capo ne' essere tagliato.
            width += 20 * s;
            var dark = new Vector4(0, 0, 0, 0.8f);
            Text(controls, name + "-a", what, at - 1, top - 1, s, dark, width);
            Text(controls, name + "-b", what, at + 1, top - 1, s, dark, width);
            Text(controls, name + "-c", what, at - 1, top + 1, s, dark, width);
            Text(controls, name, what, at, top, s, colour, width);
        }
    }

    /// <summary>La scala delle barre: quella di tutto il mod per quella scelta per loro.</summary>
    public float Scale(PlayerInterface player) => control.Scale(player) * settings.HealthSize / 100f;

    /// <summary>
    /// La tenuta del personaggio controllato, in basso al centro, con i pannelli del gioco nascosti e solo quando c'e' qualcosa da sapere.
    /// Con i pannelli in vista la vita e' gia' in quello medico, e questa finirebbe sopra il ritratto.
    /// </summary>
    void DrawOwn(List<UiControl> controls, PlayerInterface player)
    {
        if (!settings.OwnHealth || !control.CleanView || fights.ConditionOf(control.Who) is not { } own) return;
        if (!own.Notable && fights.TargetOf(control.Who) is null
            && Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { InCombat: true }) return;

        float s = Scale(player), width = 180 * s, x = MathF.Round((player.Width - width) / 2f), y = MathF.Round(player.Height * settings.CleanBarHeight / 100f);
        HoldBar(controls, "own", own, x, y, width, s, above: true);
        if (settings.OwnBody && own.Wounded) Body(controls, "own", own, x - 24 * s, y - 30 * s, s * 0.6f);
    }

    /// <summary>La barra di tenuta, sottile, con accanto cio' che la fa scendere; niente scritta quando va tutto bene.</summary>
    static void HoldBar(List<UiControl> controls, string name, Condition condition, float x, float y, float width, float s, bool above = false)
    {
        var (share, cause) = condition.Hold;
        if (condition.State is "Dead" or "Unconscious") share = 0;
        float thick = MathF.Max(3, MathF.Round(4 * s));
        Plate(controls, $"{name}-hold", x - 1, y - 1, width + 2, thick + 2, s_edge);
        Plate(controls, $"{name}-hold-fill", x, y, width * share, thick, Tint(share));

        string[] notes = [condition.State ?? cause, condition.Bleeding ? "bleeding" : "", condition.Hungry ? "hungry" : ""];
        string text = string.Join("  -  ", notes.Where(n => n.Length > 0));
        if (text.Length == 0) return;
        Text(controls, $"{name}-cause", text, x + width / 2, above ? y - 20 * s : y + thick + 2 * s, s * 0.8f, condition.State is null ? s_ink : Red);
    }

    /// <summary>La sagoma, larga 40 e alta 74 intorno a <paramref name="middle"/>: una persona vista di spalle, come dalla camera, o un animale di lato.</summary>
    static void Body(List<UiControl> controls, string name, Condition condition, float middle, float top, float s)
    {
        foreach (var part in condition.Parts)
        {
            var box = condition.Animal ? AnimalBox(part.Slot) : PersonBox(part.Slot);
            if (box is not { } b) continue;
            var colour = part.Out ? new Vector4(0.28f, 0.05f, 0.05f, 0.95f) : Tint(part.Health);
            Bar(controls, $"{name}-{part.Slot}", MathF.Round(middle + b.X * s), MathF.Round(top + b.Y * s), MathF.Round(b.Width * s),
                MathF.Round(b.Height * s), colour);
        }
    }

    static UiRect? PersonBox(BodySlot slot) => slot switch
    {
        BodySlot.Head => new(-6, 0, 12, 13),
        BodySlot.Chest => new(-10, 16, 20, 14),
        BodySlot.Stomach => new(-9, 32, 18, 11),
        BodySlot.LeftArm => new(-18, 16, 6, 27),
        BodySlot.RightArm => new(12, 16, 6, 27),
        BodySlot.LeftLeg => new(-9, 45, 8, 28),
        BodySlot.RightLeg => new(1, 45, 8, 28),
        _ => null,
    };

    /// <summary>Le zampe davanti sono braccia per il gioco; la testa sta a destra.</summary>
    static UiRect? AnimalBox(BodySlot slot) => slot switch
    {
        BodySlot.Head => new(13, 14, 9, 12),
        BodySlot.Chest => new(-2, 22, 13, 18),
        BodySlot.Stomach => new(-18, 22, 14, 18),
        BodySlot.LeftArm => new(0, 43, 4, 20),
        BodySlot.RightArm => new(7, 43, 4, 20),
        BodySlot.LeftLeg => new(-18, 43, 4, 20),
        BodySlot.RightLeg => new(-11, 43, 4, 20),
        _ => null,
    };

    /// <summary>Dal grigio chiaro di una parte sana al giallo, all'arancio e al rosso.</summary>
    public static Vector4 Tint(float health)
    {
        Vector4 well = new(0.72f, 0.74f, 0.68f, 0.95f), yellow = new(0.93f, 0.8f, 0.25f, 0.95f), orange = new(0.93f, 0.5f, 0.15f, 0.95f);
        return health switch
        {
            >= 0.95f => well,
            >= 0.6f => Vector4.Lerp(yellow, well, (health - 0.6f) / 0.35f),
            >= 0.3f => Vector4.Lerp(orange, yellow, (health - 0.3f) / 0.3f),
            _ => Vector4.Lerp(Red with { W = 0.95f }, orange, Math.Max(health, 0) / 0.3f),
        };
    }

    /// <summary>Il personaggio attaccato in questo momento, o null.</summary>
    /// <remarks>Chi sviene tiene in sospeso il suo attacco: finche' e' a terra non sta attaccando nessuno.</remarks>
    CharacterSnapshot? Attacked => control.Host is { } host && fights.TargetOf(control.Who) is { } id
        && Controller.Character(host.Session.CurrentSnapshot, control.Who) is { Conscious: true }
        ? Controller.Character(host.Session.CurrentSnapshot, id) : null;

    /// <summary>Il contorno rosso del bersaglio, insieme a quello di cio' che sta sotto il mirino.</summary>
    public void Outline()
    {
        if (!settings.ShowTarget || !control.Engaged || control.Host is not { } host || !host.Player.UiVisible || Attacked is not { } foe) return;
        long key = host.Characters.DrawKey(foe.Id);
        host.Gpu.HoverKeys = [.. host.Gpu.HoverKeys.Where(k => k.Key != key), (key, Red)];
    }

    static void Progress(List<UiControl> controls, float x, float y, float width, float s, float share)
    {
        Plate(controls, "steal", x, y, width, 6 * s, s_plate);
        Plate(controls, "steal-hold", x, y, width * Math.Clamp(share, 0, 1), 6 * s, Red);
    }

    public static void Plate(List<UiControl> controls, string name, float x, float y, float width, float height, Vector4 colour) =>
        controls.Add(new($"directcontrol-{name}", "Panel", new(x, y, width, height), "", "", "", true, new Dictionary<string, string>(), colour,
            Pickable: false));

    /// <summary>Un punto da solo; quattro tacche del colore dell'azione quando c'e' qualcosa da usare.</summary>
    static void Crosshair(List<UiControl> controls, Vector2 centre, float s, Aim? aim)
    {
        bool live = aim is { InReach: true };
        float dot = MathF.Round(live ? 3 * s : 2 * s);
        Bar(controls, "dot", centre.X - dot / 2, centre.Y - dot / 2, dot, dot, live ? aim!.Colour : s_faint);
        if (!live) return;

        float gap = MathF.Round(7 * s), length = MathF.Round(6 * s), thick = MathF.Round(2 * s);
        Bar(controls, "left", centre.X - gap - length, centre.Y - thick / 2, length, thick, aim!.Colour);
        Bar(controls, "right", centre.X + gap, centre.Y - thick / 2, length, thick, aim.Colour);
        Bar(controls, "up", centre.X - thick / 2, centre.Y - gap - length, thick, length, aim.Colour);
        Bar(controls, "down", centre.X - thick / 2, centre.Y + gap, thick, length, aim.Colour);
    }

    /// <summary>Quattro tratti in diagonale che si spengono subito: il bersaglio ha preso un colpo.</summary>
    void HitMark(List<UiControl> controls, Vector2 centre, float s)
    {
        const double seconds = 0.25;
        if (fights.LandedAt == 0 || Stopwatch.GetElapsedTime(fights.LandedAt).TotalSeconds is var age && age > seconds) return;
        float side = MathF.Max(2, MathF.Round(2 * s)), fade = 1 - (float)(age / seconds);
        for (int corner = 0; corner < 4; corner++)
            for (int step = 0; step < 4; step++)
            {
                float off = MathF.Round(8 * s) + step * side;
                Plate(controls, $"hit-{corner}-{step}", centre.X + (corner % 2 == 0 ? off : -off) - side / 2, centre.Y + (corner < 2 ? off : -off) - side / 2,
                    side, side, s_ink with { W = fade });
            }
    }

    /// <summary>Un rettangolo pieno con un bordo scuro, leggibile anche sulla sabbia chiara.</summary>
    public static void Bar(List<UiControl> controls, string name, float x, float y, float width, float height, Vector4 colour)
    {
        controls.Add(new($"directcontrol-{name}-edge", "Panel", new(x - 1, y - 1, width + 2, height + 2), "", "", "", true,
            new Dictionary<string, string>(), s_edge, Pickable: false));
        controls.Add(new($"directcontrol-{name}", "Panel", new(x, y, width, height), "", "", "", true,
            new Dictionary<string, string>(), colour, Pickable: false));
    }

    public static void Text(List<UiControl> controls, string name, string text, float middle, float top, float scale, Vector4 colour,
        float width = 900, string align = "Center")
    {
        controls.Add(new($"directcontrol-{name}", "TextBox", new(middle - width / 2, top, width, 26 * scale), text, "", "", true,
            new Dictionary<string, string> { ["FontName"] = Font, ["TextAlign"] = align, ["TextShadow"] = "true" },
            Vector4.Zero, colour, Pickable: false, TextScale: scale));
    }

    #endregion
}
