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

        context.AddKeyAction("toggle", "Direct control: on or off", control.Toggle, Key.G);
        context.AddKeyAction("walk", "Direct control: walk or run", control.ToggleWalk, Key.Z);
        context.AddKeyAction("autorun", "Direct control: autorun", control.ToggleAutorun, Key.U);
        context.AddKeyAction("lockon", "Direct control: lock on target", control.ToggleLockOn, Key.N);
        context.AddKeyAction("shoulder", "Direct control: switch shoulder", control.NextShoulder, Binding.Of(Key.X).With(KeyModifiers.Shift));
        context.AddKeyAction("sneak", "Direct control: sneak", control.ToggleSneak, Binding.Of(Key.C).With(KeyModifiers.Shift));

        context.AddKeyAction("clean-ui", "Direct control: clean or full interface", control.ToggleCleanUi, Binding.Of(Key.G).With(KeyModifiers.Shift));

        // Senza tasto predefinito: E e' gia' della camera, che pero' qui non la usa. Finche' il giocatore non ne sceglie un altro vale E.
        control.Interaction.Key = context.AddKeyAction("interact", "Direct control: interact (E)", _ => { });
        control.Threats.Key = context.AddKeyAction("next-target", "Direct control: next target (Q)", _ => { });
        control.Loot.AllKey = context.AddKeyAction("take-all", "Direct control: take all (R)", _ => { });
        control.Loot.WindowKey = context.AddKeyAction("open-window", "Direct control: open the full loot window (F)", _ => { });
        control.Loot.MoreKey = context.AddKeyAction("more-actions", "Direct control: other actions on a body or container (T)", _ => { });
        control.Wheel.Sheet = Path.GetFullPath(Path.Combine(context.Folder, "wheel.png"));
        control.Wheel.Key = context.AddKeyAction("quick-wheel", "Direct control: quick wheel (Tab)", _ => { });

        control.Command.Key = context.AddKeyAction("command", "Direct control: command companions (V)", _ => { });
        control.Command.SwitchKey = context.AddKeyAction("next-character", "Direct control: next character (X)", _ => { });

        context.AddSystem("fight-watch", _ => FightWatch.ForWorld(), SystemAnchor.End);
        context.AddSystem("loot-watch", _ => LootWatch.ForWorld(context.Log), SystemAnchor.End);
        LootWatch.Register(context);
        FightWatch.Register(context);
        context.AddFrame(control.Frame);
        context.AddCameraModifier(control);
        context.Log("ready: G turns direct control on");
    }
}
