// Lustre.Player: the player's own assembly - the first-run screen, the converter, the mods layer, the data folder, the command
// line (and next: the code generator and the game assembly's loader). It never references the game's code: on first start there
// is none yet (docs/PLAYER_PACKAGING.md 1a). The desktops (CoreCLR) then run the generated game assembly from Managed/, the phones
// (IL2CPP) load it through HybridCLR's interpreter. Lustre's other code - the parts that hook into the game - is compiled with the
// game and may use everything here, internals included.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
[assembly: InternalsVisibleTo("Lustre.DevTools")]   // the developer commands (--build-editlayer) use the graft library
