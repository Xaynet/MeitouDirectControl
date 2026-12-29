using System.Diagnostics;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Host;
using Meitou.Game.Host.Input;
using Meitou.Game.Rendering.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace MeitouDirectControl;

/// <summary>
/// Il loot rapido: cosa c'e' nel corpo o nella cassa sotto il mirino, e come prenderlo senza aprire finestre. Si prende con i comandi del gioco,
/// che decide da se' spazio, peso, furto e testimoni.
/// </summary>
sealed class QuickLoot(Controller control, Settings settings, LootWatch watch)
{
    /// <summary>Quanto si aspetta che il personaggio arrivi al corpo; in pausa il tempo non passa.</summary>
    const double WalkSeconds = 5;

    /// <summary>Un corpo aperto nel mondo per noi: la sua finestra non si deve vedere.</summary>
    sealed class Opened(CharacterId body, List<InventoryItemToken> wanted)
    {
        public readonly CharacterId Body = body;
        public readonly List<InventoryItemToken> Wanted = wanted;
        public double Waited, Paused;
        public bool Open, Closing, Told;
    }

    static readonly Vector4 s_money = new(0.98f, 0.78f, 0.35f, 1), s_poor = new(0.54f, 0.52f, 0.48f, 1), s_low = new(0.95f, 0.93f, 0.88f, 1),
        s_fair = new(0.96f, 0.84f, 0.42f, 1), s_good = new(0.71f, 0.86f, 0.38f, 1), s_great = new(0.31f, 0.86f, 0.35f, 1);

    bool _fighting;
    LootPick _pick = new();
    object? _holder;
    long _since;
    bool _told;
    LootContents? _shown, _priced;
    long?[] _values = [];
    Opened? _opened;
    (long Tick, long At, IReadOnlyList<LootItem> Items)? _taken;

    /// <summary>Per quanto il mirino puo' scappare dall'oggetto mentre si tiene premuto, senza ricominciare.</summary>
    const float SlipSeconds = 0.25f;

    float _slipped;
    LootWish _next;   // chiesto mentre il gioco non aveva ancora risposto alla presa di prima
    bool _answered = true;

    public ModKeyAction? AllKey { get; set; }

    /// <summary>Apre la finestra del gioco; senza un tasto scelto dal giocatore vale F.</summary>
    public ModKeyAction? WindowKey { get; set; }

    /// <summary>Apre la lista delle altre azioni; senza un tasto scelto dal giocatore vale T.</summary>
    public ModKeyAction? MoreKey { get; set; }

    /// <summary>L'elenco e' in vista, con almeno un oggetto.</summary>
    public bool Shown => _shown is { Items.Count: > 0 };

    /// <summary>Davanti a un elenco R, F e T sono del loot, finche' il giocatore non sceglie altri tasti.</summary>
    public bool Owns(GameHost host, Meitou.Game.Host.Input.Key key) => Shown && key switch
    {
        Meitou.Game.Host.Input.Key.R => Interaction.Rebound(host, AllKey) is null,
        Meitou.Game.Host.Input.Key.F => Interaction.Rebound(host, WindowKey) is null,
        Meitou.Game.Host.Input.Key.T => Interaction.Rebound(host, MoreKey) is null,
        _ => false,
    };

    public bool Pressing => Shown && _pick.Pressing;

    /// <summary>La rotella serve all'elenco: con un oggetto solo resta allo zoom.</summary>
    public bool TakesWheel => _shown is { Items.Count: > 1 };

    public bool Theft => _shown?.Theft == true;

    /// <summary>Si e' gia' guardato dentro e non c'e' niente.</summary>
    public bool Empty => _shown is { Items.Count: 0 };

