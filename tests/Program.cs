using System.Numerics;
using Meitou.Simulation;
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
Check("il punto davanti resta nei limiti", ControlMath.LookAhead(0, 0) == 18 && ControlMath.LookAhead(1000, 0) == 60
    && ControlMath.LookAhead(1000, 10) == 300);

// Chi cammina verso il punto davanti, con gli ordini che arrivano in ritardo, come fa il gioco: frena a 240 u/s2 per fermarsi sulla meta.
static float Walked(float top, double? ping, double scale, Func<float, float, float> reach)
{
    const float dt = 1 / 30f;
    float at = 0, v = 0, goal = 0, lag = ControlMath.OrderLag(0, ping, scale);
    int delay = (int)Math.Ceiling((ping ?? 0) * scale * 30), every = Math.Max(3, (int)Math.Ceiling(0.05 * scale * 30));
    var seen = new List<float>();
    var due = new Queue<(int Tick, float Goal)>();
    for (int t = 0; t < 600; t++)
    {
        seen.Add(at);
        // La posizione mostrata ha gia' meta' del ritardo, l'ordine ci mette l'altra meta'.
        if (t % every == 0) due.Enqueue((t + delay - delay / 2, seen[Math.Max(t - delay / 2, 0)] + reach(top, lag)));
        while (due.Count > 0 && due.Peek().Tick <= t) goal = due.Dequeue().Goal;
        float left = goal - at, step = 240 * dt;
        float want = left <= 0 ? 0 : MathF.Min(top, -step + MathF.Sqrt(step * step + 2 * 240 * left));
        v = MathF.Abs(want - v) <= step ? want : v + MathF.Sign(want - v) * step;
        at += v * dt;
    }
    return at / (top * 20);
}
bool keeps = true;
foreach (float top in new[] { 60f, 100, 150 })
    foreach (double? ping in new double?[] { null, 0.03, 0.08, 0.15 })
        foreach (double scale in new double[] { 1, 2, 5 })
            keeps &= Walked(top, ping, scale, ControlMath.LookAhead) > 0.95f;
Check("si tiene il passo di chi clicca anche in rete e col tempo accelerato", keeps);
float slow = Walked(100, 0.08, 5, (v, _) => ControlMath.LookAhead(v, 0));
Console.WriteLine($"     prima, ping 80 ms a x5: {slow:P0} della velocita'; adesso {Walked(100, 0.08, 5, ControlMath.LookAhead):P0}");
Check("senza contare il ritardo si restava indietro", slow < 0.9f);

// Una casa: piano terra a 0, rampa da x=10 a x=30 che sale di 20, primo piano a 20 da x=30 a x=50, poi il muro; sotto la rampa si cammina.
float? House(Vector3 p)
{
    if (p.X > 50) return p.Y + 9;                                   // la cima del muro
    float ramp = p.X < 10 ? 0 : MathF.Min(p.X - 10, 20);
    bool onStairs = MathF.Abs(p.Z) < 5;
    if (onStairs && ramp <= p.Y + 10) return ramp;                  // come il gioco: la superficie piu' alta entro 10 sopra i piedi
    return p.X > 30 && p.Y > 10 ? 20 : 0;
}
Vector3 Walk(Vector3 from, float x, float z, float reach) => ControlMath.FollowFloor(from, new Vector2(x, z), reach, House) ?? new(float.NaN);
bool At(Vector3 a, float x, float y) => Near(a.X, x) && Near(a.Y, y);
Check("salendo il punto sta sulla rampa", At(Walk(new(0, 0, 0), 1, 0, 20), 20, 10));
Check("in cima si passa al primo piano", At(Walk(new(20, 10, 0), 1, 0, 20), 40, 20));
Check("si scende dalla stessa rampa", At(Walk(new(40, 20, 0), -1, 0, 30), 10, 0));
Check("ci si ferma davanti al muro", At(Walk(new(40, 20, 0), 1, 0, 30), 50, 20));
Check("non si cade dal lato della rampa", Walk(new(25, 15, 0), 0, 1, 20) is var edge && Near(edge.Y, 15) && edge.Z < 5);
Check("di fianco alla rampa si resta a terra", At(Walk(new(0, 0, 8), 1, 0, 30), 30, 0));
Check("senza pavimento non si inventa un punto", ControlMath.FollowFloor(Vector3.Zero, Vector2.UnitX, 20, _ => null) is null);
Check("una soglia si attraversa", ControlMath.FollowFloor(Vector3.Zero, Vector2.UnitX, 20, p => p.X is > 7 and < 13 ? null : 0) is { X: 20 });

// Il bordo del terreno: un piano, con quello che ogni prova ci toglie.
EdgeWalk.Way Edge(Func<Vector3, float?> land, float x = 1, float z = 0, int side = 1, Vector3 at = default) =>
    EdgeWalk.Find(at, Vector2.Normalize(new(x, z)), 40, side, land)!.Value;
