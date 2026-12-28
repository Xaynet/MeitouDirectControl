using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;

namespace MeitouDirectControl;

/// <summary>L'ingresso del mod: opzioni, tasti, visuale e patch.</summary>
public sealed class DirectControlMod : IMod
{
    public void Initialize(ModContext context)
    {
        var settings = new Settings();
        var saved = context.AddSettings(settings);
        var fights = new FightWatch();
        var loot = new LootWatch();
        var squad = new SquadWatch();
        var control = new Controller(context, settings, fights, loot, squad);

        control.KeepCleanUi = clean => saved.Settings.First(s => s.Key == nameof(Settings.CleanUi)).Set(clean);

        // Prima le patch: se il gioco e' cambiato il mod viene rifiutato intero, invece di restare attivo a meta'.
        Patches.Apply(context.Harmony, control, context.Log);

        var toggle = context.AddKeyAction("toggle", "Direct control: on or off", control.Toggle, Key.G);
        var speed = context.AddKeyAction("walk", "Direct control: walk, jog, run or group", control.ToggleWalk, Key.Z);
        // Il tocco e il tasto tenuto si distinguono solo guardandolo: lo legge Travel.
        var autorun = control.Travel.Key = context.AddKeyAction("autorun", "Direct control: autorun (hold: travel)", _ => { }, Key.U);
        var lockOn = context.AddKeyAction("lockon", "Direct control: lock on target", control.ToggleLockOn, Key.N);
        var shoulder = context.AddKeyAction("shoulder", "Direct control: switch shoulder", control.NextShoulder, Binding.Of(Key.X).With(KeyModifiers.Shift));
        var sneak = context.AddKeyAction("sneak", "Direct control: sneak", control.ToggleSneak, Binding.Of(Key.C).With(KeyModifiers.Shift));

        var cleanUi = context.AddKeyAction("clean-ui", "Direct control: clean or full interface", control.ToggleCleanUi, Binding.Of(Key.G).With(KeyModifiers.Shift));

        // Senza tasto predefinito: E e' gia' della camera, che pero' qui non la usa. Finche' il giocatore non ne sceglie un altro vale E.
        control.Interaction.Key = context.AddKeyAction("interact", "Direct control: interact (E)", _ => { });
        control.Threats.Key = context.AddKeyAction("next-target", "Direct control: next target (Q)", _ => { });
        control.Loot.AllKey = context.AddKeyAction("take-all", "Direct control: take all (R)", _ => { });
        control.Loot.WindowKey = context.AddKeyAction("open-window", "Direct control: open the full loot window (F)", _ => { });
        control.Loot.MoreKey = context.AddKeyAction("more-actions", "Direct control: other loot actions (T)", _ => { });
        control.Wheel.Sheet = Path.GetFullPath(Path.Combine(context.Folder, "wheel.png"));
        control.Wheel.Key = context.AddKeyAction("quick-wheel", "Direct control: quick wheel (Tab)", _ => { });

        control.Command.Key = context.AddKeyAction("command", "Direct control: command companions (V)", _ => { });
        control.Command.SwitchKey = context.AddKeyAction("next-character", "Direct control: next character (X)", _ => { });

        control.Ping.Key = context.AddKeyAction("ping", "Direct control: ping (middle mouse)", _ => { });

        // L'elenco accanto alla ruota. I tasti del loot stanno gia' scritti sotto la sua lista.
        var keys = control.Wheel.Keys;
        keys.Title("Move");
        keys.Add("Speed: walk, jog, run, group", speed);
        keys.Add("Auto-run (hold: go to place ahead)", autorun);
        keys.Add("Sneak", sneak);
        keys.Add("Switch shoulder", shoulder);
        keys.Add("Lock on target", lockOn);
        keys.Title("Act");
        keys.Add("Interact (hold: more actions)", control.Interaction.Key, "E");
        keys.Add("Attack next target", control.Threats.Key, "Q");
        keys.Add("Attack who you aim at", null, "Left click", () => settings.ClickAttacks);
        keys.Add("Ping where you aim", control.Ping.Key, "Middle mouse");
        keys.Title("Companions");
        keys.Add("Order at crosshair (hold: follow me)", control.Command.Key, "V");
        keys.Add("Next character", control.Command.SwitchKey, "X");
        keys.Title("View");
        keys.Add("Direct control on or off", toggle);
        keys.Add("Clean or full interface", cleanUi);
        keys.Add("Hold: free the pointer, show panels", null, "Alt");

        context.AddSystem("fight-watch", _ => FightWatch.ForWorld(), SystemAnchor.End);
        context.AddSystem("loot-watch", _ => LootWatch.ForWorld(context.Log), SystemAnchor.End);
        LootWatch.Register(context);
        FightWatch.Register(context);
        context.AddFrame(control.Frame);
        context.AddCameraModifier(control);
        context.Log("ready: G turns direct control on");
    }
}
