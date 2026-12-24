// I tipi del gioco che LootWire usa, ridotti ai loro campi: le prove girano senza il gioco.
namespace Meitou.Localisation
{
    public static class ShownText
    {
        public static string RecordName => "name";
        public static string Record(string record, string text, string field, string tags) => text;
    }
}

namespace Meitou.Simulation
{
    public readonly record struct CharacterId(int Slot, int Generation);

    public sealed record InventoryItemView(int Index, string Record, string Name, string Section, int X, int Y, int Width, int Height, int Quantity,
        float Weight, float Quality)
    {
        public string Material { get; init; } = "";
        public string Colour { get; init; } = "";
        public bool? DyeEnabled { get; init; }
        public string Company { get; init; } = "";
        public string ModTag { get; init; } = "";
        public string Tags { get; init; } = "";
        public int Level { get; init; }
        public float Charges { get; init; }
        public float MaxCharges { get; init; }
        public bool Unique { get; init; }
        public int BagItems { get; init; } = -1;
    }
}

namespace Meitou.Simulation.Items
{
    public sealed record InventoryItemToken(int Index, string Record)
    {
        public static InventoryItemToken Of(InventoryItemView item) => new(item.Index, item.Record);
    }
}