Check("sul piano si va dritti", Edge(_ => 0) is { Blocked: false, Turn: 0, To.X: 40 });
Check("una salita che il gioco permette si fa", Edge(p => p.X * 0.8f) is { Blocked: false, Turn: 0 } up && Near(up.To.Y, 32));
Check("il bordo preso di sbieco si segue", Edge(p => p.X > 3 ? null : 0, 1, 1) is { Blocked: false, Turn: > 0 and <= 60 } slid && slid.To.Z > 15);
Check("anche dall'altra parte", Edge(p => p.X > 3 ? null : 0, 1, -1) is { Blocked: false, Turn: < 0 } other && other.To.Z < -15);
Check("contro un muro preso di petto ci si ferma", Edge(p => p.X > 1 ? null : 0) is { Blocked: true });
Check("prima ci si arriva vicino", Edge(p => p.X > 17 ? null : 0) is { Blocked: false } near && near.To.X > 4);
Check("un sasso si aggira", Edge(p => new Vector2(p.X - 8, p.Z).Length() < 7 ? null : 0) is { Blocked: false } skirt && skirt.Turn != 0);
Check("a parita' si tiene il lato gia' preso", Edge(p => new Vector2(p.X - 8, p.Z).Length() < 7 ? null : 0, side: -1).Turn < 0);
Check("in un angolo chiuso ci si ferma", Edge(p => p.X > 1 || MathF.Abs(p.Z) > 3 ? null : 0) is { Blocked: true });
Check("un gradino troppo alto non si salta", Edge(p => p.X > 1 ? 10 : 0) is { Blocked: true });
Check("fuori da dove si cammina decide il gioco", EdgeWalk.Find(default, Vector2.UnitX, 40, 1, _ => null) is null);
// Camminando davvero lungo un bordo non si deve oscillare ne' uscirne.
var walker = Vector3.Zero;
bool inside = true, steady = true;
for (int i = 0; i < 60; i++)
{
    var way = Edge(p => p.X > 3 ? null : 0, 1, 1, 1, walker);
    var move = way.To - walker;
    steady &= !way.Blocked && move.Z >= 0;
    walker += Vector3.Normalize(move) * MathF.Min(move.Length(), 4);
    inside &= walker.X <= 3.01f;
}
Check("lungo il bordo si avanza senza oscillare", steady && inside && walker.Z > 150);
// Come nel gioco: a ogni ordine si fa un pezzo di strada e si ricalcola, ricordando il lato.
int checks = 0;
(Vector3 End, bool Stopped, bool Back) Stroll(Func<Vector3, float?> land, int steps, float pace)
{
    var at = Vector3.Zero;
    int lane = 0, last = 0;
    bool turned = false;
    for (int i = 0; i < steps; i++)
    {
        checks = 0;
        var way = EdgeWalk.Find(at, Vector2.UnitX, 40, lane, p => { checks++; return land(p); })!.Value;
        if (way.Blocked) return (at, true, turned);
        int now = MathF.Sign(way.Turn);
        if (now != 0) (turned, lane, last) = (turned || last != 0 && now != last, now, now);
        var move = way.To - at;
        var to = at + Vector3.Normalize(move) * MathF.Min(move.Length(), pace);
        if (land(to) is not null) at = to;
    }
    return (at, false, turned);
}
bool allPast = true, noneBack = true;
foreach (float radius in new[] { 2f, 4, 6, 8, 10 })
    foreach (float off in new[] { -5f, -1, 0, 1, 5 })
        foreach (float pace in new[] { 1.5f, 4, 9 })
        {
            var (end, stopped, flip) = Stroll(p => new Vector2(p.X - 40, p.Z - off).Length() < radius ? null : 0, 200, pace);
            if (stopped || end.X < 60) { allPast = false; Console.WriteLine($"  sasso {radius} {off} {pace}: {end} fermo {stopped}"); }
            if (flip) { noneBack = false; Console.WriteLine($"  sasso {radius} {off} {pace}: cambia lato"); }
        }
Check("i sassi si aggirano camminando", allPast);
Check("senza cambiare lato a meta'", noneBack);
Check("davanti a un muro lungo ci si ferma", Stroll(p => p.X > 40 ? null : 0, 200, 4) is { Stopped: true } wall && wall.End.X > 34 && MathF.Abs(wall.End.Z) < 1);
Check("i controlli per ordine restano pochi", checks < 400);
Check("si riconosce il pendio, in su e in giu'", EdgeWalk.Why(default, Vector2.UnitX, (x, _) => x) == BlockReason.Steep
    && EdgeWalk.Why(default, Vector2.UnitX, (x, _) => -x) == BlockReason.Steep);
Check("in piano e' un ostacolo", EdgeWalk.Why(default, Vector2.UnitX, (x, _) => x * 0.3f) == BlockReason.Obstacle);
Check("sopra un pavimento il terreno non conta", EdgeWalk.Why(new(0, 20, 0), Vector2.UnitX, (x, _) => x * 2) == BlockReason.Obstacle);
var edge1 = new BlockNotice();
Check("senza ostacoli nessun avviso", edge1.Shown(0) == BlockReason.None);
for (long t = 100; t <= 105; t++) edge1.Update(BlockReason.Steep, t);
Check("un tocco del bordo non avvisa", edge1.Shown(105) == BlockReason.None);
for (long t = 106; t <= 112; t++) edge1.Update(BlockReason.Steep, t);
Check("chi insiste viene avvisato", edge1.Shown(112) == BlockReason.Steep);
Check("poi l'avviso sparisce da solo", edge1.Shown(120) == BlockReason.None);
edge1.Update(BlockReason.None, 113);
Check("o appena si passa", edge1.Shown(113) == BlockReason.None);

ActionList List(params string[] rows) => new("prova", [.. rows.Select(r => new ActionRow(r, "", r.StartsWith('!'), () => { }))]);
var menu = List("!attacca", "segui", "parla");
Check("un'azione ostile non e' mai gia' scelta", menu.Selected == 1);
Check("la pressione che apre non conferma", menu.Update(true, 1) is null && menu.Update(true, 1) is null);
Check("rilasciare non conferma", menu.Update(false, 0.1f) is null);
Check("una voce normale parte subito", menu.Update(true, 0.02f)?.Caption == "segui");
menu = List("!attacca", "segui");
menu.Update(false, 0);
menu.Step(-1);
Check("un tocco non conferma un'azione ostile", menu.Update(true, 0.02f) is null && menu.Update(true, 0.2f) is null && menu.Update(false, 0.4f) is null);
Check("lasciare azzera la conferma", menu.Update(true, 0.02f) is null && menu.Update(true, 0.3f) is null);
Check("tenuto fino in fondo conferma", menu.Update(true, 0.3f)?.Caption == "!attacca");
menu = List("segui", "!attacca");
menu.Update(false, 0);
menu.Update(true, 0);
menu.Step(1);
Check("scorrere col tasto gia' premuto non conferma", menu.Update(true, 5) is null);
menu = List("a", "b", "c");
menu.Wheel(-0.5f);
menu.Wheel(-0.5f);
Check("due mezzi scatti di rotella scendono di uno", menu.Selected == 1);
menu.Wheel(-9);
Check("la rotella si ferma in fondo", menu.Selected == 2);

Condition Body(float head, float arm, float blood, float faint = -40) => new(
    [new(BodySlot.Head, "Head", Math.Clamp(head / 100, 0, 1), head < 0, Condition.Share(head, faint, 100)),
     new(BodySlot.LeftArm, "Arm", Math.Clamp(arm / 100, 0, 1), arm < 0, null)],
    Condition.Share(blood, 0, 100), "Blood", false, false, null, false);
Check("sano: tenuta piena e nessuna causa", Body(100, 100, 100).Hold is (1, "") && !Body(100, 100, 100).Notable);
Check("un braccio distrutto non toglie tenuta", Body(100, -50, 100).Hold is (1, "") && Body(100, -50, 100).Notable);
Check("alla soglia di svenimento la tenuta e' zero", Body(-40, 100, 100).Hold is (0, "Head"));
Check("sotto zero ma sopra la soglia si regge ancora", Body(-10, 100, 100).Hold.Share is > 0.2f and < 0.22f);
Check("chi e' piu' robusto regge di piu'", Body(-5, 100, 100, -85).Hold.Share > Body(-5, 100, 100, -10).Hold.Share);
Check("vince la causa piu' vicina", Body(80, 100, 20).Hold.Cause == "Blood" && Body(-30, 100, 60).Hold.Cause == "Head");