    /// <summary>
    /// Perche' davanti a un corpo o a una cassa non c'e' l'elenco, per chi gioca; null se c'e' o non e' previsto. <paramref name="far"/>: e' fuori portata.
    /// </summary>
    public string? WhyNot(PlayerInterface player, bool far)
    {
        if (!settings.QuickLoot) return null;
        if (far) return "Come closer to see what is inside";
        if (_holder is null) return _fighting && control.Interaction.AtLoot ? "Quick loot is off in combat" : null;
        double waited = Stopwatch.GetElapsedTime(_since).TotalSeconds;
        if (_shown is not null || waited < 1.5) return null;

        bool remote = player.Session is not WorldSession;
        if (!_told && waited > 3)
        {
            _told = true;
            var snapshot = player.Session.CurrentSnapshot;
            var views = snapshot.Extras.OfType<LootViews>().FirstOrDefault();
            control.Log($"loot: no contents for {_holder} after {waited:0.0} s; who {control.Who}, remote {remote}, tick {snapshot.Tick}, "
                + $"extras {snapshot.Extras.Count}, sent by the server [{string.Join(", ", snapshot.ModExtras.Select(e => $"{e.Key} {e.Payload.Length} bytes"))}], "
                + $"views {(views is null ? "none" : string.Join(", ", views.All.Select(v => $"{v.Who} at {v.Holder}")))}");
        }
        return remote ? "Waiting for the server" : "Its contents can't be read";
    }

    public void Wheel(float steps)
    {
        int before = _pick.Selected;
        _pick.Wheel(steps, _shown?.Items.Count ?? 0);
        if (_pick.Selected != before) _next = LootWish.Nothing;   // valeva per l'altra voce
    }

    /// <summary>La finestra del loot che il gioco aprirebbe adesso e' nostra: resta nascosta.</summary>
    public bool HidesWindow(CharacterId open) => _opened is { } opened && (open.IsNone || open == opened.Body);

    /// <summary>Una volta a fotogramma. <paramref name="holder"/> e' il corpo o la cassa sotto il mirino, o null.</summary>
    public LootWish Step(ModFrame frame, GameHost host, object? holder, bool one, float dt)
    {
        var player = host.Player;
        var self = Controller.Character(player.Session.CurrentSnapshot, control.Who);
        _fighting = self is { InCombat: true };
        // Nello scontro l'elenco coprirebbe la vista e ruberebbe la rotella.
        bool off = !settings.QuickLoot || !control.LookLocked || control.Wheel.Open || self is not { Conscious: true, InCombat: false };
        if (off) holder = null;

        // Tenendo premuto, un attimo di mirino fuori bersaglio non fa ricominciare. Solo allora: una pressione nuova e' di cio' che si guarda adesso.
        bool slips = !off && _holder is not null && !Equals(holder, _holder) && _pick.Pressing;
        _slipped = slips ? _slipped + dt : 0;
        if (slips && _slipped < SlipSeconds) holder = _holder;

        if (!Equals(holder, _holder))
        {
            (_holder, _pick, _taken, _since, _told) = (holder, new LootPick(), null, Stopwatch.GetTimestamp(), false);
            (_next, _answered) = (LootWish.Nothing, true);
        }
        watch.Follow(player, control.Who, holder);
        _shown = LootWatch.Of(player.Session.CurrentSnapshot, control.Who, holder);
        if (_shown is not { Items.Count: > 0 } shown) return LootWish.Nothing;

        _pick.Fit(shown.Items.Count);
        var wish = _pick.Update(one, Interaction.KeyHeld(host, AllKey, Meitou.Game.Host.Input.Key.R), shown.Theft, dt,
            Interaction.KeyHeld(host, WindowKey, Meitou.Game.Host.Input.Key.F),
            Interaction.KeyHeld(host, MoreKey, Meitou.Game.Host.Input.Key.T));
        if (wish == LootWish.Window) OpenWindow(player, self!.Id, shown.Holder);
        if (wish is LootWish.Window or LootWish.Actions)
        {
            _next = LootWish.Nothing;
            return wish;
        }

        bool settled = true;
        if (_taken is { } taken)
        {
            bool changed = !taken.Items.Select(i => i.Token).SequenceEqual(shown.Items.Select(i => i.Token)), local = player.Session is WorldSession;
            double waited = Stopwatch.GetElapsedTime(taken.At).TotalSeconds;
            settled = LootPick.Settled(changed, local, shown.Tick > taken.Tick, waited);
            if (changed) _answered = true;
            else if (!_answered && LootPick.Refused(changed, local, shown.Tick - taken.Tick, waited))
            {
                _answered = true;
                frame.Notify(shown.Theft ? "Not stolen: somebody is watching. You can try again" : "Not taken: the game refused it", error: true);
            }
        }
        // Chi preme prima della risposta non deve premere di nuovo: si prende appena arriva.
        if (wish == LootWish.Nothing) wish = settled ? _next : LootWish.Nothing;
        if (!settled)
        {
            if (wish != LootWish.Nothing) _next = wish;
            return LootWish.Nothing;
        }
        _next = LootWish.Nothing;
        if (wish != LootWish.Nothing) Ask(frame, player, self!.Id, shown, wish == LootWish.TakeAll);
        return wish;
    }

