using System.Collections.Generic;

namespace AkaiControl
{
    internal static class PadPalette
    {
        // APC mini mk2 Communications Protocol v1.0, pp. 4-5.
        // The pad picker uses row-major order. A profile stores the velocity,
        // so rearranging these swatches does not change existing assignments.
        public static readonly int[] Values =
        {
              4,   8, 113, 114, 90, 119, 40, 116, 56,   3,
              5,   9,  13,  21, 33,  37, 41,  48, 53,   2,
            106, 108, 109, 111, 34,  66, 45,  49, 57, 117
        };

        public static readonly string[] Names =
        {
            "Coral", "Apricot", "Lime", "Mint", "Turquoise",
            "Light cyan", "Cornflower", "Lavender", "Pink", "White",
            "Red", "Orange", "Yellow", "Green", "Spring green",
            "Sky blue", "Cobalt", "Violet", "Magenta", "Grey",
            "Crimson", "Copper", "Gold", "Leaf green", "Pine",
            "Ocean blue", "Blue", "Indigo", "Rose", "Charcoal"
        };

        public static readonly Dictionary<int, string> Hex = new Dictionary<int, string>
        {
            {  4,"FF4C4C"}, {  8,"FFBD6C"}, {113,"DCFF6B"}, {114,"80FFBD"}, { 90,"38FFCC"},
            {119,"E0FFFF"}, { 40,"4C88FF"}, {116,"8E66FF"}, { 56,"FF4C87"}, {  3,"FFFFFF"},

            {  5,"FF0000"}, {  9,"FF5400"}, { 13,"FFFF00"}, { 21,"00FF00"}, { 33,"00FF99"},
            { 37,"00A9FF"}, { 41,"0055FF"}, { 48,"874CFF"}, { 53,"FF00FF"}, {  2,"7F7F7F"},

            {106,"A8000A"}, {108,"D86A1C"}, {109,"FFE126"}, {111,"67B50F"}, { 34,"005935"},
            { 66,"00547F"}, { 45,"0000FF"}, { 49,"5400FF"}, { 57,"FF0054"}, {117,"404040"}
        };
    }
}
