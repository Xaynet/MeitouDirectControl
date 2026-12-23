using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game;

namespace MeitouDirectControl;

/// <summary>
/// Con i pannelli del gioco nascosti, le poche cose da sapere lo stesso: reati e taglia finche' durano; ora, soldi e velocita' quando cambiano.
/// </summary>
sealed class CleanHud(Controller control)
{
    const double ShowSeconds = 5, FadeSeconds = 1;

    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 1);

    (long Money, double Speed)? _last;
    long _at;

    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (!control.CleanView)
        {
            _last = null;   // al ritorno si mostrano di nuovo
            return;
        }
        float s = MathF.Max(1, player.UiScale), margin = 18 * s, width = 420 * s, bottom = player.Height - 34 * s;

        double speed = player.Session.Simulation.Speed;
        long money = player.Viewer.Money;
        if (_last != (money, speed)) (_last, _at) = ((money, speed), Stopwatch.GetTimestamp());
        double age = Stopwatch.GetElapsedTime(_at).TotalSeconds;
        if (age < ShowSeconds + FadeSeconds)
        {
            var clock = player.Session.Clock;
            string rate = speed is 0 or 1 ? "" : $"   x{speed.ToString("0.#", CultureInfo.InvariantCulture)}";
            Interaction.Text(controls, "clean-clock", $"{clock.DayText}  {clock.TimeText}   c.{money.ToString("N0", CultureInfo.InvariantCulture)}{rate}",
                player.Width - margin - width / 2, bottom, s * 0.9f, s_ink with { W = (float)Math.Clamp((ShowSeconds + FadeSeconds - age) / FadeSeconds, 0, 1) },
                width, "Right");
        }

        if (Controller.Character(player.Session.CurrentSnapshot, control.Who) is not { } self || player.HudPanels.StatusPanelLine(self) is not { } line) return;
        Interaction.Text(controls, "clean-status", $"{line.Label} {line.Value}".Trim(), margin + width / 2, bottom, s * 0.9f, Interaction.Red, width, "Left");
    }
}