    /// <summary>Prende l'oggetto scelto, o tutti. Chi non ci sta non si chiede nemmeno: il gioco non lo darebbe, e un furto lo segnerebbe lo stesso.</summary>
    void Ask(ModFrame frame, PlayerInterface player, CharacterId self, LootContents shown, bool all)
    {
        var wanted = all ? shown.Items.Where(i => !i.Worn).ToList() : [shown.Items[_pick.Selected]];
        if (wanted.Count == 0)
        {
            frame.Notify("Only worn gear is left: take it one by one");
            return;
        }
        var fitting = wanted.Where(i => i.Fits).Select(i => i.Token).ToList();
        if (fitting.Count < wanted.Count)
            frame.Notify(all ? $"No room for {(fitting.Count == 0 ? "any of it" : $"{wanted.Count - fitting.Count} of them")}" : $"No room for {wanted[0].Name}", error: true);
        if (fitting.Count > 0) Take(player, self, shown.Holder, fitting);
    }

    /// <summary>La finestra completa, come dal menu del gioco. Un corpo gia' aperto da noi basta smettere di nasconderlo.</summary>
    void OpenWindow(PlayerInterface player, CharacterId self, object holder)
    {
        control.YieldToOrder();
        if (holder is string container) player.ContextMenuWindow.OpenContainer(container, true);
        else if (holder is CharacterId body)
        {
            bool ready = _opened is { Open: true, Closing: false } opened && opened.Body == body;
            _opened = null;
            if (!ready) player.Say(new OpenLootOrder([self], body) { Tick = player.Session.CommandTick });
        }
    }

    void Take(PlayerInterface player, CharacterId self, object holder, List<InventoryItemToken> tokens)
    {
        long tick = player.Session.CommandTick;
        if (holder is string container)
        {
            (_taken, _answered) = ((tick, Stopwatch.GetTimestamp(), _shown!.Items), false);
            // Dall'ultimo: togliere un oggetto sposta quelli che lo seguono.
            foreach (var token in tokens.OrderByDescending(t => t.Index)) player.Say(new TakeFromMachine(self, container, -1, token.Index) { Tick = tick });
        }
        else if (holder is CharacterId body)
        {
            if (_opened is { Open: true, Closing: false } opened && opened.Body == body)
            {
                Take(player, tokens);
                return;
            }
            // Gia' in cammino verso questo corpo: si aggiunge a cio' che prendera' all'arrivo.
            if (_opened is { Open: false } coming && coming.Body == body)
            {
                coming.Wanted.AddRange(tokens.Except(coming.Wanted));
                return;
            }
            control.YieldToOrder();
            _opened = new Opened(body, tokens);
            player.Say(new OpenLootOrder([self], body) { Tick = tick });
        }
    }

    void Take(PlayerInterface player, List<InventoryItemToken> tokens)
    {
        long tick = player.Session.CommandTick;
        (_taken, _answered) = ((tick, Stopwatch.GetTimestamp(), _shown?.Items ?? []), false);
        foreach (var token in tokens) player.Say(new TakeLootItem(token) { Tick = tick });
    }

