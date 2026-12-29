using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Ui;
using Meitou.Game;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace MeitouDirectControl;

/// <summary>La bussola in alto: punti cardinali, luoghi che il giocatore conosce gia', segnalini messi sulla mappa e compagni di squadra.</summary>
sealed class Compass(Controller control, Settings settings)
{
    /// <summary>Mezza apertura della bussola, e fin dove si mostrano i compagni (unita' del gioco, 10 al metro); i luoghi, fin dove dice l'opzione.</summary>
    const float Half = MathF.PI / 2, MateReach = 50000, Closest = 300, ClosestMate = 60;
    const int MostPlaces = 6;

    static readonly string[] s_points = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    static readonly Vector4 s_ink = new(0.95f, 0.93f, 0.85f, 1), s_nest = new(0.9f, 0.4f, 0.3f, 1), s_ruin = new(0.6f, 0.58f, 0.53f, 1),
        s_fallen = new(0.95f, 0.2f, 0.15f, 1), s_ping = new(0.35f, 0.8f, 0.95f, 1);

    /// <summary>Il colore dei compagni.</summary>
    public static readonly Vector4 Mate = new(0.45f, 0.8f, 0.55f, 1);

    /// <summary>Il colore di dove si sta andando.</summary>
    public static readonly Vector4 Goal = new(0.98f, 0.78f, 0.35f, 1);

    /// <summary>Un luogo sulla bussola; sparisce avvicinandosi a <paramref name="Closest"/>. <paramref name="Who"/>: e' un compagno.</summary>
    public readonly record struct Place(string Name, Vector3 At, Vector4 Colour, float Distance, float Closest, CharacterId? Who = null);

    float _top;

    float Reach => settings.CompassRange * 10f;

    public bool Shown => settings.Compass && control.LookLocked && control.Host is not null;

    /// <summary>La fascia in alto e' occupata, dalla bussola o dal bersaglio: gli avvisi del gioco partono da sotto.</summary>
    public bool TakesRoom => Shown || control.Interaction.TargetShown || control.Travel.Active;

    float Height(PlayerInterface player) => Shown ? 48 * Scale(player) : 0;
    float Scale(PlayerInterface player) => control.Scale(player);

    /// <summary>Dove finisce, in pixel: il bersaglio sta sotto, e gli avvisi del gioco sotto il bersaglio.</summary>
    public float Bottom(PlayerInterface player) => _top + Height(player);

    /// <summary>Prende il posto a <paramref name="top"/> (in pixel, sotto l'eventuale scritta di pausa) e restituisce dove finisce la fascia, bersaglio compreso.</summary>
    public float TakeRoom(PlayerInterface player, float top)
    {
        _top = MathF.Round(top);
        return Bottom(player) + control.Interaction.TargetHeight(player) + control.Travel.Height(player);
    }

    public void Draw(List<UiControl> controls, PlayerInterface player)
    {
        if (!Shown) return;
        var snapshot = player.Session.CurrentSnapshot;
        if (Controller.Character(snapshot, control.Who) is not { } self) return;

        float s = Scale(player), middle = MathF.Round(player.Width / 2f), half = MathF.Round(MathF.Min(230 * s, player.Width * 0.3f)), row = _top + 20 * s;
        Interaction.Plate(controls, "compass-line", middle - half, row + 3 * s, half * 2, MathF.Max(1, MathF.Round(s)), s_ink with { W = 0.35f });

        // Le tacche ogni 15 gradi; il nord della mappa e' verso -Z, l'est verso +X.
        for (int i = 0; i < 24; i++)
        {
            float angle = i * MathF.PI / 12;
            if (Across(new Vector3(MathF.Sin(angle), 0, -MathF.Cos(angle)), Vector3.Zero) is not { } x) continue;
            bool named = i % 3 == 0, main = i % 6 == 0;
            float at = MathF.Round(middle + x * half), tall = (named ? 5 : 3) * s;
            Interaction.Plate(controls, $"compass-tick-{i}", at, row + 3 * s - tall, MathF.Max(1, MathF.Round(s)), tall, s_ink with { W = 0.7f * Fade(x) });
            if (named)
                Interaction.Text(controls, $"compass-{i}", s_points[i / 3], at, _top, s * (main ? 0.85f : 0.65f), s_ink with { W = (main ? 1 : 0.7f) * Fade(x) }, 60 * s);
        }

        int n = 0;
        var places = Places(player, snapshot, self);
        // I vicini per ultimi, sopra i lontani: piu' un luogo e' lontano, piu' e' piccolo e tenue.
        foreach (var place in places.OrderByDescending(p => p.Distance))
        {
            if (Across(place.At, self.Position) is not { } x) continue;
            bool goal = control.Travel.Goes(place);
            float close = ControlMath.Closeness(place.Distance, Reach), size = MathF.Round((goal ? 10 : 4 + 6 * close) * s);
            Interaction.Bar(controls, $"compass-place-{n++}", MathF.Round(middle + x * half - size / 2), MathF.Round(row + 3 * s - size / 2), size, size,
                (goal ? Goal : place.Colour) with { W = Fade(x) * (goal ? 1 : 0.45f + 0.55f * close) });
        }
        if (Ahead(places, self) is { } seen)
            Interaction.Text(controls, "compass-name", $"{seen.Name}  -  {ControlMath.DistanceText(seen.Distance)}", middle, row + 9 * s, s * 0.8f, s_ink, 500 * s);
    }