float Bear(float yaw, float x, float z) => ControlMath.Bearing(yaw, Vector3.Zero, new(x, 0, z));
Check("davanti e' in alto, a destra e' a destra", Near(Bear(0, 0, -5), 0) && Near(Bear(0, 5, 0), MathF.PI / 2) && Near(Bear(0, -5, 0), -MathF.PI / 2));
Check("alle spalle e' in basso", Near(MathF.Abs(Bear(0, 0, 5)), MathF.PI));
Check("la freccia segue la visuale", Near(Bear(ControlMath.YawTowards(Vector3.Zero, new(3, 0, 4)), 3, 4), 0));

float Area(Vector2 a, Vector2 b, Vector2 c) => ControlMath.TriangleRows(a, b, c).Sum(r => r.To - r.From);
Check("la freccia e' piena, dritta o girata", MathF.Abs(Area(new(0, 0), new(20, 0), new(10, 20)) - 200) < 4
    && MathF.Abs(Area(new(3, 1), new(24, 9), new(8, 22)) - 200.5f) < 6);
Check("vicino e' piu' grande", Near(ControlMath.Nearness(10), 1.3f) && Near(ControlMath.Nearness(900), 0.7f) && ControlMath.Nearness(60) > ControlMath.Nearness(120));

Check("il nord e' verso -Z, l'est a destra", Near(Bear(ControlMath.YawTowards(Vector3.Zero, new(0, 0, -1)), 1, 0), MathF.PI / 2));
Check("vicino e' grande sulla bussola", ControlMath.Closeness(0, 20000) == 1 && MathF.Abs(ControlMath.Closeness(5000, 20000) - 0.5f) < 0.001f);
Check("lontano e' piccolo, mai negativo", ControlMath.Closeness(20000, 20000) == 0 && ControlMath.Closeness(900000, 20000) == 0);
Check("distanze leggibili", ControlMath.DistanceText(3420) == "340 m" && ControlMath.DistanceText(9960) == "1.0 km" && ControlMath.DistanceText(12345) == "1.2 km");

Check("la misura di un edificio", Near(ControlMath.Extent([new(-10, 5), new(110, 20), new(40, -30)]), 120));

void Run(LiveCamera camera, CameraMood mood, float wanted, float seconds) { for (float t = 0; t < seconds; t += 1 / 60f) camera.Step(mood, wanted, 1 / 60f); }
var calm = new CameraMood(false, false, false, 0);
var live = new LiveCamera();
Run(live, calm, 38, 2);
Check("a riposo la visuale non cambia", Near(live.Distance, 1) && Near(live.Lift, 0) && Near(live.Widen, 0) && live.Shake == (0, 0));
Run(live, calm with { Combat = true }, 38, 4);
Check("nello scontro si allontana e si alza", MathF.Abs(live.Distance - 1.3f) < 0.01f && live.Lift > 2.9f);
Run(live, calm, 38, 1);
Check("una pausa nello scontro non la muove", MathF.Abs(live.Distance - 1.3f) < 0.01f);
Run(live, calm, 38, 6);
Check("finito lo scontro torna com'era", MathF.Abs(live.Distance - 1) < 0.01f && MathF.Abs(live.Lift) < 0.05f);
Run(live, calm with { Indoors = true, Combat = true }, 52, 4);
Check("al chiuso si avvicina anche se si combatte", MathF.Abs(52 * live.Distance - 26) < 0.5f);
float taken = live.TakeOver(52);
Run(live, calm with { Indoors = true, Combat = true }, taken, 4);
Check("la rotella vince e non scatta", MathF.Abs(taken - 26) < 0.5f && Near(live.Distance, 1));
live.Reset();
Run(live, calm with { Indoors = true }, 12, 4);
Check("al chiuso non allontana chi e' gia' vicino", Near(live.Distance, 1));
Run(live, calm with { Speed = 130 }, 38, 4);
Check("di corsa la vista si allarga poco", live.Widen is > 7.5f and <= 8);
float Peak(float damage, float strength)
{
    var camera = new LiveCamera();
    camera.Hit(damage, strength);
    float most = 0;
    for (int i = 0; i < 60; i++) { camera.Step(calm, 38, 1 / 60f); most = MathF.Max(most, MathF.Abs(camera.Shake.Pitch)); }
    return camera.Shake == (0, 0) ? most : float.NaN;
}
Check("un colpo pesante scuote di piu', poco e per meno di un secondo", Peak(50, 1) > Peak(15, 1) && Peak(500, 1) < 0.023f && Peak(15, 1) > 0);

int? Pick(float x, float y) { var w = new WheelPick(6); w.Move(new(x, y)); return w.Chosen; }
Check("al centro la ruota non sceglie", Pick(0, 0) is null && Pick(20, -20) is null);
Check("in alto la prima, poi in senso orario", Pick(0, -60) == 0 && Pick(52, -30) == 1 && Pick(52, 30) == 2 && Pick(0, 60) == 3 && Pick(-52, -30) == 5);
Check("la prima si prende anche da sinistra", Pick(-8, -60) == 0);
var back = new WheelPick(6);
back.Move(new(4000, 0));
back.Move(new(-WheelPick.Reach, 0));
Check("si torna al centro con poca strada", back.Chosen is null);
Check("ogni voce sta dove la si sceglie", new[] { 6, 8, 10 }.All(n => Enumerable.Range(0, n).All(i =>
{
    var wheel = new WheelPick(n);
    wheel.Move(wheel.Way(i) * 60);
    return wheel.Chosen == i;
})));

Check("la rotella salta la pagina che non c'e'", ControlMath.NextPage(0, 1, 3, p => p != 1) == 2 && ControlMath.NextPage(2, -1, 3, p => p != 1) == 0);
Check("la rotella gira nei due versi", ControlMath.NextPage(0, 1, 3, _ => true) == 1 && ControlMath.NextPage(0, -1, 3, _ => true) == 2);