    /// <summary>Il corpo aperto: appena il personaggio ci arriva prende cio' che si e' chiesto, e si richiude quando si guarda altrove.</summary>
    public void Tend(ModFrame frame, PlayerInterface player, float dt)
    {
        if (_opened is not { } opened) return;

        if (frame.Paused) opened.Paused += dt;
        else opened.Waited += dt;

        bool open = player.Session.CurrentSnapshot.OpenLoot == opened.Body;
        if (opened.Open && !open || !opened.Open && !open && opened.Waited > WalkSeconds)
        {
            _opened = null;
            return;
        }
        if (!open)
        {
            // Accanto al corpo si prende anche in pausa; da piu' lontano il personaggio deve prima arrivarci.
            if (opened is { Paused: > 0.5, Told: false } && frame.Paused)
            {
                opened.Told = true;
                frame.Notify("Too far to take it while paused: it will be taken when the game resumes");
            }
            return;
        }

        opened.Open = true;
        if (opened.Wanted.Count > 0)
        {
            Take(player, [.. opened.Wanted]);
            opened.Wanted.Clear();
        }
        else if (!Equals(_holder, opened.Body)) Close(player);
    }

    /// <summary>Richiude il corpo; la finestra resta nascosta finche' il mondo non l'ha fatto davvero.</summary>
    public void Close(PlayerInterface player)
    {
        if (_opened is not { Open: true, Closing: false } opened) return;
        opened.Closing = true;
        player.Say(new CloseContainer { Tick = player.Session.CommandTick });
    }

    /// <summary>
    /// Quanto renderebbe ogni pila, come nella riga "Sell value" del gioco fuori dai negozi: ogni mercante poi applica i suoi prezzi. Si rifa'
    /// solo quando cambia il contenuto; null dove il gioco non da' un prezzo.
    /// </summary>
    long?[] Values(PlayerInterface player, LootContents shown)
    {
        if (ReferenceEquals(shown, _priced)) return _values;
        _priced = shown;
        return _values = [.. shown.Items.Select(i => LootPick.StackValue(player.PricesOf?.Invoke(TooltipRuntime.ItemTip.Of(i.View))?.Sell, i.Quantity))];
    }

    /// <summary>L'immagine che l'oggetto ha nell'inventario, intera dentro il riquadro; niente finche' il gioco non l'ha caricata.</summary>
    static void Icon(List<UiControl> controls, PlayerInterface player, string name, InventoryItemView item, UiRect box)
    {
        if (player.UiTextures is not { } textures
            || player.ItemCells.ItemIcons?.Choose(item.Record, item.Material, item.Colour, false, item.DyeEnabled) is not { } choice) return;
        string? file = choice.Source == ItemIconSource.File ? choice.File : null;
        string? drawn = choice.Source == ItemIconSource.Render ? UiPainter.RenderedIconTexture(item.Record, item.Material, choice.Colour) : null;
        if (textures.TryGetIconSampled(file, drawn) is not { Width: > 0, Height: > 0 } picture) return;

        float fit = MathF.Min(box.Width / picture.Width, box.Height / picture.Height), width = picture.Width * fit, height = picture.Height * fit;
        var image = new Dictionary<string, string> { ["ImageTexture"] = file is null ? drawn! : UiPainter.IconTexture(file) };
        if (picture.FlipV) image["ImageFlipV"] = "true";
        controls.Add(new($"directcontrol-{name}", "ImageBox",
            new(box.X + (box.Width - width) / 2, box.Y + (box.Height - height) / 2, width, height), "", "", "", true, image, Vector4.Zero, Pickable: false));
    }

