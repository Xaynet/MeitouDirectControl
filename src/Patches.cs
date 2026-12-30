using HarmonyLib;
using Meitou.Game;
using Meitou.Game.Host;
using Meitou.Data.Ui;
using Meitou.Game.Host.Input;
using Meitou.Game.Building;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud;
using Meitou.Simulation;
using System.Numerics;
using System.Reflection;
using CursorMode = Silk.NET.Input.CursorMode;
using EngineKey = Meitou.Game.Host.Input.Key;

namespace MeitouDirectControl;

/// <summary>
/// Le patch per cui non c'e' un'API: tasti della camera, blocco del puntatore, altezza minima dell'occhio, mirino e cio' che gli sta sotto.
/// Tutte lasciano il gioco com'e' quando il controllo diretto non e' in uso.
/// </summary>
static class Patches
{
    static Controller s_control = null!;

    public static void Apply(Harmony harmony, Controller control, Action<string> log)
    {
        s_control = control;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InputBindings), nameof(InputBindings.Resolve)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterResolve)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(HostInput), nameof(HostInput.MouseLook)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterMouseLook)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLoop), nameof(GameLoop.PreparePointer)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforePreparePointer)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLoop), nameof(GameLoop.KeepEyeAboveGround)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeKeepEyeAboveGround)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLoop), nameof(GameLoop.DrawPointer)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeDrawPointer)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PointerView), nameof(PointerView.Point)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforePoint)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PointerView), nameof(PointerView.AddPointerRefill)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterAddPointerRefill)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(WorldPicking), nameof(WorldPicking.PickWhereAt)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforePickWhereAt)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ContextMenuWindow), nameof(ContextMenuWindow.AddContextMenu)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeAddContextMenu)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLoop), nameof(GameLoop.Outline)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterOutline)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerInterface), nameof(PlayerInterface.UiKey)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeUiKey)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(TradeWindows), nameof(TradeWindows.SyncLootScreen)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeSyncLootScreen)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerInterface), nameof(PlayerInterface.MouseDown)),
            prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeMouseDown)));
        // Nelle versioni recenti, con visuale e comandi sullo stesso tasto, il clic destro passa prima di qui. Il metodo prima non c'era.
        if (AccessTools.DeclaredMethod(typeof(HostInput), "SharedPointerDown") is { } shared)
            harmony.Patch(shared, prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeSharedPointerDown)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerInterface), nameof(PlayerInterface.BindUi)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterBindUi)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerInterface), nameof(PlayerInterface.FaithfulBannerStartY)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterFaithfulBannerStartY)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BuildingSelection), nameof(BuildingSelection.HoverOutlines)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterHoverOutlines)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BuildingSelection), nameof(BuildingSelection.OutlinedBuildings)),
            postfix: new HarmonyMethod(typeof(Patches), nameof(AfterOutlinedBuildings)));

        // L'altra interfaccia del gioco, quella di Meitou: se cambia, li' i pannelli restano visibili e il resto del mod funziona.
        try
        {
            foreach (var dock in new[] { typeof(InspectorDock), typeof(SquadDock), typeof(CommandDock), typeof(OutpostDock) })
                harmony.Patch(AccessTools.DeclaredMethod(dock, "Draw"), prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeDockDraw)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HudBanners), nameof(HudBanners.Draw)),
                prefix: new HarmonyMethod(typeof(Patches), nameof(BeforeBannersDraw)));
        }
        catch (Exception e)
        {
            log($"Meitou interface: its panels can't be hidden: {e.Message}");
        }
    }

    /// <summary>Un edificio intero sotto il mirino non si contorna: da vicino riempie lo schermo. Letti, casse, porte e macchine si'.</summary>
    static void AfterHoverOutlines(BuildingSelection.SelectedBuilding building, ref bool __result) => __result &= !(s_control.Engaged && Large(building));

    /// <summary>Lo stesso per l'edificio selezionato con un clic.</summary>
    static void AfterOutlinedBuildings(BuildingSelection __instance, List<(string Key, float Floor, Vector4 Colour)> __result)
    {
        if (s_control.Engaged && __instance.Selected is { } chosen && Large(chosen)) __result.RemoveAll(b => b.Key == chosen.Instance);
    }

    static bool Large(BuildingSelection.SelectedBuilding building) => building.Hull is { Length: > 0 } hull && ControlMath.Extent(hull) > 80;

    /// <summary>I pannelli che il gioco nasconde da se' mentre si costruisce, piu' quello della taglia: li nasconde allo stesso modo.</summary>
    static void AfterBindUi(UiBindings __result)
    {
        if (!s_control.CleanView) return;
        foreach (string name in BuildMode.BuildHiddenHud) __result.Hidden.Add(name);
        __result.Hidden.Add("BountyPanel");
    }

    /// <summary>La bussola sta sotto la scritta di pausa, poi il bersaglio attaccato, poi gli avvisi del gioco.</summary>
    static void AfterFaithfulBannerStartY(PlayerInterface __instance, ref float __result)
    {
        if (s_control.Compass.TakesRoom && __instance.Height > 0)
            __result = s_control.Compass.TakeRoom(__instance, __result * __instance.Height) / __instance.Height;
    }

    static bool BeforeDockDraw() => !s_control.CleanView;

    /// <summary>Come sopra, per l'interfaccia di Meitou: gli avvisi evitano bussola e bersaglio come evitano la scritta di pausa.</summary>
    static void BeforeBannersDraw(PlayerInterface player, float viewportW, float viewportH, ref UiRect pausedBounds)
    {
        if (!s_control.Compass.TakesRoom) return;
        bool paused = pausedBounds.Width > 0 && pausedBounds.Height > 0;
        float top = paused ? pausedBounds.Y + pausedBounds.Height + 4 : viewportH * 0.012f;
        float bottom = s_control.Compass.TakeRoom(player, top), from = paused ? pausedBounds.Y : top;
        pausedBounds = new UiRect(viewportW * 0.2f, from, viewportW * 0.6f, bottom - from);
    }

    /// <summary>I tasti e il mouse della camera strategica vanno al personaggio.</summary>
    static void AfterResolve(ActionState __result) => s_control.TakeCameraInput(__result);

    /// <summary>Il gioco tiene bloccato il puntatore finche' questo e' vero, come mentre si ruota la visuale.</summary>
    static void AfterMouseLook(ref bool __result) => __result |= s_control.LookLocked;

    /// <summary>La camera del mod sta piu' bassa di quanto il gioco permetta, ed evita il terreno da se'.</summary>
    static bool BeforeKeepEyeAboveGround() => !s_control.Engaged;

    /// <summary>Niente cursore del gioco finche' c'e' il mirino; torna da se' appena il puntatore e' libero.</summary>
    static bool BeforeDrawPointer(GameLoop __instance) => !s_control.LookLocked || __instance._orbitAnchor is null || !s_control.Interaction.HidesCursor;

    /// <summary>Con il puntatore bloccato il gioco smette di cercare cosa c'e' sotto, come mentre si ruota la visuale: qui serve.</summary>
    static void BeforePoint(PointerView __instance)
    {
        if (s_control.LookLocked) __instance.Orbiting = false;
    }

    /// <summary>Mirino e scritte, tra i controlli che l'interfaccia rifa' a ogni fotogramma.</summary>
    static void AfterAddPointerRefill(List<UiControl> controls) => s_control.DrawInteraction(controls);

    /// <summary>Il personaggio controllato sta davanti alla visuale: il mirino gli passa attraverso.</summary>
    static void BeforePickWhereAt(ref Func<CharacterSnapshot, bool> accept)
    {
        if (!s_control.LookLocked || s_control.Who is not { } self) return;
        var wanted = accept;
        accept = c => c.Id != self && wanted(c);
    }

    /// <summary>Il menu aperto con il tasto Interagisci non si vede nemmeno per un fotogramma: diventa la lista del mod.</summary>
    static void BeforeAddContextMenu() => s_control.Interaction.TakeMenu();

    /// <summary>Il corpo aperto dal loot rapido non mostra la finestra; quello aperto dal giocatore si'.</summary>
    static bool BeforeSyncLootScreen(TradeWindows __instance) =>
        !__instance._shownLoot.IsNone || s_control.Host is not { } host || !s_control.Loot.HidesWindow(host.Player.Session.CurrentSnapshot.OpenLoot);

    /// <summary>Il contorno del bersaglio attaccato, dopo quello del gioco.</summary>
    static void AfterOutline() => s_control.Interaction.Outline();

    /// <summary>Esc chiude la lista o la ruota invece di aprire il menu di pausa.</summary>
    static bool BeforeUiKey(EngineKey key, ref bool __result)
    {
        // Davanti a un elenco R (ferma il personaggio) prende tutto, F (centra la visuale) apre la finestra e T (ricerca) le altre azioni. Il gioco cosi' non li segna
        // come premuti, quindi lo si fa qui.
        if (s_control.Host is { } host && s_control.Loot.Owns(host, key))
        {
            host.Session.Input.SetKey(key, true);
            __result = true;
            return false;
        }
        // Tab cambia squadra: mentre si guida apre la ruota.
        if (key == EngineKey.Tab && s_control.Host is { } game && s_control.Wheel.OwnsTab(game))
        {
            game.Session.Input.SetKey(key, true);
            __result = true;
            return false;
        }
        if (key != EngineKey.Escape || !(s_control.Interaction.CloseList() || s_control.Wheel.Close())) return true;
        __result = true;
        return false;
    }

    /// <summary>Con la lista o la ruota aperta il tasto destro la chiude, il sinistro spunta i compagni, e nessun clic arriva al mondo; altrimenti il
    /// sinistro su un nemico attacca.</summary>
    static bool BeforeMouseDown(MouseButton button, ref bool __result)
    {
        if (!s_control.Interaction.ListOpen && !s_control.Wheel.Open)
        {
            // Il tasto destro da' un ordine suo: si ferma il viaggio prima, cosi' vale quello anche quando il gioco non fa niente.
            if (button == MouseButton.Right && s_control.Host is { } host) s_control.Travel.Halt(host.Player.Say, host.Player.Session.CommandTick);
            if (button != MouseButton.Left || !s_control.Interaction.Click()) return true;
            __result = true;
            return false;
        }
        if (button == MouseButton.Right && !s_control.Interaction.CloseList()) s_control.Wheel.Close();
        else if (button == MouseButton.Left) s_control.Wheel.Click();
        __result = true;
        return false;
    }

    /// <summary>Con la lista o la ruota aperta anche quel clic segue la strada normale, che la chiude.</summary>
    static bool BeforeSharedPointerDown(ref bool __result)
    {
        if (!s_control.Interaction.ListOpen && !s_control.Wheel.Open) return true;
        __result = false;
        return false;
    }

    /// <summary>La presa del puntatore per i clic con Alt, solo su X11. Meitou 0.59 le ha cambiato nome: si cerca con tutti e due, e senza si va avanti.</summary>
    static readonly FieldInfo? s_altGrab = new[] { "_altClickGrab", "_itemLabelGrab" }
        .Select(name => typeof(GameLoop).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        .FirstOrDefault(field => field is not null);

    /// <summary>Blocca il puntatore al centro dello schermo, dove fa da mirino; a sbloccarlo pensa il gioco.</summary>
    static void BeforePreparePointer(GameLoop __instance)
    {
        var loop = __instance;
        if (!s_control.LookLocked || !loop._windowFocused || loop._window is not { } window || loop._panel?.Modal == true) return;
        if (loop._mice.FirstOrDefault() is not { } mouse) return;

        var centre = new Vector2(window.Size.X, window.Size.Y) / 2;
        if (loop._orbitAnchor == centre) return;

        if (loop._orbitAnchor is null)
        {
            loop._cursorBeforeOrbit = loop._windowCursor;
            (s_altGrab?.GetValue(loop) as X11PointerGrab)?.Update(false);
            mouse.Cursor.CursorMode = loop._windowCursor = CursorMode.Disabled;
            loop._lastMouse = mouse.Position;
        }
        loop._orbitAnchor = centre;
        s_control.PointerCentred(centre, loop.Pixels(centre));
    }
}