// Una lettera al secondo: L lavora, F fermo, C cammina, S segue, X lo ferma il giocatore. Dice a quali secondi arriva l'avviso.
string Idles(string story)
{
    var notice = new IdleNotice<int>();
    var told = new List<int>();
    for (int i = 0; i < story.Length; i++)
    {
        if (story[i] == 'X') notice.Forget(1, i);
        else if (notice.Update(1, story[i] == 'L', story[i] == 'F', story[i] == 'S', i)) told.Add(i);
    }
    return string.Join(",", told);
}
Check("chi smette di lavorare si segnala una volta, dopo 3 secondi", Idles("LLFFFFFFFF") == "5");
Check("una pausa breve o chi non lavorava non si segnala", Idles("LFFLFFLFF") == "" && Idles("CCFFFFFF") == "");
Check("chi e' richiamato o fermato dal giocatore non si segnala", Idles("LLSSFFFFFF") == "" && Idles("LLXLFFFFFF") == "");
Check("chi si ferma e riparte non si segnala di continuo", Idles("LFFFFLFFFFLFFFF") == "4");

string Presses(params float[] seconds)
{
    var key = new TapHold();
    var seen = new List<Press>();
    key.Update(false, 0.05f);
    foreach (float time in seconds)
    {
        for (int i = 0; i < (int)MathF.Round(time / 0.05f); i++) seen.Add(key.Update(true, 0.05f));
        seen.Add(key.Update(false, 0.05f));
    }
    return string.Join(" ", seen.Where(p => p != MeitouDirectControl.Press.Nothing));
}
Check("un tocco vale al rilascio", Presses(0.1f) == "Tap" && Presses(0.1f, 0.1f) == "Tap Tap");
Check("tenuto vale una volta sola, e il rilascio non fa altro", Presses(1.5f) == "Hold" && Presses(1.5f, 0.1f) == "Hold Tap");
var stale = new TapHold();
Check("un tasto gia' premuto non conta", stale.Update(true, 1) == MeitouDirectControl.Press.Nothing && stale.Update(false, 1) == MeitouDirectControl.Press.Nothing);

// F davanti all'elenco: un tocco apre la finestra, ma se e' un furto va tenuto.
LootWish Window(bool theft, float seconds, bool already = false)
{
    var pick = new LootPick();
    pick.Update(false, false, theft, 0.05f, already);
    for (float t = 0; t < seconds; t += 0.05f)
        if (pick.Update(false, false, theft, 0.05f, true) is var wish and not LootWish.Nothing) return wish;
    return pick.Update(false, false, theft, 0.05f);
}
Check("il valore e' quello di tutta la pila", LootPick.StackValue(60, 3) == 180 && LootPick.StackValue(95, 1) == 95);
Check("senza prezzo non si scrive niente", LootPick.StackValue(null, 3) is null && LootPick.StackValue(0, 3) is null);
Check("i soldi si scrivono come nel gioco", LootPick.Money(16262) == "c.16,262" && LootPick.Money(40) == "c.40");
Check("F apre la finestra con un tocco", Window(false, 0.1f) == LootWish.Window);
Check("F lento apre comunque la finestra", Window(false, 1) == LootWish.Window);
Check("se e' un furto F va tenuto", Window(true, 0.1f) == LootWish.Nothing && Window(true, 1) == LootWish.Window);
Check("F gia' premuto quando compare l'elenco non conta", Window(false, 0.3f, already: true) == LootWish.Nothing);

LootWish Press(bool all, bool theft, float seconds, LootPick? on = null, int scrollAt = -1)
{
    var pick = on ?? new LootPick();
    pick.Update(false, false, theft, 0.05f);
    var wish = LootWish.Nothing;
    int steps = (int)MathF.Round(seconds / 0.05f);
    for (int i = 0; i <= steps && wish == LootWish.Nothing; i++)
    {
        if (i == scrollAt) pick.Wheel(-1, 3);
        wish = pick.Update(!all, all, theft, 0.05f);
    }
    return wish == LootWish.Nothing ? pick.Update(false, false, theft, 0.05f) : wish;
}
Check("E prende, con un tocco o tenuto", Press(false, false, 0.1f) == LootWish.Take && Press(false, false, 0.35f) == LootWish.Take && Press(false, false, 1) == LootWish.Take);
LootWish More(bool theft, float seconds)
{
    var pick = new LootPick();
    pick.Update(false, false, theft, 0.05f);
    for (float t = 0; t < seconds; t += 0.05f)
        if (pick.Update(false, false, theft, 0.05f, more: true) is var wish and not LootWish.Nothing) return wish;
    return pick.Update(false, false, theft, 0.05f);
}
Check("T apre le altre azioni, furto o no", More(false, 0.1f) == LootWish.Actions && More(true, 0.1f) == LootWish.Actions && More(true, 1) == LootWish.Actions);
// Dalla lista delle altre azioni si conferma con E, e la lista si chiude con E ancora premuto: quella pressione non e' per il loot.
LootWish AfterActions(bool theft, float seconds, out LootPick pick)
{
    pick = new LootPick();
    pick.Update(false, false, theft, 0.05f);
    pick.Update(false, false, theft, 0.05f, more: true);
    if (pick.Update(false, false, theft, 0.05f) != LootWish.Actions) return LootWish.Window;
    for (float t = 0; t < seconds; t += 0.05f)
        if (pick.Update(true, false, theft, 0.05f) is var wish and not LootWish.Nothing) return wish;
    return pick.Update(false, false, theft, 0.05f);
}
Check("scegliere un'altra azione non prende anche un oggetto", AfterActions(false, 0.1f, out _) == LootWish.Nothing && AfterActions(false, 1, out _) == LootWish.Nothing);
Check("ne' lo ruba, tenendo premuto", AfterActions(true, 1, out _) == LootWish.Nothing);
AfterActions(false, 0.1f, out var resumed);
Check("la pressione dopo prende di nuovo", Press(false, false, 0.1f, resumed) == LootWish.Take);
var tapped = new LootPick();
Press(false, true, 0.1f, tapped);
Check("un tocco su un furto ricorda di tenere premuto", tapped.Reminds);
for (int i = 0; i < 30; i++) tapped.Update(false, false, true, 0.05f);
Check("e poi smette", !tapped.Reminds);
Check("il valore per casella conta tutto il posto", LootPick.Rates(200, 2, 5, 4) == (20, 50) && LootPick.Rates(200, 0, 0, 0) == (200, null));
Check("cinque livelli di convenienza", new[] { 1.9f, 2, 9.9f, 10, 29.9f, 30, 99.9f, 100, 5000 }.Select(cell => LootPick.Worth(cell, 10)).SequenceEqual(
    [LootWorth.Poor, LootWorth.Low, LootWorth.Low, LootWorth.Fair, LootWorth.Fair, LootWorth.Good, LootWorth.Good, LootWorth.Great, LootWorth.Great]));