    /// <summary>
    /// Il colore del prezzo, dal grigio al verde: quanto rende l'oggetto per il posto che occupa, con soglie fisse e non rispetto agli altri
    /// dell'elenco. Niente rosso, che qui vuol dire furto.
    /// </summary>
    Vector4 Colour(InventoryItemView item, long value)
    {
        if (!settings.LootWorth) return s_money;
        var (cell, kg) = LootPick.Rates(value, item.Width, item.Height, item.Weight);
        return LootPick.Worth(cell, settings.GoodValue, LootPick.Heavy(item.Weight, kg, settings.GoodValue)) switch
        {
            LootWorth.Great => s_great,
            LootWorth.Good => s_good,
            LootWorth.Fair => s_fair,
            LootWorth.Low => s_low,
            _ => s_poor,
        };
    }

    /// <summary>Le righe sotto l'immagine grande: posto, peso, quanto rende per l'uno e per l'altro, e quanto si porterebbe dopo averlo preso.</summary>
    List<(string Label, string Value, Vector4 Colour)> Facts(InventoryItemView item, long? value, Burden? load)
    {
        var facts = Worth(item, value);
        if (!settings.LoadAfter || load is not { } now) return facts;
        var after = now.With(item.Weight);
        // Il livello si scrive solo quando cambia: e' l'avviso. Dal carico medio in poi si rallenta parecchio, e li' diventa rosso.
        bool changes = after.Tier != now.Tier;
        var ink = !changes ? new Vector4(0.95f, 0.93f, 0.85f, 0.95f) : after.Tier >= BurdenTier.Heavy ? Interaction.Red : s_fair;
        facts.Add(("Load", $"{LootPick.Short(now.Weight)} > {LootPick.Short(after.Weight)} kg", ink));
        if (changes) facts.Add(("Becomes", after.Tier.ToString(), ink));
        return facts;
    }

    List<(string Label, string Value, Vector4 Colour)> Worth(InventoryItemView item, long? value)
    {
        var ink = new Vector4(0.95f, 0.93f, 0.85f, 0.95f);
        var facts = new List<(string, string, Vector4)>();
        if (!settings.LootWorth) return facts;
        var rates = value is { } money ? LootPick.Rates(money, item.Width, item.Height, item.Weight) : default;
        bool heavy = value is not null && LootPick.Heavy(item.Weight, rates.Kg, settings.GoodValue);
        facts.Add(("Size", $"{item.Width} x {item.Height}", ink));
        facts.Add(("Weight", $"{LootPick.Short(item.Weight)} kg", heavy ? Interaction.Red : ink));
        if (value is not { } worth) return facts;
        facts.Add(("Per cell", "c." + LootPick.Short(rates.Cell), Colour(item, worth)));
        if (rates.Kg is { } kg) facts.Add(("Per kg", "c." + LootPick.Short(kg), heavy ? Interaction.Red : ink));
        return facts;
    }

