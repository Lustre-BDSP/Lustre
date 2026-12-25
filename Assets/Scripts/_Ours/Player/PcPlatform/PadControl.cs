#if !SWITCH
// Its own file (it was in PcBindings.cs) because PcSdlPad, in Lustre.Player, uses it: Lustre.Player never references the game's code
// and its P/Invokes are compiled ahead of time on the phones.
namespace PcPlatform
{
    // A physical controller input, Xbox names (Backported from uDPRE: PadControl); bit (1 << value) in PcPadRaw's control mask.
    public enum PadControl
    {
        None = 0, A = 1, B = 2, X = 3, Y = 4, LB = 5, RB = 6, LT = 7, RT = 8, Back = 9, Start = 10, LS = 11, RS = 12,
        DpadUp = 13, DpadDown = 14, DpadLeft = 15, DpadRight = 16,
    }
}
#endif
