using Meitou.Modding;

namespace MeitouDirectControl;

/// <summary>Le opzioni mostrate nella pagina Mods delle impostazioni.</summary>
public sealed class Settings
{
    [Setting("Mouse sensitivity", Min = 0.1, Max = 3, Step = 0.05, SubGroup = "Camera")]
    public float Sensitivity { get; set; } = 1f;

    [Setting("Invert Y axis", SubGroup = "Camera")]
    public bool InvertY { get; set; }

    [Setting("Field of view", Hint = "Vertical degrees; the game uses 45.", Min = 35, Max = 90, Step = 1, SubGroup = "Camera")]
    public int FieldOfView { get; set; } = 55;

    [Setting("Camera height", Hint = "Relative to the character's height.", Min = 0.4, Max = 1.4, Step = 0.05, SubGroup = "Camera")]
    public float Height { get; set; } = 0.8f;

    [Setting("Shoulder offset", Min = 0, Max = 12, Step = 0.5, SubGroup = "Camera")]
    public float Shoulder { get; set; } = 5f;

    [Setting("Avoid walls and terrain", Hint = "Moves the camera closer when something blocks it.", SubGroup = "Camera")]
    public bool Collision { get; set; } = true;

    [Setting("Follow the floor", Hint = "Inside buildings, shows the floor the character is on.", SubGroup = "Camera")]
    public bool FollowFloor { get; set; } = true;

    [Setting("Pull back in combat", Hint = "The camera moves back and up, to show who surrounds you.", SubGroup = "Live camera")]
    public bool CombatCamera { get; set; } = true;

    [Setting("Lower while sneaking", SubGroup = "Live camera")]
    public bool SneakCamera { get; set; } = true;

    [Setting("Move closer indoors", SubGroup = "Live camera")]
    public bool IndoorCamera { get; set; } = true;

    [Setting("Widen the view while running", SubGroup = "Live camera")]
    public bool RunCamera { get; set; } = true;

    [Setting("Hit shake", Hint = "Percentage; 0 turns it off.", Min = 0, Max = 200, Step = 10, SubGroup = "Live camera")]
    public int HitShake { get; set; } = 100;

    [Setting("Clean interface", Hint = "Hides the game's panels in direct control. Hold Alt to show them; Shift+G changes this option.", SubGroup = "Interface")]
    public bool CleanUi { get; set; } = true;

    [Setting("Compass", Hint = "At the top: directions, known places, your map markers and your companions.", SubGroup = "Interface")]
    public bool Compass { get; set; } = true;

    [Setting("Compass range", Hint = "In metres: how far away the compass shows known places. Your own outposts, map markers and pings show at any distance.", Min = 500, Max = 5000, Step = 250, SubGroup = "Interface")]
    public int CompassRange { get; set; } = 2000;

    [Setting("Key list", Hint = "The mod's keys, to the left of the action wheel.", SubGroup = "Interface")]
    public bool KeyList { get; set; } = true;

    [Setting("Size of the mod's interface", Hint = "Percentage: labels, lists, compass, wheel. It adds to the game's own interface scale.", Min = 60, Max = 160, Step = 10, SubGroup = "Interface")]
    public int HudSize { get; set; } = 100;

    [Setting("Crosshair", Hint = "A crosshair at the centre of the screen instead of the cursor.", SubGroup = "Interaction")]
    public bool Crosshair { get; set; } = true;

    [Setting("Interaction labels", Hint = "Name and action of what is under the crosshair.", SubGroup = "Interaction")]
    public bool Prompts { get; set; } = true;

    [Setting("Slide along edges", Hint = "Where the ground ends, the character follows the edge or stops, instead of looking for another way round.", SubGroup = "Movement")]
    public bool SlideAlongEdges { get; set; } = true;

    [Setting("Blocked notice", Hint = "Says \"Too steep\" or \"Blocked\" when the character cannot go further.", SubGroup = "Movement")]
    public bool EdgeNotice { get; set; } = true;

