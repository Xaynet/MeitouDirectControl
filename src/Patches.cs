using HarmonyLib;
using Meitou.Game.Host;
using Meitou.Game.Host.Input;
using Silk.NET.Input;
using System.Numerics;

namespace MeitouDirectControl;

/// <summary>
/// Le quattro patch per cui non c'e' un'API: tasti della camera, blocco del puntatore (due) e altezza minima dell'occhio.
/// Tutte lasciano il gioco com'e' quando il controllo diretto non e' in uso.
/// </summary>
static class Patches
{
    static Controller s_control = null!;

    public static void Apply(Harmony harmony, Controller control)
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
    }

    /// <summary>I tasti e il mouse della camera strategica vanno al personaggio.</summary>
    static void AfterResolve(ActionState __result) => s_control.TakeCameraInput(__result);

    /// <summary>Il gioco tiene bloccato il puntatore finche' questo e' vero, come mentre si ruota la visuale.</summary>
    static void AfterMouseLook(ref bool __result) => __result |= s_control.LookLocked;

    /// <summary>La camera del mod sta piu' bassa di quanto il gioco permetta, ed evita il terreno da se'.</summary>
    static bool BeforeKeepEyeAboveGround() => !s_control.Engaged;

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
            loop._itemLabelGrab?.Update(false);
            mouse.Cursor.CursorMode = loop._windowCursor = CursorMode.Disabled;
            loop._lastMouse = mouse.Position;
        }
        loop._orbitAnchor = centre;
        s_control.PointerCentred(centre, loop.Pixels(centre));
    }
}