Check("le soglie seguono l'opzione", LootPick.Worth(100, 50) == LootWorth.Fair && LootPick.Worth(500, 50) == LootWorth.Great && LootPick.Worth(9, 50) == LootWorth.Poor);
Check("il peso toglie un livello, mai sotto il primo", LootPick.Worth(12.5f, 10, true) == LootWorth.Low && LootPick.Worth(100, 10, true) == LootWorth.Good
    && LootPick.Worth(1, 10, true) == LootWorth.Poor);
Check("pesante solo se rende poco al chilo", LootPick.Heavy(20, 2, 10) && !LootPick.Heavy(20, 50, 10) && !LootPick.Heavy(2, 1, 10) && !LootPick.Heavy(20, null, 10));
Check("i numeri corti", LootPick.Short(3.46f) == "3.5" && LootPick.Short(12.4f) == "12" && LootPick.Short(1234) == "1,234" && LootPick.Short(0) == "0");
Check("il secondo tasto prende tutto", Press(true, false, 0.1f) == LootWish.TakeAll);
Check("un tocco non ruba mai", Press(false, true, 0.1f) == LootWish.Nothing && Press(true, true, 0.1f) == LootWish.Nothing && Press(false, true, 0.4f) == LootWish.Nothing);
Check("tenendo premuto si ruba", Press(false, true, 1) == LootWish.Take && Press(true, true, 1) == LootWish.TakeAll);
Check("cambiare voce annulla il furto cominciato", Press(false, true, 0.6f, null, 5) == LootWish.Nothing);
var early = new LootPick();
Check("un tasto gia' premuto non prende niente", early.Update(true, false, true, 5) == LootWish.Nothing && early.Update(true, false, true, 5) == LootWish.Nothing);
var short1 = new LootPick();
short1.Wheel(-9, 4);
short1.Fit(2);
Check("se l'elenco si accorcia la scelta resta dentro", short1.Selected == 1);

var round = new TargetCycle<int>();
Check("si parte dal migliore", round.Next([1, 2, 3], null, 0) == 1);
Check("poi si passa agli altri", round.Next([1, 2, 3], 1, 1) == 2 && round.Next([2, 1, 3], 2, 2) == 3);
Check("finito il giro si ricomincia", round.Next([3, 1, 2], 3, 3) == 1);
Check("dopo una pausa si riparte dal migliore", round.Next([2, 1, 3], 1, 20) == 2);
Check("un solo nemico gia' attaccato: nessun altro", new TargetCycle<int>().Next([7], 7, 0) is null);
Check("nessun nemico", new TargetCycle<int>().Next([], null, 0) is null);

// La portata del loot veloce.
Check("il dorso di un animale grosso e' a portata di chi gli sta accanto", ControlMath.AtHand(new(12, 45, 5), Vector3.Zero, 35));
Check("quattro metri in piano sono troppi", !ControlMath.AtHand(new(40, 0, 0), Vector3.Zero, 35));
Check("il piano di sopra non e' a portata", !ControlMath.AtHand(new(5, 80, 0), Vector3.Zero, 35));

// Dopo una presa si aspetta l'elenco nuovo.
Check("in locale basta una lettura successiva", LootPick.Settled(false, true, true, 0) && !LootPick.Settled(false, true, false, 0));
Check("dalla rete serve un elenco cambiato", !LootPick.Settled(false, false, true, 0.5) && LootPick.Settled(true, false, false, 0));
Check("una presa senza effetto non blocca per sempre", LootPick.Settled(false, false, false, 1));

Check("se il gioco non ha dato niente lo si dice", LootPick.Refused(false, true, 5, 0.2) && LootPick.Refused(false, false, 0, 1));
Check("ma non prima della risposta, ne' se qualcosa e' cambiato", !LootPick.Refused(false, true, 3, 0.2) && !LootPick.Refused(false, false, 99, 0.5) && !LootPick.Refused(true, true, 99, 5));

// Il loot di due giocatori va e torna uguale.
T Wire<T>(Action<BinaryWriter> write, Func<BinaryReader, T> read)
{
    using var stream = new MemoryStream();
    using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) write(writer);
    stream.Position = 0;
    using var reader = new BinaryReader(stream);
    var back = read(reader);
    Check("letto fino all'ultimo byte", stream.Position == stream.Length);
    return back;
}
var sword = new InventoryItemView(3, "rec-1", "Sciabola è", "hip", 1, 2, 6, 1, 1, 4.5f, 60)
{
    Material = "mat", Colour = "col", DyeEnabled = false, Company = "comp", ModTag = "mt", Tags = "tg", Level = 7, Charges = 1.5f, MaxCharges = 9, Unique = true, BagItems = 4,
};
var bread = new InventoryItemView(0, "rec-2", "Pane", "main", 0, 0, 1, 1, 12, 0.5f, 0);
var sent = new LootViews([
    new(new(4, 2), new CharacterId(9, 1), 0, true, [new(sword, true, 0.25f, false), new(bread, false, null)]) { Load = new Burden(31.4f, 40) },
    new(new(5, 1), "box:12", 0, false, []),
]);
var got = Wire(w => LootWire.Write(w, sent), LootWire.ReadViews);
Check("il loot arriva uguale", got.All.Count == 2 && got.All.Zip(sent.All).All(p => p.First.Who == p.Second.Who && p.First.Holder.Equals(p.Second.Holder)
    && p.First.Theft == p.Second.Theft && p.First.Load == p.Second.Load && p.First.Items.SequenceEqual(p.Second.Items)));
Check("si puo' smettere di guardare", Wire(w => LootWire.WriteHolder(w, null), LootWire.ReadHolder) is null);

// Lo scontro e i compagni.
var hurt = new Condition([new(BodySlot.Head, "Head", 0.5f, false, 0.2f), new(BodySlot.LeftArm, "Braccio", 0, true, null)], 0.8f, "Blood", true, false, "Crawling", true);
var whole = new Condition([], 1, "Oil", false, true, null, false);
var watch = new WatchViews([new(new(1, 1), new CharacterId(2, 3), hurt, whole, [new(2, 3), new(7, 1)], 4, 12.5f, new(8, 1), 6), new(new(5, 1), null, whole, null, [], 0, 0, null)],
    new Dictionary<CharacterId, MateState>
    {
        [new(1, 1)] = new(null, true, false, false, 0.52f), [new(8, 1)] = new(new Stance(new(1, 1), true, false), false, true, true),
        [new(9, 1)] = new(new Stance(new(8, 1), false, true), false, false, false),
    });