    /// <summary>L'elenco accanto al mirino, con lo stesso aspetto della lista delle azioni.</summary>
    public void Draw(List<UiControl> controls, PlayerInterface player, string title, Vector2 centre, float s, string key, string allKey, string windowKey, string moreKey)
    {
        if (_shown is not { Items.Count: > 0 } shown) return;
        const int most = 7;
        int total = shown.Items.Count, count = Math.Min(most, total), first = Math.Clamp(_pick.Selected - most / 2, 0, total - count);
        float width = 420 * s, row = 34 * s, picture = 52 * s, price = 74 * s, extra = 46 * s, pad = 10 * s, x = centre.X + 40 * s, inner = width - pad * 2, middle = x + width / 2;
        float height = row * (count + 1) + 46 * s + pad * 2, y = centre.Y - height / 2;
        var main = shown.Theft ? Interaction.Red : new Vector4(0.95f, 0.93f, 0.85f, 0.95f);

        Interaction.Plate(controls, "loot", x, y, width, height, Interaction.s_plate);
        // L'oggetto scelto anche in grande: nella riga un'arma lunga e' solo una lineetta.
        const float big = 170;
        var values = Values(player, shown);
        float side = x + width + 6 * s;
        if (side + big * s <= player.Width)
        {
            var item = shown.Items[Math.Clamp(_pick.Selected, 0, total - 1)];
            var facts = Facts(item.View, values[Math.Clamp(_pick.Selected, 0, total - 1)], shown.Load);
            Interaction.Plate(controls, "loot-big", side, y, big * s, (130 + 20 * facts.Count) * s, Interaction.s_plate);
            for (int i = 0; i < facts.Count; i++)
            {
                float line = y + (124 + 20 * i) * s, wide = big * s - pad * 2;
                Interaction.Text(controls, $"loot-fact-{i}", facts[i].Label, side + big * s / 2, line, s * 0.75f, s_poor, wide, "Left");
                Interaction.Text(controls, $"loot-fact-value-{i}", facts[i].Value, side + big * s / 2, line, s * 0.8f, facts[i].Colour, wide, "Right");
            }
            Icon(controls, player, "loot-big-icon", item.View, new(side + pad, y + pad, big * s - pad * 2, 110 * s - pad));
        }
        y += pad;
        Interaction.Text(controls, "loot-title", title, middle - 30 * s, y, s * 1.1f, main, inner - 60 * s, "Left");
        if (total > count) Interaction.Text(controls, "loot-count", $"{_pick.Selected + 1} / {total}", middle, y + 2 * s, s * 0.8f, main with { W = 0.55f }, inner, "Right");
        y += row;
        for (int i = 0; i < count; i++, y += row)
        {
            var item = shown.Items[first + i];
            bool chosen = first + i == _pick.Selected;
            if (chosen)
            {
                Interaction.Plate(controls, "loot-chosen", x + pad / 2, y, width - pad, row - 2, Interaction.s_chosen);
                if (_pick.Progress > 0)
                    Interaction.Plate(controls, "loot-hold", x + pad / 2, y, (width - pad) * _pick.Progress, row - 2, Interaction.Red with { W = 0.55f });
            }
            var ink = main with { W = chosen ? 1 : 0.65f };
            string name = item.Quantity > 1 ? $"{item.Name}  x{item.Quantity}" : item.Name;
            string note = !item.Fits ? "full" : item.Chance is { } chance ? $"{chance * 100:0}%" : item.Worn ? "worn" : "";
            float left = x + pad + picture + 8 * s, right = x + width - pad - 4 * s, wide = right - price - extra - left;
            Icon(controls, player, $"loot-icon-{i}", item.View, new(x + pad, y + s, picture, row - 4 * s));
            Interaction.Text(controls, $"loot-{i}", Companions.Short(name, 30), left + wide / 2, y + 6 * s, s * 0.95f, ink, wide, "Left");
            if (note.Length > 0)
                Interaction.Text(controls, $"loot-note-{i}", note, right - price - extra / 2, y + 7 * s, s * 0.8f, (item.Fits ? ink : Interaction.Red) with { W = ink.W * 0.8f }, extra, "Right");
            if (values[first + i] is { } value)
                Interaction.Text(controls, $"loot-value-{i}", LootPick.Money(value), right - price / 2, y + 7 * s, s * 0.85f,
                    Colour(item.View, value) with { W = chosen ? 1 : 0.75f }, price, "Right");
        }
        var faint = main with { W = 0.7f };
        y += 3 * s;
        string hold = shown.Theft ? "Hold " : "";
        Interaction.Text(controls, "loot-help", shown.Theft ? $"Hold [{key}] Steal    Hold [{allKey}] Steal all" : $"[{key}] Take    [{allKey}] Take all",
            middle, y, s * (_pick.Reminds ? 0.95f : 0.85f), _pick.Reminds ? main with { W = 1 } : faint, inner);
        Interaction.Text(controls, "loot-more", (total > 1 ? "Wheel: scroll    " : "") + $"{hold}[{windowKey}] Open    [{moreKey}] More actions",
            middle, y + 21 * s, s * 0.75f, faint with { W = 0.5f }, inner);
    }
}
