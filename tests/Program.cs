using System.Numerics;
using MeitouDirectControl;

int failed = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "NO  ")} {name}");
    if (!ok) failed++;
}
bool Near(float a, float b, float slack = 1e-3f) => MathF.Abs(a - b) < slack;
bool Same(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < 1e-3f;

Check("W con yaw 0 va verso -Z", Same(ControlMath.Heading(0, 1, 0), new(0, -1)));
Check("D con yaw 0 va verso +X", Same(ControlMath.Heading(0, 0, 1), new(1, 0)));
Check("nessun tasto, nessuna direzione", ControlMath.Heading(1, 0, 0) == Vector2.Zero);
Check("la diagonale non e' piu' veloce", Near(ControlMath.Heading(0.7f, 1, 1).Length(), 1));

bool along = true, aimed = true;
for (float yaw = -3; yaw <= 3; yaw += 0.25f)
{
    // Stessa formula della vista del gioco: si cammina dove si guarda, e D e' davvero la destra dello schermo.
    var forward = -ControlMath.Back(yaw, 0.3f);
    var flat = Vector2.Normalize(new Vector2(forward.X, forward.Z));
    var side = Vector3.Normalize(Vector3.Cross(new Vector3(flat.X, 0, flat.Y), Vector3.UnitY));
    along &= Same(ControlMath.Heading(yaw, 1, 0), flat) && Same(ControlMath.Heading(yaw, 0, 1), new(side.X, side.Z));
    var from = new Vector3(100, 5, -40);
    var to = from + new Vector3(flat.X, 0, flat.Y) * 30;
    aimed &= Near(ControlMath.Wrap(ControlMath.YawTowards(from, to) - yaw), 0);
}
Check("avanti e destra seguono la visuale", along);
Check("l'aggancio guarda il bersaglio", aimed);

Check("la svolta prende la via breve", ControlMath.EaseAngle(3.0f, -3.0f, 5, 0.05f) is var e && (e > 3.0f || e < -3.0f));
float once = ControlMath.EaseAngle(0, 1, 10, 0.1f), twice = ControlMath.EaseAngle(ControlMath.EaseAngle(0, 1, 10, 0.05f), 1, 10, 0.05f);
Check("stessa svolta a 10 e 20 fps", Near(once, twice));
Check("lo zoom resta nei limiti", ControlMath.Zoom(38, 100) == ControlMath.MinDistance && ControlMath.Zoom(38, -100) == ControlMath.MaxDistance);
Check("il punto davanti resta nei limiti", ControlMath.LookAhead(0) == 18 && ControlMath.LookAhead(1000) == 60);

Console.WriteLine(failed == 0 ? "tutto a posto" : $"{failed} falliti");
return failed;