    [Setting("Quick loot", Hint = "Shows what a body or container holds next to the crosshair, and takes it without opening a window.", SubGroup = "Interaction")]
    public bool QuickLoot { get; set; } = true;

    [Setting("Worth of loot", Hint = "Colours each price by its value per inventory cell, from worst to best: grey, white, yellow, light green, green. Also shows size, weight and value per kg of the chosen item.", SubGroup = "Interaction")]
    public bool LootWorth { get; set; } = true;

    [Setting("Good value per cell", Hint = "From how many cats per inventory cell a price turns yellow. Grey is below a fifth of it, light green from 3 times, green from 10 times. Raise it as you get richer.", Min = 5, Max = 200, Step = 5, SubGroup = "Interaction")]
    public int GoodValue { get; set; } = 10;

    [Setting("Load after taking", Hint = "For the chosen item: how much you would carry after taking it, and a warning when that puts you in a heavier class.", SubGroup = "Interaction")]
    public bool LoadAfter { get; set; } = true;

    [Setting("Hold to confirm", Hint = "Seconds to hold the key for a theft or a hostile action.", Min = 0.2, Max = 1.5, Step = 0.1, SubGroup = "Interaction")]
    public float HoldSeconds { get; set; } = 0.5f;

    [Setting("Idle companions", Hint = "Tells you when a companion stops working, for example because the mine is full.", SubGroup = "Companions")]
    public bool IdleNotices { get; set; } = true;

    [Setting("Companions' condition", Hint = "With the clean interface: a bar on the left for each squad mate, worst first. It is empty when they pass out.", SubGroup = "Companions")]
    public bool MateHealth { get; set; } = true;

    [Setting("Attacked target", Hint = "Name, arrow and red outline of who you are attacking.", SubGroup = "Combat")]
    public bool ShowTarget { get; set; } = true;

    [Setting("Target condition", Hint = "How close the enemy is to going down. When off, the wound figure stays.", SubGroup = "Health")]
    public bool FoeHold { get; set; } = true;

    [Setting("Your condition", Hint = "With the clean interface: a thin bar at the bottom centre, only when you are hurt or fighting. Otherwise the game's own panels show it.", SubGroup = "Health")]
    public bool OwnHealth { get; set; } = true;

    [Setting("Your wound figure", Hint = "Also the wound figure next to the bar; the game's medical panel shows the same.", SubGroup = "Health")]
    public bool OwnBody { get; set; }

    [Setting("Your bar's height", Hint = "Percentage from the top.", Min = 5, Max = 95, Step = 1, SubGroup = "Health")]
    public int CleanBarHeight { get; set; } = 93;

    [Setting("Size of the bars", Hint = "Percentage: bars, wound figures and the name of the target, on top of the size of the interface.", Min = 60, Max = 160, Step = 10, SubGroup = "Health")]
    public int HealthSize { get; set; } = 100;

    [Setting("Who attacks you", Hint = "Red arrows around the crosshair towards attackers off the screen.", SubGroup = "Combat")]
    public bool ShowThreats { get; set; } = true;

    [Setting("Hit marker", Hint = "The crosshair flashes when your target is hit, by you or by a companion.", SubGroup = "Combat")]
    public bool HitMarker { get; set; } = true;

    [Setting("Left click attacks", Hint = "On a hostile under the crosshair. On your own characters it does nothing, so you never switch by accident. When off, the click selects as in the base game.", SubGroup = "Combat")]
    public bool ClickAttacks { get; set; } = true;

    [Setting("Interaction distance", Hint = "How far the Interact key reaches; the character walks up by itself. 10 is one metre, so 100 is 10 metres.", Min = 20, Max = 300, Step = 10, SubGroup = "Interaction")]
    public int Reach { get; set; } = 100;

    [Setting("Stop on release", Hint = "Stops the character as soon as you release the keys.", SubGroup = "Movement")]
    public bool StopOnRelease { get; set; } = true;
}
