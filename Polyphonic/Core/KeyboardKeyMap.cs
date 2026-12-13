using Dalamud.Game.ClientState.Keys;

namespace Polyphonic.Core;

/// <summary>
/// Maps 37 chromatic notes (C3..C6, offsets 0..36) to a 3-octave PC keyboard layout
/// matching Piano Keyboard Mode.
/// </summary>
public static class KeyboardKeyMap
{
    private static readonly VirtualKey[] KeyTable =
    [
        // C3..B3 (offsets 0..11)
        VirtualKey.Z,
        VirtualKey.S,
        VirtualKey.X,
        VirtualKey.D,
        VirtualKey.C,
        VirtualKey.V,
        VirtualKey.G,
        VirtualKey.B,
        VirtualKey.H,
        VirtualKey.N,
        VirtualKey.J,
        VirtualKey.M,

        // C4..B4 (offsets 12..23)
        VirtualKey.Q,
        VirtualKey.KEY_2,
        VirtualKey.W,
        VirtualKey.KEY_3,
        VirtualKey.E,
        VirtualKey.R,
        VirtualKey.KEY_5,
        VirtualKey.T,
        VirtualKey.KEY_6,
        VirtualKey.Y,
        VirtualKey.KEY_7,
        VirtualKey.U,

        // C5..C6 (offsets 24..36)
        VirtualKey.I,
        VirtualKey.KEY_9,
        VirtualKey.O,
        VirtualKey.KEY_0,
        VirtualKey.P,
        VirtualKey.OEM_4,      // [
        VirtualKey.OEM_PLUS,   // =
        VirtualKey.OEM_6,      // ]
        VirtualKey.OEM_5,      // backslash
        VirtualKey.OEM_1,      // ;
        VirtualKey.OEM_7,      // '
        VirtualKey.OEM_COMMA,  // ,
        VirtualKey.OEM_PERIOD, // .
    ];

    private static readonly string[] Labels =
    [
        "Z", "S", "X", "D", "C", "V", "G", "B", "H", "N", "J", "M",
        "Q", "2", "W", "3", "E", "R", "5", "T", "6", "Y", "7", "U",
        "I", "9", "O", "0", "P", "[", "=", "]", "\\", ";", "'", ",", ".",
    ];

    private static readonly bool[] BlackKeyFlags =
    [
        false, true, false, true, false, false, true, false, true, false, true, false,
        false, true, false, true, false, false, true, false, true, false, true, false,
        false, true, false, true, false, false, true, false, true, false, true, false,
        false,
    ];

    public static ReadOnlySpan<VirtualKey> Keys => KeyTable;

    public static string GetShortLabel(int offset)
        => offset is >= 0 and < PitchConstants.NoteCount ? Labels[offset] : string.Empty;

    public static bool IsBlackKey(int offset)
        => offset is >= 0 and < PitchConstants.NoteCount && BlackKeyFlags[offset];

    public static bool TryGetOffset(VirtualKey key, out int offset)
    {
        for (var i = 0; i < KeyTable.Length; i++)
        {
            if (KeyTable[i] == key)
            {
                offset = i;
                return true;
            }
        }

        offset = -1;
        return false;
    }
}