var seen = Wire(w => WatchWire.Write(w, watch), WatchWire.Read);
Check("lo scontro arriva uguale", seen.Fights.Count == 2 && seen.Fights.Zip(watch.Fights).All(p => p.First.Who == p.Second.Who && p.First.Target == p.Second.Target
    && p.First.By.SequenceEqual(p.Second.By) && p.First.Blows == p.Second.Blows && p.First.Slowest == p.Second.Slowest && p.First.Damage == p.Second.Damage && p.First.Landed == p.Second.Landed && Alike(p.First.Own, p.Second.Own) && Alike(p.First.Foe, p.Second.Foe)));
Check("i compagni arrivano uguali", seen.Mates.Count == 3 && seen.Mates.All(m => watch.Mates[m.Key] with { Hold = 0 } == m.Value with { Hold = 0 } && Close(watch.Mates[m.Key].Hold, m.Value.Hold)));
bool Alike(Condition? a, Condition? b) => a is null || b is null ? a is null && b is null
    : a.State == b.State && a.BloodName == b.BloodName
        && a.Bleeding == b.Bleeding && a.Animal == b.Animal && a.Hungry == b.Hungry && Close(a.BloodHold, b.BloodHold) && a.Parts.Count == b.Parts.Count
        && a.Parts.Zip(b.Parts).All(p => p.First.Slot == p.Second.Slot && p.First.Name == p.Second.Name && p.First.Out == p.Second.Out
            && Close(p.First.Health, p.Second.Health) && p.First.Hold.HasValue == p.Second.Hold.HasValue && Close(p.First.Hold ?? 0, p.Second.Hold ?? 0));
bool Close(float a, float b) => MathF.Abs(a - b) < 0.003f;

// Un bancone di traverso, largo 60: il pavimento c'e' anche sotto, ma il gioco ci gira attorno.
float? Shop(Vector3 p) => p.X is > 12 and < 22 && MathF.Abs(p.Z) < 30 ? null : 0;
IReadOnlyList<Vector3> Round(Vector3 a, Vector3 b) => [new(12, 0, 30), new(22, 0, 30), b];
Check("davanti al bancone ci si ferma", ControlMath.StopAtHole(Vector3.Zero, new(30, 0, 0), Shop, Round) is { X: 12, Z: 0 });
Check("anche con la meta dentro il bancone", ControlMath.StopAtHole(Vector3.Zero, new(17, 0, 0), Shop, Round) is { X: 12 });
Check("lungo il bancone si prosegue", ControlMath.StopAtHole(new(10, 0, 0), new(10, 0, 30), Shop, Round) is { Z: 30 });
Check("una soglia mal cucita si passa", ControlMath.StopAtHole(Vector3.Zero, new(30, 0, 0), Shop, (a, b) => [a, b]) is { X: 30 });
Check("chi e' gia' fuori lo decide il gioco", ControlMath.StopAtHole(new(17, 0, 0), new(40, 0, 0), Shop, Round) is { X: 40 });
Check("in una stanza non si aggira niente da soli", EdgeWalk.Find(new(12, 0, 24), Vector2.UnitX, 30, 1, Shop, around: false) is { Blocked: true }
    && EdgeWalk.Find(new(12, 0, 24), Vector2.UnitX, 30, 1, Shop) is { Blocked: false });

// Un sentiero largo 1,6 a zigzag su un pendio che altrove non si cammina: il gioco ci passa, i passi dritti no.
Vector3[] zigzag = [new(0, 0, 0), new(8, 4, 3), new(18, 9, 12), new(30, 15, 9), new(38, 19, -4), new(52, 26, -8), new(66, 33, 2), new(90, 45, 2)];
float Hill(float x, float z) => x * 0.5f;
float? Track(Vector3 p)
{
    if (p.X is < 0 or > 66) return Hill(p.X, p.Z);   // sotto e sopra il pendio si cammina dappertutto
    for (int i = 0; i + 1 < zigzag.Length; i++)
    {
        Vector2 a = new(zigzag[i].X, zigzag[i].Z), way = new Vector2(zigzag[i + 1].X, zigzag[i + 1].Z) - a, me = new(p.X, p.Z);
        if (Vector2.Distance(me, a + way * Math.Clamp(Vector2.Dot(me - a, way) / way.LengthSquared(), 0, 1)) < 0.8f) return Hill(p.X, p.Z);
    }
    return null;
}
IReadOnlyList<Vector3>? Climb(Vector3 a, Vector3 b) => b.X <= 66 ? null : [a, .. zigzag.Where(p => p.X > a.X && p.X < 67), b];
Vector3 Push(bool trails)
{
    var trail = new Trail();
    var at = new Vector3(-1, -0.5f, 0);
    for (long tick = 0; tick < 600 && at.X < 80; tick += 3)
    {
        if (trail.Next(at, Vector2.UnitX, 20, tick) is not { } to)
        {
            var way = EdgeWalk.Find(at, Vector2.UnitX, 40, 0, Track)!.Value;
            if (trails && (way.Blocked || MathF.Abs(way.Turn) > 30 || Vector3.Distance(way.To, at) < 18))
            {
                var here = at;
                var goals = TrailWalk.Goals(here, Vector2.UnitX, Hill, Track);
                trail.Ask(Vector2.UnitX, tick, () => TrailWalk.Choose(here, Vector2.UnitX, goals, Climb));
                Thread.Sleep(5);
            }
            if (way.Blocked) continue;
            to = way.To;
        }
        // Il gioco cammina lungo la sua strada: qui lungo lo zigzag, tre unita' a ordine.
        var step = TrailWalk.Along([.. zigzag.Prepend(new(-5, -2.5f, 0))], at, 3) ?? to;
        at = to.X > step.X ? step : to;
    }
    return at;
}
Check("un sentiero stretto si imbocca e si sale fino in cima", Push(true).X >= 66);
Check("senza la strada del gioco ci si fermerebbe a meta'", Push(false).X < 66);
Check("su un pendio si cerca, in piano no", TrailWalk.OnSlope(new(10, 5, 0), Vector2.UnitX, Hill) && TrailWalk.OnSlope(new(10, 5, 0), Vector2.UnitY, Hill)
    && !TrailWalk.OnSlope(default, Vector2.UnitX, (_, _) => 0) && !TrailWalk.OnSlope(new(10, 20, 0), Vector2.UnitX, Hill));