    /// <summary>Il luogo di cui la bussola scrive il nome, anche quando e' spenta.</summary>
    public Place? Ahead(PlayerInterface player)
    {
        var snapshot = player.Session.CurrentSnapshot;
        return Controller.Character(snapshot, control.Who) is { } self ? Ahead(Places(player, snapshot, self), self) : null;
    }

    Place? Ahead(List<Place> places, CharacterSnapshot self)
    {
        Place? ahead = null;
        float best = float.MaxValue;
        foreach (var place in places)
        {
            if (Across(place.At, self.Position) is not { } x || MathF.Abs(x) >= 0.09f) continue;   // circa 8 gradi
            // Tra due quasi in fila vince il piu' vicino: la distanza conta al massimo quanto 3 gradi.
            float score = MathF.Abs(x) + 0.03f * (1 - ControlMath.Closeness(place.Distance, Reach));
            if (score < best) (best, ahead) = (score, place);
        }
        return ahead;
    }

    /// <summary>Da -1 (sinistra) a 1 (destra) lungo la bussola; null alle spalle.</summary>
    float? Across(Vector3 to, Vector3 from)
    {
        float x = ControlMath.Bearing(control.Yaw, from, to) / Half;
        return MathF.Abs(x) < 1 ? x : null;
    }

    static float Fade(float x) => Math.Clamp((1 - MathF.Abs(x)) * 4, 0, 1);

    /// <summary>Solo cio' che la mappa del gioco mostra gia': i luoghi piu' vicini, piu' i propri avamposti e segnalini a qualunque distanza.</summary>
    List<Place> Places(PlayerInterface player, WorldSnapshot snapshot, CharacterSnapshot self)
    {
        var from = self.Position;
        var known = new List<Place>();
        var mine = new List<Place>();
        float Away(Vector3 at) => Vector2.Distance(new(at.X, at.Z), new(from.X, from.Z));
        void Add(List<Place> list, string name, Vector3 at, Vector4 colour, float reach, float closest = Closest, CharacterId? who = null)
        {
            float distance = Away(at);
            if (distance >= closest && distance <= reach) list.Add(new(name.Length > 0 ? name : "Unknown place", at, colour, distance, closest, who));
        }

        var map = player.WorldMap;
        MapStanding? Standing(string? faction) => map.MapFactionOf?.Invoke(faction)?.Standing;

        if (map.MapTowns?.Invoke() is { } towns)
            for (int i = 0; i < towns.Count && i < snapshot.Towns.Count; i++)
            {
                var town = towns[i].Town;
                if ((snapshot.Towns[i] & TownKnowledge.Discovered) == 0 || town.Type is TownType.NestMarker or TownType.Null
                    || Away(towns[i].Position) > Reach) continue;
                bool explored = (snapshot.Towns[i] & TownKnowledge.Explored) != 0;
                // In rosso dove si e' nemici, in grigio le rovine e cio' che non si e' ancora visitato, in chiaro dove vive qualcuno.
                var colour = !explored ? s_ruin : town.Type == TownType.Nest || Standing(town.Faction) == MapStanding.Enemy ? s_nest
                    : town.Type is TownType.Ruins or TownType.PointOfInterest ? s_ruin : s_ink;
                Add(known, town.ShownName(unexplored: !explored) ?? "", towns[i].Position, colour, Reach);
            }
        foreach (var camp in snapshot.Camps)
            if ((camp.Known & TownKnowledge.Discovered) != 0 && camp.Position is { } at) Add(known, camp.ShownName() ?? "", at, s_nest, Reach);
        // In rete ci sono anche gli avamposti degli altri giocatori: quelli sono luoghi come gli altri.
        foreach (var outpost in snapshot.Outposts)
        {
            if (outpost.Twin) continue;
            var standing = Standing(map.MapFactionId?.Invoke(outpost.Owner));
            if (standing == MapStanding.Player) Add(mine, outpost.Name, outpost.Position, WorldMap.PlayerColour, float.MaxValue);
            else Add(known, outpost.Name, outpost.Position, standing == MapStanding.Enemy ? s_nest : s_ink, Reach);
        }
        foreach (var pin in snapshot.MapPins)
            Add(mine, pin.Name, new(pin.X, 0, pin.Z), WorldMap.PinColourOf(pin.ColourIndex), float.MaxValue);

        foreach (var ping in snapshot.ActivePings)
            if (ping.ExpiresTick > snapshot.Tick) Add(mine, $"Ping: {ping.SenderName}", new(ping.X, ping.Y, ping.Z), s_ping, float.MaxValue, ClosestMate);

        foreach (var mate in Companions.Mates(player, self))
            Add(mine, mate.Down ? $"{mate.Name} (down)" : mate.Name, mate.Position, mate.Down ? s_fallen : Mate, MateReach, ClosestMate, mate.Id);

        return [.. known.OrderBy(p => p.Distance).Take(MostPlaces), .. mine];
    }
}
