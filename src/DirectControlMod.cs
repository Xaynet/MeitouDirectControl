using Meitou.Game.Host.Input;
using Meitou.Modding;

namespace MeitouDirectControl;

/// <summary>L'ingresso del mod: opzioni, tasti, visuale e patch.</summary>
public sealed class DirectControlMod : IMod
{
    public void Initialize(ModContext context)
    {
        var settings = new Settings();
        context.AddSettings(settings);
        var control = new Controller(context, settings);

        // Prima le patch: se il gioco e' cambiato il mod viene rifiutato intero, invece di restare attivo a meta'.
        Patches.Apply(context.Harmony, control);

        context.AddKeyAction("toggle", "Controllo diretto: attiva", control.Toggle, Key.G);
        context.AddKeyAction("walk", "Controllo diretto: cammina o corri", control.ToggleWalk, Key.Z);
        context.AddKeyAction("autorun", "Controllo diretto: avanza da solo", control.ToggleAutorun, Key.U);
        context.AddKeyAction("lockon", "Controllo diretto: aggancia bersaglio", control.ToggleLockOn, Key.N);
        context.AddKeyAction("shoulder", "Controllo diretto: cambia spalla", control.NextShoulder, Binding.Of(Key.X).With(KeyModifiers.Shift));
        context.AddKeyAction("sneak", "Controllo diretto: furtivita'", control.ToggleSneak, Binding.Of(Key.C).With(KeyModifiers.Shift));

        context.AddFrame(control.Frame);
        context.AddCameraModifier(control);
        context.Log("pronto: G attiva il controllo diretto");
    }
}