Check("un giro largo non si prende", TrailWalk.Choose(default, Vector2.UnitX, [new(50, 0, 0)], (a, b) => [a, new(25, 0, 60), b]) is null);
Check("nemmeno uno che torna indietro", TrailWalk.Choose(default, Vector2.UnitX, [new(50, 0, 0)], (a, b) => [a, new(-12, 0, 0), b]) is null);
Check("ne' uno che non arriva", TrailWalk.Choose(default, Vector2.UnitX, [new(50, 0, 0)], (a, b) => [a, new(30, 0, 0)]) is null);
Check("uno buono si'", TrailWalk.Choose(default, Vector2.UnitX, [new(50, 0, 0)], (a, b) => [a, new(20, 0, 14), b]) is { Count: 3 });
Check("lontani dalla strada la si lascia", TrailWalk.Along(zigzag, new(30, 15, 25), 20) is null && TrailWalk.Along(zigzag, new(89, 45, 2), 20) is null);
{
    var trail = new Trail();
    trail.Ask(Vector2.UnitX, 0, () => zigzag);
    Thread.Sleep(50);
    Check("la strada trovata si segue", trail.Next(default, Vector2.UnitX, 20, 3) is { X: > 14 });
    Check("girandosi la si lascia", trail.Next(default, Vector2.UnitY, 20, 6) is null && trail.Next(default, Vector2.UnitX, 20, 9) is null);
    trail.Ask(Vector2.UnitX, 10, () => throw new InvalidOperationException());
    Thread.Sleep(50);
    Check("una ricerca fallita non ferma niente", trail.Next(default, Vector2.UnitX, 20, 12) is null && !trail.Free(Vector2.UnitX, 13)
        && trail.Free(Vector2.UnitX, 40) && trail.Free(Vector2.UnitY, 13));
}

// Le regole di Meitou sui tasti (ModKeyAction.Refusal): un solo nome o etichetta fuori misura e il gioco rifiuta tutto il mod all'avvio.
{
    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
    string source = File.ReadAllText(Path.Combine(Folder(), "..", "src", "DirectControlMod.cs"));
    var keys = System.Text.RegularExpressions.Regex.Matches(source, "AddKeyAction\\(\"([^\"]*)\", \"([^\"]*)\"");
    Check("tutti i tasti sono stati letti", keys.Count > 0 && keys.Count == source.Split("AddKeyAction(").Length - 1);
    foreach (System.Text.RegularExpressions.Match key in keys)
        Check($"il gioco accetta il tasto {key.Groups[1].Value}", key.Groups[2].Value.Trim().Length > 0 && key.Groups[2].Value.Length <= 48
            && System.Text.RegularExpressions.Regex.IsMatch(key.Groups[1].Value, "^[A-Za-z0-9_.-]{1,48}$"));
    Check("nessun nome di tasto ripetuto", keys.Select(k => k.Groups[1].Value.ToLowerInvariant()).Distinct().Count() == keys.Count);
}

// Il peso dopo la raccolta: i livelli sono quelli della finestra dell'inventario.
{
    Check("a mani vuote non si pesa", new Burden(0, 40).Tier == BurdenTier.Weightless && new Burden(0, 0).Tier == BurdenTier.Weightless);
    Check("alla portata si va ancora a piena velocita'", new Burden(40, 40).Factor == 1);
    Check("al doppio si dimezza circa", new Burden(80, 40).Factor is > 0.47f and < 0.48f && new Burden(80, 40).Tier == BurdenTier.Heavy);
    Check("troppo e' troppo", new Burden(2000, 40).Tier == BurdenTier.Overloaded);
    Check("prendere puo' cambiare livello", new Burden(50, 40).Tier == BurdenTier.Lightweight && new Burden(50, 40).With(15).Tier == BurdenTier.Moderate);
    Check("o lasciarlo com'e'", new Burden(50, 40).With(1).Tier == BurdenTier.Lightweight && new Burden(50, 40).With(-5).Weight == 50);
}

// La riga di un compagno.
{
    Check("chi sta bene non dice niente", MateCard.Of(new(1)) == new MateCard("", 1, MateGrade.Well));
    Check("un graffio non conta", MateCard.Of(new(0.96f)).Grade == MateGrade.Well && MateCard.Of(new(0.9f)).Grade == MateGrade.Hurt);
    Check("a terra la barra e' vuota e si vede quanto manca", MateCard.Of(new(0.5f, Down: true, Ko: 102.7f)) == new MateCard("Down  1:42", 0, MateGrade.Down));
    Check("senza un tempo si dice solo che e' a terra", MateCard.Of(new(0, Down: true)).Note == "Down" && MateCard.Of(new(0, Down: true, Carried: true, Ko: 9)).Note == "Carried");
    Check("chi si finge morto non e' svenuto", MateCard.Of(new(0.4f, Down: true, PlayingDead: true, Ko: 5)) == new MateCard("Playing dead", 0.4f, MateGrade.Down));
    Check("sanguinare viene prima di combattere", MateCard.Of(new(0.8f, Bleeding: true, Fighting: true)) == new MateCard("Bleeding", 0.8f, MateGrade.Bad));
    Check("vicino a cedere e' urgente anche senza altro", MateCard.Of(new(0.2f)).Grade == MateGrade.Bad && MateCard.Of(new(-1)).Share == 0);
    Check("prima chi sta peggio", MateGrade.Down < MateGrade.Bad && MateGrade.Bad < MateGrade.Hurt && MateGrade.Hurt < MateGrade.Well && MateGrade.Well < MateGrade.Far);
}

// Il viaggio automatico.
{
    var goal = new Vector2(3000, 0);
    Journey Trip() => new(goal, 300, default, 0);
    JourneyEnd Going(Journey trip, float speed, long ticks, Func<long, bool>? walking = null, bool idle = true, float lag = 0)
    {
        for (long t = 0; t <= ticks; t++)
            if (trip.Step(new(speed * t / 30, 0), t, walking?.Invoke(t) ?? true, idle, lag) is not JourneyEnd.None and var end) return end;
        return JourneyEnd.None;
    }
    Check("si arriva", Going(Trip(), 100, 2000) == JourneyEnd.Arrived);
    Check("ma non prima del tempo", Going(Trip(), 100, 800) == JourneyEnd.None);
    Check("fermi troppo a lungo si rinuncia", Going(Trip(), 0, 700) == JourneyEnd.Blocked);
    Check("una zona che si carica si aspetta", Going(Trip(), 0, 590) == JourneyEnd.None);
    Check("l'ordine ha il tempo di partire", Going(Trip(), 0, 80, _ => false) == JourneyEnd.None && Going(Trip(), 0, 100, _ => false) == JourneyEnd.Blocked);
    Check("in rete ne ha di piu'", Going(Trip(), 0, 100, _ => false, lag: 20) == JourneyEnd.None);
    Check("un attimo di ripensamento non conta", Going(Trip(), 100, 600, t => t is < 200 or > 220) == JourneyEnd.None);
    Check("finito prima della meta non si passa", Going(Trip(), 100, 600, t => t < 200) == JourneyEnd.Blocked);
    Check("un altro ordine prende il posto", Going(Trip(), 100, 600, t => t < 200, idle: false) == JourneyEnd.Replaced);
    var moving = Trip();
    Check("all'inizio non si sa quanto manca", moving.Seconds(1000, 1) is null);
    Going(moving, 100, 600);
    Check("poi si'", moving.Seconds(6000, 1) is > 59 and < 61 && moving.Seconds(6000, 2) is > 29 and < 31 && moving.Seconds(6000, 0) is null);
    Check("la strada e' piu' lunga della linea retta", Journey.Length(default, new(300, 400), []) == 500
        && Journey.Length(default, new(300, 400), [new(300, 9, 0), new(300, 9, 400)]) == 700 && Journey.Length(default, new(300, 400), [new(300, 0, 0)]) == 700);
    Check("il tempo si dice al minuto", Journey.TimeText(20) == "less than a minute" && Journey.TimeText(170) == "about 3 min" && Journey.TimeText(4810) == "about 1 h 20 min");
}

// La scala delle scritte.
{
    Check("al cento per cento e' quella del gioco", ControlMath.HudScale(1.5f, 100, 1080) == 1.5f && ControlMath.HudScale(0.5f, 100, 1080) == 1);
    Check("si puo' rimpicciolire", ControlMath.HudScale(1, 60, 1080) == 0.6f);
    Check("ingrandendo non si esce dallo schermo", ControlMath.HudScale(1, 160, 1080) == 1.6f && ControlMath.HudScale(1, 160, 768) == 1.2f);
    Check("ma mai sotto quella del gioco", ControlMath.HudScale(2, 160, 720) == 2);
}

// Le immagini della ruota: una voce senza la sua icona, o un'icona fuori dal foglio, in gioco si vede solo come un buco.
{
    static string Root([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.Combine(Path.GetDirectoryName(file)!, "..");
    string wheel = File.ReadAllText(Path.Combine(Root(), "src", "QuickWheel.cs")), art = File.ReadAllText(Path.Combine(Root(), "art", "wheel.py"));
    string pages = wheel[wheel.IndexOf("s_pages =")..wheel.IndexOf("static void Overview")], drawn = art[art.IndexOf("PAGES = (")..art.IndexOf("ROW =")];
    int[] entries = [.. pages.Replace("\r", "").Split("        [\n").Skip(1).Select(p =>
        System.Text.RegularExpressions.Regex.Count(p[..p.IndexOf("        ]")], "(?m)^            (new\\(\"|s_\\w+,)"))];
    int[] icons = [.. System.Text.RegularExpressions.Regex.Matches(drawn, "\\(((?:\\w+, )+\\w+)\\)").Select(m => m.Groups[1].Value.Split(", ").Length)];
    Check("ogni voce della ruota ha la sua icona", entries.Length == 3 && entries.SequenceEqual(icons));
    using var png = new BinaryReader(File.OpenRead(Path.Combine(Root(), "mod", "wheel.png")));
    png.BaseStream.Position = 16;
    int Side() => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.ReadBytes(4));
    int across = Side(), high = Side();
    Check("e sta tutta nel foglio", across == 2560 && high == 640 * 3 + 128 * 2 && (icons.Sum() + 19) / 20 <= 2);
}

// Il passo di gruppo.
{
    CharacterId lead = new(1, 1), tardy = new(2, 1), quick = new(3, 1);
    (CharacterId Slowest, float? Cap)? Pace(params GroupPace.Mover[] mates) => GroupPace.Of(new(lead, 120, 0), mates);
    Check("da soli nessun passo", Pace() is null);
    Check("si va col piu' lento", Pace(new GroupPace.Mover(quick, 100, 50), new GroupPace.Mover(tardy, 45, 60)) == (tardy, 45f));
    Check("chi e' veloce non rallenta nessuno", Pace(new GroupPace.Mover(quick, 150, 50)) == (lead, null));
    Check("il piu' lento indietro si aspetta", Pace(new GroupPace.Mover(tardy, 100, 260)) is { Cap: > 89 and < 91 });
    Check("ma non piu' di tanto", Pace(new GroupPace.Mover(tardy, 100, 1500)) is { Cap: > 79 and < 81 });
    Check("un veloce indietro recupera da solo", Pace(new GroupPace.Mover(quick, 110, 1500), new GroupPace.Mover(tardy, 45, 60)) == (tardy, 45f));
    Check("non si aspetta chi e' troppo lontano", Pace(new GroupPace.Mover(tardy, 45, 2500)) is null);
    Check("chi non puo' muoversi non inchioda tutti", Pace(new GroupPace.Mover(tardy, 0, 50), new GroupPace.Mover(quick, 100, 50)) == (quick, 100f));
}

// Le spunte sui compagni.
{
    CharacterId a = new(1, 1), b = new(2, 1), c = new(3, 1);
    CharacterId[] squad = [a, b, c];
    var party = new Party();
    Check("senza spunte vale tutta la squadra", !party.Any && party.Present(squad).Count == 0);
    party.Toggle(a);
    party.Toggle(c);
    var both = party.Present(squad);
    Check("se ne spuntano piu' d'uno", both.SequenceEqual([a, c]) && ReferenceEquals(both, party.Present(squad)));
    Check("chi non c'e' piu' non conta", party.Present([b, c]).SequenceEqual([c]));
    party.Swap(before: b, now: a);
    Check("cambiando personaggio il gruppo resta quello", party.Present([b, c]).SequenceEqual([b, c]));
    party.Toggle(c);
    Check("un altro clic toglie la spunta", party.Present([b, c]).SequenceEqual([b]));
    party.Toggle(null);
    Check("la prima riga le toglie tutte", !party.Any && ReferenceEquals(party.Present(squad), party.Present(squad)));
    Check("il gruppo arriva uguale", Wire(w => WatchWire.WriteIds(w, squad), WatchWire.ReadIds).SequenceEqual(squad));
    bool refused = false;
    try { Wire(w => w.Write(int.MaxValue), WatchWire.ReadIds); } catch (InvalidDataException) { refused = true; }
    Check("una richiesta assurda si rifiuta", refused);
}

Console.WriteLine(failed == 0 ? "tutto a posto" : $"{failed} falliti");
return failed;
