#if !SWITCH
// PC platform layer: the automated-test side of the -pcinput scripts.
// PcInput hands it every command it does not know itself. These commands wait on game state instead of guessed times, move the
// player with the game's own route search (Dpr.RouteSearch.FieldObjectRoute over the zone's attribute matrix) and real stick
// input (so doors and step events fire as in play), check state (PASS / FAIL lines in the log), and cheat where a test must
// skip ahead (warp, teleport, flags / works, a Pokemon, a script label, fast-forward). Only active in a -pcinput run.
//
//   ff <1|2|3|4|6|8>                     fast-forward at that speed (1 = off); the frame rate caps it, -nographics lifts that cap
//   waitidle [timeout s=60]              until the player can move: field loaded, no script running, no transition, no battle
//   advance [timeout s=120]              tap A while a script / message holds the player, until idle again
//   save [timeout s=30]                  the game's autosave at the current position (a story step keeps its progress)
//   waitzone <ZoneID> [timeout s=60]     until the player is in that zone (then idle)
//   waitbattle [timeout s=120]           until a battle is running
//   waitfield [timeout s=300]            until back in the field and idle (after a battle / scene)
//   where                                log zone, area, grid position, script / input state, party size
//   upright                              the picture on the screen is the compositor's the right way up (at every render scale and upscaler)
//   finite                               the bloom's safety net leaves healthy texels as they are and drops infinite or invalid ones
//   doors                                log the current area's warps: index, grid position, target zone and arrival index
//   map [radius=12]                      log an ASCII map around the player (walkable / blocked / grass / water / ^ / muddy slope / characters /
//                                        doors / other zones) as the camera shows it
//   goto <gx> <gz> [timeout s=30]        walk there (route search + stick); logs FAIL if no route or stuck
//   gotodoor <ZoneID> [timeout s=30]     walk to the warp leading to that zone and step through it, then wait for the zone
//   gotozone <ZoneID> [timeout s=60]     walk across the map into a neighbouring zone (a route, a town) - no door needed; story
//                                        scenes on the way are tapped through (A) and the walk re-planned, up to 10
//   tp <gx> <gz>                         cheat: put the player on that grid cell
//   warp <ZoneID> [arrival index=0]      cheat: change zone as a door would
//   encounter [timeout s=90]             walk to the nearest encounter grass and pace in it until a wild battle starts
//   config <ConfigID> <value>            a save option (MessageSpeed 2 = fast text, BattleAnim ...), as the settings store it
//   trainerbattle <TrainerID> [<TrainerID>] [@<ZoneID>]  cheat: the script command's trainer battle from the field (a second
//                                        ID: a double; @zone: only when the player is there, else FAIL and no battle)
//   setflag <n> <0|1> / setsys <n> <0|1> / setwork <n> <value>     cheat: event flag / system flag / work
//   givepoke <monsno> <level> [form]     cheat: add a Pokemon to the party (in that form)
//   label <script label>                 run an event script label now (EvDataManager.JumpLabel)
//   assert soundout <n>: Wwise's main output has that many channels (not with mute sound servers: 0 then)
//   assert flag|sys <n> <0|1>, assert work <n> <v>, assert zone <ZoneID>, assert party <count>, assert idle,
//   assert levelcap <n> (Lumi), assert monslimit <end>, assert level <slot> <n>, assert expgain <slot> zero|positive|<n> (since
//   markexp), assert text <words...> (a visible UI text contains them)
//   wildbattle <monsno> <level>          cheat: start a wild battle (as the script command does); `advance` fights it with A
//   cutoutfade <texture index> <seconds> the field's cut-out fade-out an encounter sequence plays (Fader in Cutout mode with the
//                                        encounter fade texture, shader Delphis/Battle/Encount02) - for rendering tests
//   partyswap <slot> <slot|last>         cheat: swap two party members (1-based; last = the newest)
//   poketchapp <app id> [monsno]         cheat: the Poketch with that app (DPData.POKETCH_APPID; 7 = Day-Care Checker) open
//                                        on it; monsno: that Pokemon in the Day-Care, with an egg - for rendering tests
//   poketchlarge                         enlarge the Poketch (its apps take input only then; R click in game)
//   poketchbutton <n>                    press the current Poketch app's button n (0-based)
//   openwindow box | zukan | townmap | shop  open the Pokemon box (as a PC does), the Pokedex, the town map or a Mart's shop (UI tests);
//                                        openwindow viewer <slot 1..6>: the Pokedex model viewer of a party member;
//                                        openwindow compare <species>: its size comparison
//   testmenu ctx | scroll                a context menu with no cancel (five items "Test 1".."Test 5") as the professor's rival-name
//                                        choice (Demo_Hakase) / a script's scrolled menu opens it; a pick logs "testmenu: picked <text>"
//   pointat ctx|party|xmenu <n>          move the (scripted) mouse onto item n (0-based) of the open context menu / party / X menu
//   pointat text <words...>              ... onto the visible UI text that contains these words (start menu rows and buttons)
//   xmenu select <n|quit|type>           cheat: the open X menu's selection on item n / on Quit Game / on that ItemType (Pokemon,
//                                        Bag ...; no input, no sound)
//   assert menuselect <n>, assert partyselect <n>: the open context menu's / party's selected item; assert partyswap 0|1,
//   assert xmenuswap 0|1: a swap in progress; assert xmenuquitlast: Quit Game is the X menu's last item (not swapped)
//   uitexdump <under> <outdir>           every distinct texture of the UI Images / RawImages under objects whose name contains
//                                        <under> (e.g. Townmap) saved as PNG through a blit (game textures are not readable;
//                                        the user's own game data, kept local - research only)
//   underground [local|lan]              multiplayer: into / out of the Underground as the Explorer Kit does
//   colosseum [single|double|multi]      multiplayer: into the local Colosseum (UNION03) as its front desk does
//   randomencounters off | on            ordinary random encounters (walking in grass) off for this run: only Poke Radar patches start
//                                        battles (Lumi's encounter code checks RandomEncountersOff)
//   skinned                              every visible SkinnedMeshRenderer's motion-vector settings (mode, skinned motion vectors,
//                                        update when off-screen, quality, root bone, priority, static flags, transform changes)
//   bodies                               the drawn height and length in metres of every visible character (true size checks)
//   fps start | fps stop                 frames per second between the two (real time; a GPU-bound run measures the GPU)
//   timescale <x>                        Time.timeScale = x (0 stops game time - animations, shader _Time - while frames still
//                                        render; run `ff 1` first, fast-forward sets the scale) - for rendering tests
//   renderers [min queue]                log every visible renderer (layer, shader, render queue, size) - for rendering tests
//   water <refl 0|1|2> <realistic 0|1> [flip 0|1] [distortion]   the Options' water rows at once (reflections Off / Subtle /
//                                        Clear, quality Original / Realistic; PcWaterOptions, not saved)
//   waterlook <foam width> <foam> <refraction> <glint>         the Realistic tuning (PcWater.Look) - for screenshots
//   waterstretch <s>                     Clear reflections: depth stretch of the mirrored scene (PcWater.ClearStretch) - for screenshots
//   waterabsorb <r> <g> <b> <strength>   the Realistic absorption per _TransDistance (PcWater.Absorb) - for screenshots
//   waterinfo [png name]                 log PcWater's state (materials, plane, texture); a name saves the reflection texture
//                                        as <shot folder>/<name>.png
//   shore [n=0] [radius=40]              cheat: teleport to the n-th best walkable cell of this zone with water in front of it
//                                        (screen up) - for water screenshots
//   options [mp]                         open the Options window (as the X menu does; mp: the Multiplayer menu) - for UI tests
//   optrow <game option key>             in the open Options window: the page of that game option's row, the row selected (then
//                                        press Left / Right as a player would); assert optrow <key> <value index> locked|open:
//                                        the row shows that value and is (not) greyed out
//   prompts <style> [device] | prompts log  button prompts for this run: switch|auto|xbox|playstation|keyboard; Auto's device
//                                        keyboard|xbox|playstation|nintendo|pad|touch; log = what the key icons show (PcButtonPrompts)
//   uiarea 16:9 | full                   the UI area for this run (PcSafeArea: full width on a screen wider than 16:9)
//   evstate                              log the running script (label, command), the trainer-sight sequence and its trainers' approach
//   uitree [name filter]                 log every visible Graphic of the screen canvases: path, screen rect, anchors, type, texture
//                                        (the safe area: which images are backgrounds)
//   cameraoff <name>                     disable the enabled camera(s) of that name - for rendering tests
//   cameras                              log every enabled camera (order, target, mask, URP stack role) - for rendering tests
//   selftest sixiv|illegal|poketch       Luminescent rules checked through the game's code (PASS / FAIL)
//   giveitem <itemno> <n>, shortcut <slot 0-3> <itemno> (Y register), setmoves <slot> <waza>..., setability <slot> <tokusei>, setroamer <481|488> <level> (active in this zone)    cheats
//   radar                                cheat: shake the grass around the player (the Poke Radar);  gotopatch: walk into a patch
//   assert item <itemno> <n>, assert hasmove <slot> <waza>, assert enemy [not] <monsno>, assert menupivot <x> <y>,
//   assert probe <name> <min> [max]      (probes: counters the game bumps at Luminescent decision points; resetprobes)
//   assert boxmon <box 1..40> <slot 1..30> <species|0>, assert boxcount <box 1..40> <n>, assert owned <species> <n> (party + all
//   boxes: a Pokemon moved around the box is neither lost nor copied)
//   markexp                              remember the party's exp (for assert expgain);  logtext  log every visible UI text
//   quit                                 log the PASS / FAIL totals and quit (exit code 0 = no FAIL, 1 = a FAIL)
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static PcPlatform.PcLibc;   // P/Invokes in Lustre.Player: compiled ahead of time on the phones (PcNativeCalls.cs)

namespace PcPlatform
{
    public static partial class PcTest
    {
        public static int Passed { get; private set; }
        static bool poketchFilled;
        static uint s_cryId;                // the playing id of the last `cry` step
        static float s_cryDurMs = -1f;      // its media's duration (Wwise's AK_Duration callback), -1 = none yet
        static bool s_cryEnded;
        static Camera viewCam;
        public static int Failed { get; private set; }

        static readonly HashSet<string> Ops = new HashSet<string> {
            "ff", "waitidle", "waitzone", "waitbattle", "waitfield", "where", "weather", "dooropen", "clipblobs", "doors", "finite", "upright", "goto", "gotodoor", "tp", "warp",
            "setflag", "setsys", "setwork", "givepoke", "label", "assert", "quit", "advance", "save", "gotozone", "map", "wildbattle", "markexp", "logtext", "throwbcl", "partyswap",
            "selftest", "giveitem", "shortcut", "setmoves", "setability", "setroamer", "radar", "gotopatch", "resetprobes", "soundend", "closing", "saving", "demo", "cutoutfade", "poketchapp",
            "poketchbutton", "poketchlarge", "uitree", "prompts", "uiarea", "upscaling", "evstate", "cameras", "timescale", "cameraoff", "options", "gfx", "gfxset", "photo", "water", "waterlook", "waterabsorb", "waterstretch", "waterinfo", "shore", "renderers", "fps", "skinned", "bodies", "randomencounters", "openwindow", "testmenu", "pointat", "xmenu", "bank", "nowloading", "menulang", "menutexts", "mem", "trainerbattle", "config", "encounter", "bonetrace", "fieldtrace", "scenedump", "viewcam", "orbit", "msgdump", "radarchain", "logwild", "wildtable", "wildsim", "rift", "particles", "npcanims",
            "mpselftest", "mphost", "mpjoin", "mpwait", "mpanswer", "mpexpect", "mpsockets", "mpleave", "mpforget", "mpteam", "ruletweak", "givebox", "gameoption", "mpprofiles", "unionroom", "unionstate", "gotoopc", "waittext", "advanceto", "faceopc", "uitexdump", "colosseum", "evjump", "contestinfo", "underground", "ugdig", "ugwall", "ugbase", "worldstate", "chat", "chatraw", "chatexpect", "chatmute", "chatmuted", "feedtell", "partner", "battlestate", "itemevolve", "levelevolve", "tradeevolve", "ugpool", "uglottery", "setsteps", "timepenalty", "tpnpc", "ridebike", "findui", "mpinvite", "mpreply", "mptrade", "icon", "cutinfx", "fossil", "rnd", "cry", "crypos",
            "partyhp", "holditem", "enemymoves", "enemyitem", "enemypoke", "enemysolo", "mega", "alpha", "shiny", "signs", "wildtera", "ugstatues", "ugplace", "daytime", "music", "spots", "optrow", "inputtrace", "capfps", "seqshots", "ficklebeam", "lively", "fusion", "setui", "emote", "wild", "talkwords", "raid", "teratype", "takes" };

        public static bool Knows(string op) { return Ops.Contains(op); }

        // the step randomencounters off: ordinary random encounters do not start battles (tests where they would be noise)
        public static bool RandomEncountersOff { get; private set; }

        // the step ficklebeam double|single|random: Fickle Beam's 30% roll comes out as given (tests of its boosted scene)
        public static int FickleBeamForce { get; private set; } = -1;

        static float fpsStart = -1f;
        static int fpsFrame, fpsTimesAt, fpsGc;
        // the fps window's GPU frame times (FrameTimingManager, player setting enableFrameTimingStats): captured at the start of each
        // frame's rendering (RenderPipelineManager.beginContextRendering) - read elsewhere on Vulkan they come back as garbage
        static bool gpuHooked, gpuTiming;
        static double gpuSum;
        static int gpuN;
        static readonly FrameTiming[] gpuOne = new FrameTiming[1];

        static int gpuFrame = -1;

        static void GpuSample(UnityEngine.Rendering.ScriptableRenderContext context, List<Camera> cameras)
        {
            if (Time.frameCount == gpuFrame)
                return;                         // (one sample per frame: a frame can render several contexts - render requests)
            gpuFrame = Time.frameCount;
            FrameTimingManager.CaptureFrameTimings();
            if (!gpuTiming || FrameTimingManager.GetLatestTimings(1, gpuOne) < 1)
                return;
            double g = gpuOne[0].gpuFrameTime;
            if (g > 0 && g < 1000)
            {
                gpuSum += g;
                gpuN++;
            }
        }

        // ---- state ------------------------------------------------------------------------------------------------------------
        static FieldPlayerEntity Player { get { return EntityManager.activeFieldPlayer; } }

        static bool ScriptRunning
        {
            get
            {
                var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                return ev != null && ev.IsRunningEvent();
            }
        }

        public static bool Idle
        {
            get
            {
                return Player != null && PlayerWork.isPlayerInputActive && !ScriptRunning && !PlayerWork.isBattling
                    && PlayerWork.transitionZoneID == ZoneID.UNKNOWN && !FieldConnector.IsSetupOperationRunning;
            }
        }

        static string State()
        {
            var p = Player;
            string pos = p != null ? p.gridPosition.x + "," + p.gridPosition.y + " (world " + p.worldPosition.x.ToString("0.##", CultureInfo.InvariantCulture)
                + "," + p.worldPosition.z.ToString("0.##", CultureInfo.InvariantCulture) + ")" : "no player";
            string area = "?";
            try { area = GameManager.mapInfo[(int)PlayerWork.zoneID].AreaID.ToString(); } catch (Exception) { }
            return "zone " + PlayerWork.zoneID + " area " + area + " at " + pos + " | script " + (ScriptRunning ? RunningLabel() : "-")
                + " input " + (PlayerWork.isPlayerInputActive ? "on" : "off") + (PlayerWork.isBattling ? " BATTLE" : "")
                + " | party " + PartyCount() + " | t " + Time.time.ToString("0.0", CultureInfo.InvariantCulture)
                + " | " + (Time.unscaledDeltaTime > 0f ? (1f / Time.unscaledDeltaTime).ToString("0", CultureInfo.InvariantCulture) : "?") + " fps x"
                + PcGameSpeed.Scale.ToString("0.0", CultureInfo.InvariantCulture);
        }

        // The label of the script running now (the top of EvDataManager's event list), or "running" if it cannot be read.
        static string RunningLabel()
        {
            try
            {
                var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                int i = ev.Lumi_eventListIndex;
                var list = ev.Lumi_eventList;
                if (list != null && i >= 0 && i < list.Length && list[i] != null)
                    return list[i].GetScript.Label;
            }
            catch (Exception) { }
            return "running";
        }

        // the species in a box slot (tray, pos from 0), 0 when it is empty (an egg counts as its species)
        static int BoxSpecies(int tray, int pos)
        {
            var pp = global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
            return pp.IsNull() ? 0 : (int)pp.GetMonsNo();
        }

        static string BoxList(int tray)
        {
            var parts = new List<string>();
            for (int pos = 0; pos < global::Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
            {
                int s = BoxSpecies(tray, pos);
                if (s != 0) parts.Add((pos + 1) + ":" + s);
            }
            return parts.Count == 0 ? "empty" : string.Join(" ", parts);
        }

        static int PartyCount()
        {
            try { return (int)PlayerWork.playerParty.GetMemberCount(); } catch (Exception) { return -1; }
        }

        // ---- the open party / X menu and their private fields (testmenu, pointat, xmenu, assert partyswap / xmenuswap)
        static global::Dpr.UI.PokemonParty OpenParty()
        {
            foreach (var p in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.PokemonParty>())
                if (p != null && p.isActiveAndEnabled)
                    return p;
            return null;
        }

        static global::Dpr.UI.ContextMenuWindow OpenContextMenu()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.ContextMenuWindow>())
                if (w != null && w.isActiveAndEnabled)
                    return w;
            return null;
        }

        static global::Dpr.UI.XMenuTop OpenXMenu()
        {
            foreach (var x in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.XMenuTop>())
                if (x != null && x.isActiveAndEnabled)
                    return x;
            return null;
        }

        static List<XMenuTopItem> XMenuItems(global::Dpr.UI.XMenuTop xmenu) => xmenu != null ? Private(xmenu, "_activeItems") as List<XMenuTopItem> : null;

        static object Private<T>(T o, string field) => typeof(T).GetField(field, System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.GetValue(o);

        static void Log(string s) { UnityEngine.Debug.Log("[PcTest] " + s); }

        // ---- inputtrace <seconds>: one line per frame - the game's pad bits (GameController), the UI's d-pad mask, the current
        // window and the open party list's state (who reads the input a menu does not react to). Logged at the pad sample, before
        // the frame's game update: push and the selection are as the last frame left them.
        static float inputTraceUntil = -1f;
        static void InputTraceFrame()
        {
            var w = PcMouseUi.CurrentWindow;
            var party = OpenParty();
            string ps = "none";
            if (party != null)
            {
                var items = Private(party, "_activeItems") as System.Collections.ICollection;
                var pin = Private(party, "_input") as global::Dpr.UI.UIInputController;
                ps = "sel " + party.selectIndex + " active " + Private(party, "_isActived") + " items " + (items != null ? items.Count : -1)
                    + " input " + (pin == null ? "null" : pin.inputEnabled.ToString());
            }
            var win = w != null ? typeof(global::Dpr.UI.UIWindow).GetField("_input", System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic)?.GetValue(w) as global::Dpr.UI.UIInputController : null;
            Log(string.Format(CultureInfo.InvariantCulture, "inputtrace frame {0} on 0x{1:x} push 0x{2:x} repeat 0x{3:x} stickL {4:F2},{5:F2} pad {6:F0},{7:F0}"
                + " | StickLDown 0x{8:x} ButtonB 0x{9:x} | window {10} input {11} same {12} | party {13} | hover due {14}",
                Time.frameCount, global::GameController.on, global::GameController.push, global::GameController.repeat,
                global::GameController.analogStickL.x, global::GameController.analogStickL.y, global::GameController.digitalPad.x, global::GameController.digitalPad.y,
                global::Dpr.UI.UIManager.StickLDown, global::Dpr.UI.UIManager.ButtonB, w != null ? w.GetType().Name : "none",
                win == null ? "null" : win.inputEnabled.ToString(), party != null && win != null && ReferenceEquals(Private(party, "_input"), win), ps, PcMouseHover.HoverDue));
        }

        static readonly List<uint> markedExp = new List<uint>();

        // ---- probes: counters the game code bumps at decision points (only in a scripted run) -------------------------------
        static readonly Dictionary<string, int> probes = new Dictionary<string, int>();

        public static void Probe(string name)
        {
            if (!PcInput.Scripted)
                return;
            probes.TryGetValue(name, out int n);
            probes[name] = n + 1;
            // Keep the scripted frame log attributable to the actual move window.
            // Screenshot schedules can include menu waits and post-hit dialogue.
            if (name == "sv_move" || name == "sv_move_complete")
                UnityEngine.Debug.Log($"[PcTest] {name} #{n + 1} frame {Time.frameCount}");
        }

        static int ItemCount(int itemNo)
        {
            var info = ItemWork.GetItemInfo(itemNo);
            return info != null ? info.count : 0;
        }

        static List<Vector2Int> RadarPatches()
        {
            var list = new List<Vector2Int>();
            var data = global::Dpr.Field.SwayGrass.PcTest_GrassData;
            if (data != null)
                foreach (var g in data)
                    if (g != null && g.enable)
                        list.Add(Grid(g.position));
            return list;
        }

        // ---- self tests: Luminescent rules checked through the game's own code paths --------------------------------------
        static void SelfTest(string name)
        {
            if (name.StartsWith("shinyrolls", StringComparison.Ordinal))
            {
                // the shiny odds option (PcGameOptions shiny; Lumi.Toggles.ShinyRollsVanilla): a new InitialSpec rolls that often
                int want = int.Parse(name.Substring("shinyrolls".Length), CultureInfo.InvariantCulture);
                var spec = new global::Pml.PokePara.InitialSpec();
                Check(spec.rareTryCount == want, "selftest " + name + ": rareTryCount " + spec.rareTryCount);
                return;
            }
            switch (name)
            {
                case "sixiv":
                {
                    // A Pokemon made with 6 guaranteed IVs gets all six at 31 (vanilla: the request is reset)
                    var spec = new global::Pml.PokePara.InitialSpec();
                    spec.monsno = global::Pml.MonsNo.HUSIGIDANE;
                    spec.level = 5;
                    spec.talentVNum = 6;
                    var pp = new global::Pml.PokePara.PokemonParam(spec);
                    var ivs = new List<uint>();
                    for (int i = 0; i < 6; i++)
                        ivs.Add(pp.GetTalentPower((global::Pml.PokePara.PowerID)i));
                    Check(ivs.TrueForAll(v => v == 31), "selftest sixiv: IVs " + string.Join("/", ivs));
                    break;
                }
                case "illegal":
                {
                    // validity_checks: the illegal flag is never set and always reads legal
                    var pp = new global::Pml.PokePara.PokemonParam(global::Pml.MonsNo.HUSIGIDANE, 5, 1234567);
                    pp.GetAccessor().SetDprIllegalFlag(true);
                    Check(!pp.GetAccessor().GetDprIllegalFlag(), "selftest illegal: the flag stays off after SetDprIllegalFlag(true)");
                    break;
                }
                case "poketch":
                {
                    // correct_hm: Surf (Naminori) follows badge flag 127 (Pastoria), Defog (Kiribarai) flag 128 (Hearthome)
                    var f127 = (global::Dpr.EvScript.EvWork.SYSFLAG_INDEX)127;
                    var f128 = (global::Dpr.EvScript.EvWork.SYSFLAG_INDEX)128;
                    bool o127 = PlayerWork.GetSytemFlag(f127), o128 = PlayerWork.GetSytemFlag(f128);
                    PlayerWork.SetSytemFlag(f127, true);
                    PlayerWork.SetSytemFlag(f128, false);
                    bool surf = FieldPoketch.IsGetHidenWaza(FieldPoketch.HidenWazaType.Naminori);
                    bool defog = FieldPoketch.IsGetHidenWaza(FieldPoketch.HidenWazaType.Kiribarai);
                    PlayerWork.SetSytemFlag(f127, o127);
                    PlayerWork.SetSytemFlag(f128, o128);
                    Check(surf && !defog, "selftest poketch: with only badge flag 127 Surf is " + surf + " (want True), Defog " + defog + " (want False)");
                    break;
                }
                default:
                    Check(false, "selftest " + name + ": unknown");
                    break;
            }
        }

        // Every visible UI text (TextMeshPro and uGUI) with content, distinct.
        static List<string> ScreenTexts()
        {
            var list = new List<string>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<global::TMPro.TMP_Text>())
                if (t != null && t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && !list.Contains(t.text.Trim()))
                    list.Add(t.text.Trim());
            foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>())
                if (t != null && t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && !list.Contains(t.text.Trim()))
                    list.Add(t.text.Trim());
            return list;
        }

        static void Check(bool ok, string what)
        {
            if (ok) Passed++; else Failed++;
            UnityEngine.Debug.Log("[PcTest] " + (ok ? "PASS " : "FAIL ") + what + " | " + State());
        }

        // ---- a step -----------------------------------------------------------------------------------------------------------
        public class Run
        {
            public string op;
            public string[] t;
            public float timeout;
            public Vector3[] route;
            public int next;
            public Vector3 lastPos;
            public float stuck;
            public bool started, done, stepping;
            public float stepT;
            public Vector3 doorWorld;
            public bool doorSeg;            // a door entity: push towards doorTarget (past the middle of its trigger segment)
            public Vector3 doorTarget;
            public ZoneID doorZone;
            public Vector2Int goal;
            public float nudgeT;
            public int nudges, replans, events;
            public bool inEvent;
            public float eventT;
            public HashSet<Vector2Int> blocked = new HashSet<Vector2Int>();
            public bool noSideStep, sideStepRefused;     // gotopatch: a blocked step ends the walk instead of side-stepping
            public int approach;                         // gotopatch: which (patch, side) is being tried
            public bool patchPlaced;
            public bool grassFound, inGrass, savedEncOff;    // encounter
            public Vector2Int grassB;
            public float paceT;
        }

        public static Run Parse(string[] t)
        {
            var r = new Run { op = t[0].ToLowerInvariant(), t = t, doorZone = ZoneID.UNKNOWN };
            switch (r.op)
            {
                case "waitidle": r.timeout = t.Length > 1 ? F(t[1]) : 60f; break;
                case "waittext": case "advanceto": r.timeout = Opt(t, "timeout=") != null ? F(Opt(t, "timeout=")) : 60f; break;
                case "mpjoin": r.timeout = Opt(t, "timeout=") != null ? F(Opt(t, "timeout=")) : 60f; break;
                case "mpwait": r.timeout = Opt(t, "timeout=") != null ? F(Opt(t, "timeout=")) : 90f; break;
                case "mpteam": r.timeout = Opt(t, "timeout=") != null ? F(Opt(t, "timeout=")) : 60f; break;
                case "mptrade": r.timeout = Opt(t, "timeout=") != null ? F(Opt(t, "timeout=")) : 30f; break;
                case "advance": r.timeout = t.Length > 1 ? F(t[1]) : 120f; break;
                case "save": r.timeout = t.Length > 1 ? F(t[1]) : 30f; break;
                case "waitzone": r.timeout = t.Length > 2 ? F(t[2]) : 60f; Zone(t[1]); break;
                case "waitbattle": r.timeout = t.Length > 1 ? F(t[1]) : 120f; break;
                case "waitfield": r.timeout = t.Length > 1 ? F(t[1]) : 300f; break;
                case "goto": I(t[1]); I(t[2]); r.timeout = t.Length > 3 ? F(t[3]) : 30f; break;
                case "gotodoor": Zone(t[1]); r.timeout = t.Length > 2 ? F(t[2]) : 30f; break;
                case "dooropen": Zone(t[1]); break;
                case "clipblobs": if (t.Length < 3) throw new FormatException("clipblobs needs a bundle folder and an output folder"); break;
                case "gotozone": Zone(t[1]); r.timeout = t.Length > 2 ? F(t[2]) : 60f; break;
                case "tp": I(t[1]); I(t[2]); break;
                case "water": I(t[1]); I(t[2]); if (t.Length > 3) I(t[3]); if (t.Length > 4) F(t[4]); break;
                case "waterlook": F(t[1]); F(t[2]); F(t[3]); F(t[4]); break;
                case "waterabsorb": F(t[1]); F(t[2]); F(t[3]); F(t[4]); break;
                case "waterstretch": F(t[1]); break;
                case "shore": if (t.Length > 1) I(t[1]); if (t.Length > 2) I(t[2]); break;
                case "warp": Zone(t[1]); break;
                case "wildtable": Zone(t[1]); break;
                case "wildsim": I(t[1]); break;
                case "setflag": case "setsys": case "setwork": I(t[1]); I(t[2]); break;
                case "givepoke": I(t[1]); I(t[2]); if (t.Length > 3) I(t[3]); if (t.Length > 4 && t[4] != "m" && t[4] != "f") throw new FormatException("givepoke's sex is m or f"); if (t.Length > 5 && t[5] != "shiny") throw new FormatException("givepoke's 6th argument is shiny"); break;
                case "wildbattle": I(t[1]); I(t[2]); break;
                case "config": if (t.Length < 3) throw new FormatException("config needs an id and a value"); I(t[2]); break;
                case "upscaling":
                    if (t[1] == "locks") { if (t.Length < 4) throw new FormatException("upscaling locks needs a render scale and an upscaler"); if (t[2] != PcUpscaling.NativeAaValue) F(t[2]); }
                    else if (t[1] != "state") { if (t[1] != PcUpscaling.NativeAaValue) F(t[1]); if (t.Length < 3) throw new FormatException("upscaling needs a render scale and an upscaler"); }
                    break;
                case "trainerbattle": if (t.Length < 2) throw new FormatException("trainerbattle needs a TrainerID"); break;
                case "cutoutfade": I(t[1]); F(t[2]); break;
                case "poketchapp": I(t[1]); if (t.Length > 2) I(t[2]); break;
                case "poketchbutton": I(t[1]); break;
                case "partyswap": I(t[1]); if (t[2] != "last") I(t[2]); break;
                case "giveitem": I(t[1]); I(t[2]); break;
                case "shortcut": I(t[1]); I(t[2]); break;
                case "setmoves": I(t[1]); for (int k = 2; k < t.Length; k++) I(t[k]); break;
                case "setability": I(t[1]); I(t[2]); break;
                case "setroamer": I(t[1]); I(t[2]); break;
                case "gotopatch": r.timeout = t.Length > 1 ? F(t[1]) : 30f; break;
                case "encounter": r.timeout = t.Length > 1 ? F(t[1]) : 90f; break;
                case "selftest": if (t.Length < 2) throw new FormatException("selftest needs a name"); break;
                case "label": if (t.Length < 2) throw new FormatException("label needs a name"); break;
                case "assert": if (t.Length < 2) throw new FormatException("assert needs a kind"); break;
                case "ff": I(t[1]); break;
                case "inputtrace": F(t[1]); break;
            }
            return r;
        }

        static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
        /// <summary>The value of a "name=value" word of the step, or null.</summary>
        static string Opt(string[] a, string name)
        {
            for (int i = 1; i < a.Length; i++) if (a[i].StartsWith(name, StringComparison.Ordinal)) return a[i].Substring(name.Length);
            return null;
        }
        static Udpr.Multiplayer.MpBeaconBrowser mpBrowser;

        // readlink: PcLibc (Lustre.Player), imported with `using static`

        /// <summary>This process's inet sockets as "udp 0.0.0.0:7777" (Linux only; empty elsewhere).</summary>
        static List<string> OwnSockets()
        {
            var r = new List<string>();
            if (Application.platform != RuntimePlatform.LinuxPlayer) return r;
            var inodes = new HashSet<string>();
            var buf = new byte[256];
            foreach (var fd in System.IO.Directory.GetFiles("/proc/self/fd"))
            {
                long n = (long)ReadLink(fd, buf, (IntPtr)buf.Length);
                if (n <= 0) continue;
                string target = System.Text.Encoding.ASCII.GetString(buf, 0, (int)n);
                if (target.StartsWith("socket:[", StringComparison.Ordinal)) inodes.Add(target.Substring(8, target.Length - 9));
            }
            foreach (var proto in new[] { "tcp", "udp", "tcp6", "udp6" })
            {
                string path = "/proc/self/net/" + proto;
                if (!System.IO.File.Exists(path)) continue;
                var lines = System.IO.File.ReadAllLines(path);
                for (int i = 1; i < lines.Length; i++)
                {
                    var f = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length < 10 || !inodes.Contains(f[9])) continue;
                    var local = f[1].Split(':');
                    int port = Convert.ToInt32(local[1], 16);
                    // (IPv4 in /proc is the address's bytes as a little-endian hex word)
                    string addr = local[0].Length == 8
                        ? Convert.ToInt32(local[0].Substring(6, 2), 16) + "." + Convert.ToInt32(local[0].Substring(4, 2), 16) + "."
                          + Convert.ToInt32(local[0].Substring(2, 2), 16) + "." + Convert.ToInt32(local[0].Substring(0, 2), 16)
                        : "[v6]";
                    r.Add(proto + " " + addr + ":" + port);
                }
            }
            return r;
        }
        static int I(string s) { return int.Parse(s, CultureInfo.InvariantCulture); }
        static ZoneID Zone(string s) { return (ZoneID)Enum.Parse(typeof(ZoneID), s, true); }

        // Called every sampled frame while this step is current; t = seconds since it started. Returns true when done.
        // real frame times of the scripted run (hitch statistics for the pipeline-state warm-up, PcPsoWarmup)
        static readonly List<float> frameTimes = new List<float>();
        static int frameTimesFrame = -1;

        static string FrameStats()
        {
            if (frameTimes.Count == 0)
                return "frames: none";
            var s = new List<float>(frameTimes);
            s.Sort();
            int over50 = 0, over100 = 0, over250 = 0;
            foreach (var f in s)
            {
                if (f > 0.05f) over50++;
                if (f > 0.1f) over100++;
                if (f > 0.25f) over250++;
            }
            float p99 = s[Math.Min(s.Count - 1, (int)(s.Count * 0.99f))];
            return string.Format(CultureInfo.InvariantCulture, "frames: {0}, over 50 ms {1}, over 100 ms {2}, over 250 ms {3}, 99th percentile {4:F1} ms, worst {5:F0} ms",
                s.Count, over50, over100, over250, p99 * 1000f, s[s.Count - 1] * 1000f);
        }

        // every frame of a scripted run (PcInput.Apply)
        public static void RecordFrame()
        {
            // test runs only (-pcinput): a player's own run neither keeps the frame list nor logs a line per slow frame (on a phone
            // at 30 Hz that was every frame - 2026-11-22, the emulator)
            if (!PcInput.Scripted || Time.frameCount == frameTimesFrame)
                return;
            frameTimesFrame = Time.frameCount;
            frameTimes.Add(Time.unscaledDeltaTime);
            HookFrameCounters();
            ArrowFrame();                                       // (PcTestTexts.cs: talkwords arrow)
            SeqShotsFrame();                                    // (Mega/PcTestMega.cs: seqshots)
            if (Time.unscaledTime < inputTraceUntil)
                InputTraceFrame();
            int gcs = System.GC.CollectionCount(0), bundles = BundleLoads, clips = clipConversions;
            // a hitch - over one 60 Hz frame: which frame, when,
            // where, and what the frame did - garbage collections, asset bundles opened, animation clips Unity converted from the
            // 2019 format, the background loading priority (the game raises it to High - 50 ms of load work a frame - for zone
            // changes and battle starts) and how much of the screen a fade covered (1: black - a hitch nobody sees)
            if (Time.unscaledDeltaTime > 1f / 60f && Time.frameCount > 10)
            {
                float fade = -1f;
                try { if (global::SmartPoint.Components.Fader.Instance != null) fade = global::SmartPoint.Components.Fader.fillPower; } catch (Exception) { }
                UnityEngine.Debug.Log("[PcTest] hitch " + (Time.unscaledDeltaTime * 1000f).ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms, frame " + Time.frameCount + ", t " + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
                    + ", scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ", GCs " + gcs
                    + " | in it: GC " + (gcs - lastGcs) + ", bundles " + (bundles - lastBundles) + ", clips " + (clips - lastClips)
                    + ", loading " + Application.backgroundLoadingPriority + ", fade " + fade.ToString("0.00", CultureInfo.InvariantCulture)
                    // in play: a battle, or the field with the player's input on and no story script - what a player sees as a stutter
                    // (zone changes turn input off; Fader's fill level read 1.00 in plain field play, so it does not say)
                    + ", play " + (PlayerWork.isBattling || (PlayerWork.isPlayerInputActive && !ScriptRunning) ? 1 : 0)
                    + ", zone " + PlayerWork.zoneID
                    // the frame's end on the monotonic clock (Stopwatch is CLOCK_MONOTONIC on Linux), to match perf samples
                    // recorded with -k CLOCK_MONOTONIC
                    + ", mono " + (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency).ToString("0.000000", CultureInfo.InvariantCulture));
            }
            lastGcs = gcs; lastBundles = bundles; lastClips = clips;
        }

        // per-frame counters for the hitch line: asset bundles opened (AssetManager counts them) and the animation clips Unity
        // converts on load (it logs a warning for each one - counted from the log, any thread)
        public static int BundleLoads;
        static int clipConversions { get { return System.Threading.Volatile.Read(ref clipConversionsBox[0]); } }
        static int lastGcs, lastBundles, lastClips;
        static bool countersHooked;
        static void HookFrameCounters()
        {
            if (countersHooked)
                return;
            countersHooked = true;
            Application.logMessageReceivedThreaded += (msg, stack, type) =>
            {
                if (type == LogType.Warning && msg != null && msg.StartsWith("AnimationClip '", StringComparison.Ordinal)
                    && msg.IndexOf("built by an older version of Unity", StringComparison.Ordinal) > 0)
                    System.Threading.Interlocked.Increment(ref clipConversionsBox[0]);
            };
        }
        static readonly int[] clipConversionsBox = new int[1];

        public static bool Step(Run r, float t, ref global::nn.hid.NpadButton buttons, ref int lx, ref int ly)
        {
            try
            {
                return StepCore(r, t, ref buttons, ref lx, ref ly);
            }
            catch (Exception e)
            {
                Check(false, r.op + " threw " + e.GetType().Name + ": " + e.Message);
                Log("  at " + (e.StackTrace ?? "").Replace("\n", "\n  "));
                return true;
            }
        }

        /// <summary>
        /// The steps "unionroom" and "colosseum": gives the command with which the front desk sends the player into the room.
        /// The step ends there; the script waits for the new zone with "waitzone".
        /// </summary>
        static bool StepRoom(string[] a)
        {
            var union = a[0] == "unionroom";
            var choices = union ? new[] { "local", "global" } : new[] { "single", "double", "multi" };
            // The position in the list is also the number the command wants.
            var choice = a.Length > 1 ? System.Array.IndexOf(choices, a[1]) : 0;
            if (choice < 0 || a.Length > 2)
            {
                Check(false, a[0] + ": expected " + string.Join("|", choices) + ", got '" + string.Join(" ", a, 1, a.Length - 1) + "'");
                return true;
            }

            var manager = Dpr.EvScript.EvDataManager.Instanse;
            var obstacle = RoomObstacle(manager);
            if (obstacle != null)
            {
                Check(false, a[0] + ": " + obstacle);
                return true;
            }

            Log(a[0] + ": " + choices[choice]);

            // Text from an earlier visit would turn this into a search for a group.
            if (manager.matchingPassword == null)
                manager.matchingPassword = new System.Text.StringBuilder();
            manager.matchingPassword.Length = 0;

            if (union)
                GiveCommand(manager, Dpr.EvScript.EvCmdID.NAME._UNION_PROC, choice, 0);
            else
                GiveCommand(manager, Dpr.EvScript.EvCmdID.NAME._COLOSSEUM_MAP_CHANGE_IN, 0, choice, 0);
            return true;
        }

        /// <summary>Why the player cannot be sent into a room now, or null when they can.</summary>
        static string RoomObstacle(Dpr.EvScript.EvDataManager manager)
        {
            if (manager == null)
                return "no script manager";
            if (EntityManager.activeFieldPlayer == null)
                return "no player on the field";
            if (manager.IsRunningEvent())
                return "a script is running";
            if (ZoneChanges())
                return "a change of zone is running";

            var zone = PlayerWork.zoneID;
            if (zone == ZoneID.UNION01 || zone == ZoneID.UNION02 || zone == ZoneID.UNION03)
                return "the player is in " + zone + " already";
            return null;
        }

        /// <summary>Whether the player is on the way from one zone to another.</summary>
        static bool ZoneChanges()
        {
            return PlayerWork.transitionZoneID != ZoneID.UNKNOWN;
        }

        /// <summary>Runs one script command with these numbers, and leaves the manager's own arguments as they were.</summary>
        static void GiveCommand(Dpr.EvScript.EvDataManager manager, Dpr.EvScript.EvCmdID.NAME command, params int[] numbers)
        {
            // The first place stands for the command itself and is not read.
            var arguments = new EvData.Aregment[numbers.Length + 1];
            for (var i = 0; i < arguments.Length; i++)
            {
                // Scripts keep their numbers as floats.
                float number = i == 0 ? 0 : numbers[i - 1];
                arguments[i] = new EvData.Aregment
                {
                    argType = EvData.ArgType.Float,
                    data = System.BitConverter.SingleToInt32Bits(number),
                };
            }

            var before = manager._evArg;
            manager._evArg = arguments;
            try
            {
                manager.Lumi_RunEvCmd((int)command);
            }
            finally
            {
                manager._evArg = before;
            }
        }

        static bool StepCore(Run r, float t, ref global::nn.hid.NpadButton buttons, ref int lx, ref int ly)
        {
            var a = r.t;
            if (MegaStep(r.op, a, t, ref buttons, out bool megaDone))     // the Mega Evolution tests' commands (Mega/PcTestMega.cs)
                return megaDone;
            if (r.op == "fusion")                                         // fused Pokemon (PcTestFusion.cs)
                return FusionStep(a);
            if (r.op == "teratype")                                       // a Pokemon's own Tera type (PcTestTera.cs)
                return TeraTypeStep(a);
            if (r.op == "spots")
                return SpotsStep(a);
            if (r.op == "mpteam")                                         // team battles (PcTestTeam.cs)
                return TeamStep(r, a, t, ref buttons);
            if (r.op == "wild")                                           // visible wild Pokemon in a session (PcTestWild.cs)
                return WildStep(a, t);
            if (r.op == "signs") return SignsStep(a);                       // (PcTestSigns.cs)
            if (r.op == "wildtera")                                       // wild Tera Pokemon (PcTestTeraWild.cs)
                return WildTeraStep(a, t);
            if (r.op == "alpha")                                          // Alpha Pokemon (PcTestAlpha.cs)
                return AlphaStep(a, t, ref buttons);
            if (r.op == "shiny")                                          // the shiny odds, counted (PcTestShiny.cs)
                return ShinyStep(a);
            if (r.op == "raid")                                           // raids (PcTestRaid.cs)
                return RaidStep(a, t, ref buttons);
            switch (r.op)
            {
                case "ff":
                    PcGameSpeed.ScriptSet(I(a[1]));
                    return true;
                case "clipblobs":
                {
                    // clipblobs <bundle folder> <output folder> [max bundles]: Unity's own load-time conversion of our 2019-format clips,
                    // byte for byte (to convert the animation clips once at prepare time): every bundle under the folder is opened directly, each AnimationClip's muscle-clip blob read
                    // through the private AnimationClip.GetBlobData (reflection; development only) and written to
                    // <out>/<bundle path with / as __>__<clip>.blob, with index.tsv: bundle, clip, size, hash, blob version
                    ClipBlobs(a[1], a[2], a.Length > 3 ? I(a[3]) : int.MaxValue);
                    return true;
                }
                case "dooropen":
                {
                    // dooropen <zone>: the doors here into that zone enabled, as the story's _DOOR_ENABLE_SET would
                    // (Oreburgh's gym stays closed until Roark is met in the mine - the test saves are earlier than that)
                    var zone = Zone(a[1]);
                    int n = 0;
                    foreach (var d in Doors())
                        if (d.zone == zone && d.entity != null) { d.entity.doorEnable = true; n++; }
                    Check(n > 0, "dooropen " + a[1] + ": " + n + " door(s)");
                    return true;
                }
                case "weather":
                {
                    // the field weather and its effect (Route 217 showed fog but no falling snow, 2026-11-21): is it playing, where,
                    // how many particles alive, which renderers and materials
                    var fm = FieldManager.Instance;
                    var eff = fm != null ? fm.Pc_WeatherEffect : null;
                    var go = eff != null ? eff.gameObject : null;
                    var sb = new System.Text.StringBuilder("weather " + PlayerWork.FieldWeather + " (field manager: " + (fm != null ? fm.Pc_NowWeather.ToString() : "none") + ")");
                    if (go == null)
                        sb.Append(" | no weather effect");
                    else
                    {
                        sb.Append(" | effect " + go.name + " active " + go.activeInHierarchy + " at " + go.transform.position + " layer " + LayerMask.LayerToName(go.layer));
                        if (Camera.main != null)
                            sb.Append(" | camera " + Camera.main.transform.position + " mask has layer " + ((Camera.main.cullingMask & (1 << go.layer)) != 0));
                        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            var rend = ps.GetComponent<ParticleSystemRenderer>();
                            // where the live particles are for the camera that draws the field: in view (viewport 0..1, in front
                            // of the near plane, before the far plane) or not, their size, and the system's simulation space
                            var cam = Camera.main;
                            if (cam != null && ps.particleCount > 0)
                            {
                                var parts = new ParticleSystem.Particle[ps.particleCount];
                                int n = ps.GetParticles(parts), inView = 0, behind = 0, tooNear = 0;
                                var main = ps.main;
                                bool local = main.simulationSpace == ParticleSystemSimulationSpace.Local;
                                string sample = "";
                                for (int q = 0; q < n; q++)
                                {
                                    Vector3 w = local ? ps.transform.TransformPoint(parts[q].position) : parts[q].position;
                                    Vector3 v = cam.WorldToViewportPoint(w);
                                    if (v.z <= 0f) behind++;
                                    else if (v.z < cam.nearClipPlane) tooNear++;
                                    else if (v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f && v.z <= cam.farClipPlane) inView++;
                                    if (q < 3) sample += " " + v.ToString("F2");
                                }
                                sb.Append(" | " + ps.name + " particles: " + n + " in view " + inView + ", behind the camera " + behind + ", nearer than the near plane "
                                    + tooNear + " (near " + cam.nearClipPlane + ", far " + cam.farClipPlane + ", camera " + cam.name + "), space " + main.simulationSpace
                                    + ", size ~" + (n > 0 ? parts[0].GetCurrentSize(ps).ToString("F2") : "-") + ", sample viewport" + sample
                                    + ", renderer bounds " + (rend != null ? rend.bounds.ToString() : "-") + " visible " + (rend != null && rend.isVisible));
                            }
                            sb.Append(" | " + ps.name + ": playing " + ps.isPlaying + ", alive " + ps.particleCount + ", emitting " + ps.isEmitting
                                + ", renderer " + (rend == null ? "none" : rend.enabled + " " + rend.renderMode + " mat " + (rend.sharedMaterial == null ? "null" : rend.sharedMaterial.name + "/" + rend.sharedMaterial.shader.name + (rend.sharedMaterial.shader.isSupported ? "" : " (UNSUPPORTED)"))));
                        }
                    }
                    Log(sb.ToString());
                    return true;
                }
                case "where":
                {
                    CamAxes(out Vector3 cr, out Vector3 cu);
                    Log(State() + " | cam right " + cr + " up " + cu + (Camera.main == null ? " (no camera)" : ""));
                    return true;
                }
                case "finite":
                    // (done when the picture has come back: a `quit` after it must not miss the result)
                    if (!r.started) { r.started = true; finiteWaits = true; FiniteCheck(); }
                    if (!finiteWaits) return true;
                    if (t < 30f) return false;
                    finiteWaits = false; finiteAsked++;             // (an answer after this counts for nothing)
                    Check(false, "finite: no answer from the graphics card in 30 s");
                    return true;
                case "upright":
                    return Upright(t);
                case "doors":
                    LogDoors();
                    return true;
                case "map":
                    LogMap(a.Length > 1 ? I(a[1]) : 12);
                    return true;
                case "waitidle":
                    return Wait(Idle, t, r.timeout, "waitidle");
                case "save":
                    // the game's own autosave (PlayerWork.AutoSave, main + backup) at the player's current position; a story step
                    // that ends mid-zone keeps its progress for the next test (the field autosaves only on zone changes)
                    if (!r.started)
                    {
                        if (!Idle)
                            return Wait(false, t, r.timeout, "save: player not idle");
                        r.started = true;
                        PlayerWork.SetPlayerPosData(Player);
                        PlayerWork.AutoSave(true, true);
                        return a.Length > 2 && a[2] == "start";         // save <seconds> start: the script goes on while it is written
                    }
                    if (PlayerWork.IsAutoSaveSystemBusy() || PlayerWork.IsSaveSystemBusy())
                        return Wait(false, t, r.timeout, "save");
                    Check(true, "save");
                    return true;
                case "saving":
                    // saving yes|no: the save system is (not) writing or trying to; saving line yes|no: the line that says why is shown
                    // saving import <file>: what "Import save" does, in this window; saving again: an autosave; saving queue: a save, whether one is being written or not
                    if (a[1] == "import") { string bad = PcSaveFiles.Import(PcMods.Game, a[2]); Check(bad == null, "saving import: " + (bad ?? "done")); }
                    else if (a[1] == "again") { PlayerWork.SetPlayerPosData(Player); PlayerWork.AutoSave(true, true); }
                    // (the game's autosave drops one while another runs; a report or a trade asks here, and that save waits its turn)
                    else if (a[1] == "queue") { PlayerWork.SetPlayerPosData(Player); PlayerWork.SaveAsync(true, true); }
                    else if (a[1] == "line") Check(PcSaveNotice.Shown == (a[2] == "yes"), "saving line " + a[2]);
                    else Check((PlayerWork.IsAutoSaveSystemBusy() || PlayerWork.IsSaveSystemBusy()) == (a[1] == "yes"), "saving " + a[1]);
                    return true;
                case "advance":
                    // tap A (0.1 s down, 0.1 s up) while a script / message holds the player, until the field is idle again;
                    // a software keyboard on the way takes what `swkbd` queued
                    if (Idle && t > 0.5f)
                    {
                        Log("advance: idle after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s | " + State());
                        return true;
                    }
                    // (a battle the world started on its way - a story trigger, a trainer who saw the player - is fought through:
                    // at least 240 s while one runs; giving up mid-battle left the next warp to corrupt it)
                    // (also while a story script runs: Barry's Oreburgh scene - his battle and what follows - outlasted 126 s)
                    if (t >= (PlayerWork.isBattling || ScriptRunning ? Mathf.Max(r.timeout, 240f) : r.timeout))
                    {
                        Check(false, "advance timed out after " + t.ToString("0", CultureInfo.InvariantCulture) + " s");
                        return true;
                    }
                    if (t % 0.2f < 0.1f)
                    {
                        // a tips window (the Hidden Moves tips in Pastoria's house, ev_d14r0101_mount_tips) closes only with B;
                        // A alone held the player in it through the rest of the profile tour (2026-11-21)
                        var ui = global::Dpr.UI.UIManager.Instance;
                        bool tips = ui != null && ui.GetCurrentUIWindow<global::Dpr.UI.UIWindow>() is global::Dpr.UI.AdventureTipsWindow;
                        // a battle's "choose a Pokemon" with a fainted one highlighted: Down to the next (A on it repeated "can't battle"
                        // for ever - Luminescent's Route 207, 2026-11-22)
                        var party = ui != null ? ui.GetCurrentUIWindow<global::Dpr.UI.UIWindow>() as global::Dpr.UI.PokemonWindow : null;
                        bool fainted = PlayerWork.isBattling && party != null && party.Pc_SelectedCannotBattle();
                        buttons |= tips ? global::nn.hid.NpadButton.B : fainted ? global::nn.hid.NpadButton.Down : global::nn.hid.NpadButton.A;
                    }
                    return false;
                case "waitzone":
                    return Wait(PlayerWork.zoneID == Zone(a[1]) && Idle, t, r.timeout, "waitzone " + a[1]);
                case "waitbattle":
                    return Wait(PlayerWork.isBattling, t, r.timeout, "waitbattle");
                case "waitfield":
                    return Wait(!PlayerWork.isBattling && Idle, t, r.timeout, "waitfield");
                case "tp":
                    if (Player == null) { Check(false, "tp: no player"); return true; }
                    Player.gridPositionDirect = new Vector2Int(I(a[1]), I(a[2]));
                    Log("tp -> " + State());
                    return true;
                case "warp":
                    if (PlayerWork.isBattling)
                    {
                        // (a zone change in a battle leaves the game stuck: no warp, FAIL)
                        Check(false, "warp " + a[1] + ": a battle is running | " + State());
                        return true;
                    }
                    PlayerWork.SetTransitionZone(Zone(a[1]), a.Length > 2 ? I(a[2]) : 0);
                    Log("warp -> " + a[1]);
                    return true;
                case "setflag":
                    PlayerWork.SetBool((global::Dpr.EvScript.EvWork.FLAG_INDEX)I(a[1]), I(a[2]) != 0);
                    return true;
                case "setsys":
                    PlayerWork.SetSytemFlag((global::Dpr.EvScript.EvWork.SYSFLAG_INDEX)I(a[1]), I(a[2]) != 0);
                    return true;
                case "setwork":
                    PlayerWork.SetInt((global::Dpr.EvScript.EvWork.WORK_INDEX)I(a[1]), I(a[2]));
                    return true;
                case "givepoke":
                {
                    var pp = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[1]), (ushort)I(a[2]), (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    if (a.Length > 3)
                        pp.ChangeFormNo((ushort)I(a[3]));
                    // givepoke <species> <level> [form] [m|f]: the sex (the National Dex tests check the female prefabs too); the game's own ChangeSex, a species
                    // of one sex keeps it
                    if (a.Length > 4)
                        pp.ChangeSex(a[4] == "f" ? global::Pml.Sex.FEMALE : global::Pml.Sex.MALE);
                    // givepoke ... <m|f> shiny (2026-11-28, the shiny icon test)
                    if (a.Length > 5 && a[5] == "shiny")
                        pp.SetRare();
                    // the player as its original trainer, as the game's own EvCmdAddPokemon records it (else it counts as traded:
                    // a high level one disobeys without badges - a trainer battle with it never ended)
                    global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(pp, PlayerWork.playerStatus, PlayerWork.zoneID);
                    bool ok = PlayerWork.playerParty.AddMember(pp);
                    if (ok)
                        global::ZukanWork.SetPoke(pp, global::DPData.GET_STATUS.GET);   // (as EvCmdAddPokemon: the Pokedex records it)
                    // (an illegal species - one the data has not enabled - comes out as an egg with 1 max HP: shown, and a FAIL)
                    bool egg = pp.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                    Check(ok && !egg, "givepoke " + a[1] + " lv " + a[2] + (a.Length > 3 ? " form " + a[3] : "") + (a.Length > 4 ? " sex " + pp.GetSex() : "") + " (hp " + pp.GetHp() + "/" + pp.GetMaxHp() + ", level " + pp.GetLevel() + (egg ? ", an ILLEGAL egg: the species is not enabled in this game's data" : "") + ")");
                    return true;
                }
                case "givebox":
                {
                    // givebox <species> <level> <pos 0..29>: into that place of the first box
                    var pp = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[1]), (ushort)I(a[2]), (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(pp, PlayerWork.playerStatus, PlayerWork.zoneID);
                    global::Dpr.Box.BoxPokemonWork.UpdatePokemon(pp, 0, I(a[3]));
                    Check(global::Dpr.Box.BoxPokemonWork.GetPokemon(0, I(a[3]))?.GetMonsNo() == pp.GetMonsNo(), "givebox " + a[1]);
                    return true;
                }
                case "trainerbattle":
                {
                    // the script command's trainer battle (EvDataManager.BattleTrainer) from the field: <TrainerID> [<TrainerID> for a double]
                    if (!Idle)
                        return Wait(false, t, 30f, "trainerbattle: player not idle");
                    // (a last argument @<ZoneID>: only there - else FAIL and no battle, e.g. a gym the walk did not get into)
                    // (an argument seq=<encseq>: the intro preloaded first, as the League rooms' scripts do with _BTL_ENCSEQ_LOAD "league01")
                    // (an argument partner=<TrainerID>: a tag battle with that partner, as _TRAINER_MULTI_BTL_SET; needs two enemies)
                    string seq = null, partner = null;
                    foreach (var x in a) if (x.StartsWith("seq=")) seq = x.Substring(4); else if (x.StartsWith("partner=")) partner = x.Substring(8);
                    a = Array.FindAll(a, x => !x.StartsWith("seq=") && !x.StartsWith("partner="));
                    int nArgs = a.Length;
                    if (a[nArgs - 1].StartsWith("@"))
                    {
                        nArgs--;
                        if (PlayerWork.zoneID != Zone(a[nArgs].Substring(1)))
                        {
                            Check(false, "trainerbattle " + a[1] + ": not in " + a[nArgs].Substring(1) + " | " + State());
                            return true;
                        }
                    }
                    var e1 = (global::Dpr.Trainer.TrainerID)Enum.Parse(typeof(global::Dpr.Trainer.TrainerID), a[1], true);
                    var e2 = nArgs > 2 ? (global::Dpr.Trainer.TrainerID)Enum.Parse(typeof(global::Dpr.Trainer.TrainerID), a[2], true) : global::Dpr.Trainer.TrainerID.NONE;
                    var ep = partner != null ? (global::Dpr.Trainer.TrainerID)Enum.Parse(typeof(global::Dpr.Trainer.TrainerID), partner, true) : global::Dpr.Trainer.TrainerID.NONE;
                    if (seq != null) FieldManager.Instance.PreLoadEncEffect(seq);
                    if (ep == global::Dpr.Trainer.TrainerID.NONE)
                        global::Dpr.EvScript.EvDataManager.Instanse.Pc_TestTrainerBattle(e1, e2);
                    else
                    {
                        // (the edit layer's Pc_TestTrainerBattle takes the partner as a third argument; asked by reflection, so the
                        // game side still compiles against a game assembly whose test hook has two)
                        var m = typeof(global::Dpr.EvScript.EvDataManager).GetMethod("Pc_TestTrainerBattle",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                            null, new[] { typeof(global::Dpr.Trainer.TrainerID), typeof(global::Dpr.Trainer.TrainerID), typeof(global::Dpr.Trainer.TrainerID) }, null);
                        if (m == null) { Check(false, "trainerbattle partner=: this game assembly's test hook takes no partner"); return true; }
                        m.Invoke(global::Dpr.EvScript.EvDataManager.Instanse, new object[] { e1, e2, ep });
                    }
                    Log("trainerbattle " + e1 + (nArgs > 2 ? " + " + e2 : "") + (partner != null ? " with partner " + ep : "") + (seq != null ? " (intro " + seq + ")" : ""));
                    return true;
                }
                case "wildbattle":
                    // the script command's own call (EvDataManager.EvCmdWildBattleSet): a wild battle starts from the field
                    if (!Idle)
                        return Wait(false, t, 30f, "wildbattle: player not idle");
                    // A species the data marks invalid (valid_flag 0, e.g. left out by a --natdex-species import) still
                    // loads into the battle, but its client never picks an action and the battle ends after the first
                    // turn's request: say so here rather than fail later on unrelated probes.
                    if (!global::Pml.Personal.PersonalSystem.CheckPokeExist((global::Pml.MonsNo)I(a[1]), 0))
                    {
                        Check(false, "wildbattle: species " + a[1] + " is not valid in this data (valid_flag 0)");
                        return true;
                    }
                    FieldManager.Instance.EventWildBattle((global::Pml.MonsNo)I(a[1]), I(a[2]), false, true);
                    Log("wildbattle " + a[1] + " lv " + a[2]);
                    return true;
                case "cutoutfade":
                    // EncEffectSequenceController's FadeOut command with fademode Cutout
                    if (FieldManager.Instance == null) { Check(false, "cutoutfade: no field"); return true; }
                    global::SmartPoint.Components.Fader.fadeMode = global::SmartPoint.Components.Fader.FadeMode.Cutout;
                    FieldManager.Instance.SetCutOutFade(I(a[1]));
                    global::SmartPoint.Components.Fader.FadeOut(F(a[2]));
                    Log("cutoutfade " + a[1] + " over " + a[2] + " s");
                    return true;
                case "poketchapp":
                {
                    var app = (global::DPData.POKETCH_APPID)I(a[1]);
                    global::FlagWork.SetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_POKETCH_GET, true);
                    FieldPoketch.SetAvailablePoketchApp(app);
                    if (a.Length > 2 && !poketchFilled)
                    {
                        AzukariyaWork.Set(0, new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[2]), 10, (ulong)UnityEngine.Random.Range(1, int.MaxValue)));
                        AzukariyaWork.SetExistEgg();
                        poketchFilled = true;
                    }
                    var window = FieldPoketch.CreatePoketchWindow();
                    var list = typeof(global::Dpr.UI.PoketchWindow).GetField("_poketchAppList", System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic)?.GetValue(window) as System.Collections.Generic.List<global::Dpr.UI.PoketchAppBase>;
                    if (list == null || list.Count == 0)
                        return Wait(false, t, 30f, "poketchapp: Poketch window not ready");
                    int index = list.FindIndex(x => x != null && x.AppID == app);
                    if (index < 0) { Check(false, "poketchapp: no app " + app); return true; }
                    var data = PlayerWork.PoketchData;
                    data.get_flag = true;
                    data.app_index = (sbyte)index;
                    PlayerWork.PoketchData = data;
                    FieldPoketch.OnPushedAppearButton();
                    Log("poketchapp " + app + " (index " + index + "), open " + PlayerWork.PoketchOpen);
                    return true;
                }
                case "nowloading":
                    // nowloading on|boot|off: the game's "Now loading" screen as its loads show it (on: no background, as every
                    // load but the start-up's; boot: with the background, as at start-up) - a game mod's pictures: PcMods.ApplyPlayerUi
                    if (a.Length > 1 && a[1] == "off") global::Dpr.UI.UIManager.Instance.NowLoadingClose();
                    else global::Dpr.UI.UIManager.Instance.NowLoadingOpen(0f, 16390, a.Length > 1 && a[1] == "boot");
                    Log("nowloading " + (a.Length > 1 ? a[1] : "on"));
                    return true;
                case "menulang":
                    // menulang <MsgLangId>: the start menu's words in that language from its next redraw (PcStartMenuWords)
                    PcStartMenuWords.TestLang = I(a[1]);
                    Log("menulang " + a[1]);
                    return true;
                case "menutexts":
                    // menutexts: every option's name on the start menu's Options page in the language of the moment, set in as there: none cut off
                    MenuTexts();
                    return true;
                case "bank":
                {
                    // bank <name>: unload and load a Wwise bank again, logging the result (which copy loads: PcMods' layers)
                    var unloaded = AkSoundEngine.UnloadBank(a[1], System.IntPtr.Zero);
                    var loaded = AkSoundEngine.LoadBank(a[1], out uint bankId);
                    Log("bank " + a[1] + ": unload " + unloaded + ", load " + loaded);
                    return true;
                }
                case "scenedump":
                    // scenedump <name>: the field's drawn objects to <shot folder>/<name>.tsv (PcSceneDump; the map survey)
                    Log("scenedump: " + PcSceneDump.Write(a.Length > 1 ? a[1] : "scene"));
                    return true;
                case "fieldtrace":
                    // fieldtrace <seconds>: the field characters, and the frames each turned on the spot by clip (PcFieldTrace)
                    PcFieldTrace.Begin(F(a[1]));
                    return true;
                case "bonetrace":
                    // bonetrace <bone name part> <seconds>: per-frame rotation steps of the battle characters' bones (PcBoneTrace)
                    PcBoneTrace.Begin(a[1], F(a[2]));
                    return true;
                case "evstate":
                    Log("evstate: " + (Dpr.EvScript.EvDataManager.Instanse != null ? Dpr.EvScript.EvDataManager.Instanse.Pc_ScriptState() : "no EvDataManager"));
                    return true;
                case "uitree":
                {
                    string filter = a.Length > 1 ? a[1] : null;
                    var lines = new List<string>();
                    var corners = new Vector3[4];
                    foreach (var g in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Graphic>(FindObjectsInactive.Exclude))
                    {
                        if (!g.enabled || g.canvas == null) continue;
                        var root = g.canvas.rootCanvas;
                        if (root.renderMode == RenderMode.WorldSpace) continue;
                        var rt = g.rectTransform;
                        string path = rt.name;
                        for (var p = rt.parent; p != null && p != root.transform.parent; p = p.parent) path = p.name + "/" + path;
                        if (filter != null && path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        rt.GetWorldCorners(corners);
                        Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                        Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]), hi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                        string tex = g is UnityEngine.UI.RawImage ri && ri.texture != null ? "tex " + ri.texture.name + " " + ri.texture.width + "x" + ri.texture.height
                            : g is UnityEngine.UI.Image im && im.sprite != null ? "sprite " + im.sprite.name : "";
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} | px {1:F0},{2:F0}-{3:F0},{4:F0} | anchors {5:F2},{6:F2}-{7:F2},{8:F2} size {9:F0}x{10:F0} | {11} {12} a{13:F2}",
                            path, lo.x, lo.y, hi.x, hi.y, rt.anchorMin.x, rt.anchorMin.y, rt.anchorMax.x, rt.anchorMax.y, rt.rect.width, rt.rect.height,
                            g.GetType().Name, tex, g.color.a));
                    }
                    lines.Sort(StringComparer.Ordinal);
                    Log("uitree: " + lines.Count + " graphics (screen " + Screen.width + "x" + Screen.height + ", UI area " + PcSafeArea.UiRect + ")\n  " + string.Join("\n  ", lines));
                    return true;
                }
                case "renderers":
                {
                    int minQueue = a.Length > 1 ? I(a[1]) : 0;
                    var lines = new List<string>();
                    foreach (var rend in UnityEngine.Object.FindObjectsByType<Renderer>())
                    {
                        if (rend == null || !rend.enabled || !rend.isVisible || !rend.gameObject.activeInHierarchy)
                            continue;
                        var m = rend.sharedMaterial;
                        int q = m != null ? m.renderQueue : -1;
                        if (q < minQueue)
                            continue;
                        var size = rend.bounds.size;
                        lines.Add("'" + rend.name + "' layer " + rend.gameObject.layer + " (" + LayerMask.LayerToName(rend.gameObject.layer) + ") "
                            + rend.GetType().Name + " shader " + (m != null && m.shader != null ? m.shader.name : "-") + " queue " + q
                            + " size " + size.x.ToString("F1") + "x" + size.y.ToString("F1") + "x" + size.z.ToString("F1"));
                    }
                    lines.Sort();
                    Log("renderers: " + lines.Count + " visible (queue >= " + minQueue + ")");
                    foreach (var l in lines)
                        Log("  " + l);
                    return true;
                }
                case "particles":
                {
                    // particles: every playing particle system - its path, live particles, material, shader, main texture,
                    // blend keywords and start size (2026-11-28: white dots in Twinleaf the original does not show)
                    var lines = new List<string>();
                    foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>())
                    {
                        if (ps == null || !ps.gameObject.activeInHierarchy)
                            continue;
                        var pr = ps.GetComponent<ParticleSystemRenderer>();
                        var m = pr != null ? pr.sharedMaterial : null;
                        string path = "";
                        for (var x = ps.transform; x != null; x = x.parent) path = "/" + x.name + path;
                        var tex = m != null && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                        lines.Add(path + " | alive " + ps.particleCount + (ps.isPlaying ? " playing" : "") + " | mat " + (m != null ? m.name : "-")
                            + " | shader " + (m != null && m.shader != null ? m.shader.name + (m.shader.isSupported ? "" : " (UNSUPPORTED)") : "-")
                            + " | tex " + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : (m != null && m.HasProperty("_MainTex") ? "NONE" : "-"))
                            + " | kw " + (m != null ? string.Join(",", m.shaderKeywords) : "") + " | queue " + (m != null ? m.renderQueue : -1)
                            + " | size " + ps.main.startSize.constant.ToString("F2") + " | mode " + (pr != null ? pr.renderMode.ToString() : "-")
                            + " | layer " + ps.gameObject.layer);
                    }
                    lines.Sort();
                    Log("particles: " + lines.Count + " systems");
                    foreach (var l in lines)
                        Log("  " + l);
                    return true;
                }
                case "testmenu":
                {
                    // a no-cancel menu as the game opens it: ContextMenuWindow like Demo_Hakase's rival-name choice (useCancel false,
                    // no loop), ContextMenuScrolledWindow like EvCmdOpenSpecialWinLabel, here with useCancel false too
                    string kind = a.Length > 1 ? a[1].ToLowerInvariant() : "";
                    var ui = global::Dpr.UI.UIManager.Instance;
                    var items = new global::Dpr.UI.ContextMenuItem.Param[5];
                    for (int i = 0; i < items.Length; i++)
                        items[i] = new global::Dpr.UI.ContextMenuItem.Param { text = "Test " + (i + 1), messageIndex = i };
                    if (kind == "ctx")
                    {
                        var window = ui.CreateUIWindow<global::Dpr.UI.ContextMenuWindow>(UIWindowID.CONTEXTMENU);
                        window.onClicked = item => { Log("testmenu: picked " + item.param.text); return true; };
                        window.Open(new global::Dpr.UI.ContextMenuWindow.Param
                        {
                            itemParams = items, position = PcSafeArea.UiPoint(new Vector2(160f, 300f)), minItemWidth = 122f,
                            useCancel = false, useLoopAndRepeat = false,
                        });
                    }
                    else if (kind == "scroll")
                    {
                        var window = ui.CreateUIWindow<global::Dpr.UI.ContextMenuScrolledWindow>(UIWindowID.CONTEXTMENU_SCROLL);
                        window.onClicked = item => { Log("testmenu: picked " + item.param.text); return true; };
                        window.Open(new global::Dpr.UI.ContextMenuScrolledWindow.Param { itemParams = items, useCancel = false });
                    }
                    else
                    {
                        Log("testmenu: unknown menu '" + kind + "' (ctx, scroll)");
                        return true;
                    }
                    Log("testmenu: " + kind + " (no cancel)");
                    return true;
                }
                case "pointat":
                {
                    // pointat ctx|party|xmenu <n>: the scripted mouse onto that item's centre (PcMouseUi, as a "mouse x y" step)
                    string what = a.Length > 2 ? a[1].ToLowerInvariant() : "";
                    string words = what == "text" ? string.Join(" ", a, 2, a.Length - 2) : null;
                    int n = a.Length > 2 && words == null ? I(a[2]) : -1;
                    Component item = null;
                    if (words != null)
                    {
                        // pointat text <words...>: the visible TMP / UI text containing them (case-insensitive), the shortest
                        // such text (a row's label, not a paragraph quoting it)
                        int best = int.MaxValue;
                        foreach (var shown in UnityEngine.Object.FindObjectsByType<global::TMPro.TMP_Text>())
                            if (shown.isActiveAndEnabled && shown.text != null && shown.text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0 && shown.text.Length < best)
                            { item = shown; best = shown.text.Length; }
                        foreach (var shown in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>())
                            if (shown.isActiveAndEnabled && shown.text != null && shown.text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0 && shown.text.Length < best)
                            { item = shown; best = shown.text.Length; }
                        what = "text \"" + words + "\"";
                    }
                    else if (what == "ctx")
                    {
                        // ContextMenuWindow: its own list (ContextMenuItem.Setup leaves `index` 0 there); the scrolled one numbers
                        // its items (SetIndex)
                        var plain = OpenContextMenu();
                        if (plain != null)
                        {
                            if (Private(plain, "_items") is List<global::Dpr.UI.ContextMenuItem> list && n >= 0 && n < list.Count)
                                item = list[n];
                        }
                        else
                            foreach (var c in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.ContextMenuItem>())
                                if (c.isActiveAndEnabled && c.index == n)
                                    item = c;
                    }
                    else if (what == "party")
                    {
                        var party = OpenParty();
                        if (party != null && n >= 0 && n < party.items.Count)
                            item = party.items[n];
                    }
                    else if (what == "xmenu")
                    {
                        var list = XMenuItems(OpenXMenu());
                        if (list != null && n >= 0 && n < list.Count)
                            item = list[n];
                    }
                    if (item == null || !(item.transform is RectTransform rect))
                    {
                        Check(false, "pointat " + what + " " + n + ": no such item open");
                        return true;
                    }
                    Camera cam = null;
                    var canvas = item.GetComponentInParent<Canvas>();
                    if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                        cam = canvas.rootCanvas.worldCamera;
                    Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.center));
                    PcMouseUi.ScriptMove(p.x, Screen.height - 1 - p.y);     // (ScriptMove: from the top left, as script steps)
                    Log("pointat " + what + " " + n + ": " + Mathf.RoundToInt(p.x) + "," + Mathf.RoundToInt(Screen.height - 1 - p.y));
                    return true;
                }
                case "xmenu":
                {
                    // xmenu select <n|quit>: cheat, the X menu's own SetSelectIndex (during a swap the pointer does not select)
                    var xmenu = OpenXMenu();
                    var list = XMenuItems(xmenu);
                    if (list == null || a.Length < 3 || a[1] != "select")
                    {
                        Check(false, "xmenu " + string.Join(" ", a, 1, a.Length - 1) + ": no X menu open, or not 'select <n|quit|type>'");
                        return true;
                    }
                    int n = list.FindIndex(it => it.name.Equals("Pc" + a[2], StringComparison.OrdinalIgnoreCase));      // (quit, multiplayer, music)
                    if (n < 0) n = int.TryParse(a[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) ? k
                        : list.FindIndex(it => it.itemType.ToString().Equals(a[2], StringComparison.OrdinalIgnoreCase));
                    var set = typeof(global::Dpr.UI.XMenuTop).GetMethod("SetSelectIndex", System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new[] { typeof(int), typeof(bool) }, null);
                    if (n < 0 || n >= list.Count || set == null)
                    {
                        Check(false, "xmenu select " + a[2] + ": no such item (" + list.Count + " items)");
                        return true;
                    }
                    set.Invoke(xmenu, new object[] { n, false });
                    Log("xmenu select " + n + " (" + list[n].name + ")");
                    return true;
                }
                case "openwindow":
                {
                    string which = a.Length > 1 ? a[1].ToLowerInvariant() : "";
                    var ui = global::Dpr.UI.UIManager.Instance;
                    if (which == "box")
                        ui.CreateUIWindow<global::Dpr.UI.BoxWindow>(UIWindowID.BOX).Open(global::Dpr.UI.UIWindow.WINDOWID_FIELD, true);
                    else if (which == "zukan")
                        ui.CreateUIWindow<global::Dpr.UI.UIZukan>(UIWindowID.ZUKAN).Open(global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    else if (which == "townmap")
                        ui.CreateUIWindow<global::Dpr.UI.TownmapWindow>(UIWindowID.MAP).Open(
                            new global::Dpr.UI.TownmapWindow.Param { type = global::Dpr.UI.Townmap.TownmapType.Default }, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    else if (which == "shop")
                    {
                        // a Poke Mart's shop (the Friendly type) of the current zone, no badges
                        var shop = ui.CreateUIWindow<global::Dpr.UI.ShopBuy>(UIWindowID.SHOP_BUY);
                        shop.Open(new global::Dpr.UI.ShopBuy.Param
                        {
                            shopType = global::Dpr.UI.ShopBase.ShopType.Friendly,
                            friendlyParam = new global::Dpr.UI.ShopBuy.Param.FriendlyParam { zoneId = PlayerWork.zoneID, badgeNum = 0 },
                        });
                    }
                    else if (which == "sell")           // the sell window of a Poke Mart
                        ui.CreateUIWindow<global::Dpr.UI.UISellItem>(UIWindowID.SELL_ITEM).Open();
                    else if (which == "boutique")       // the Boutique's sale list (Veilstone; EvCmdOpenBoutiqueShopBuy)
                        ui.CreateUIWindow<global::Dpr.UI.ShopBoutiqueBuy>(UIWindowID.SHOP_BOUTIQUE_BUY).Open();
                    else if (which == "wardrobe")       // the outfits owned (EvCmdOpenBoutiqueShopChange)
                        ui.CreateUIWindow<global::Dpr.UI.ShopBoutiqueChange>(UIWindowID.SHOP_BOUTIQUE_CHANGE).Open();
                    else if (which == "viewer")         // the Pokedex model viewer of a party member
                    {
                        ui.CreateUIWindow<global::Dpr.UI.ZukanMovingWindow>(UIWindowID.ZUKAN_MOVING).Open(
                            new global::Dpr.UI.ZukanMovingWindow.Param { pokemonParam = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)) },
                            global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    }
                    else if (which == "habitat")        // the Pokedex habitat page of a species [form] (as UIZukan.ShowHabitatWindow)
                    {
                        var shown = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[2]), 5, 0);
                        if (a.Length > 3) shown.ChangeFormNo((ushort)I(a[3]), null);
                        ui.CreateUIWindow<global::Dpr.UI.ZukanHabitatWindow>(UIWindowID.ZUKAN_HABITAT).Open(
                            new global::Dpr.UI.ZukanHabitatWindow.Param { pokemonParam = shown }, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    }
                    else if (which == "compare")        // the Pokedex size comparison of a species the save has
                    {
                        var info = new global::Dpr.UI.ZukanInfo((global::Pml.MonsNo)I(a[2]), false);
                        ui.CreateUIWindow<global::Dpr.UI.ZukanCompareWindow>(UIWindowID.ZUKAN_COMPARE).Open(new global::Dpr.UI.ZukanCompareWindow.Param
                        {
                            CurrentZukanInfo = info,
                            SelectableZukanInfoList = new List<global::Dpr.UI.ZukanInfo> { info },
                        }, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    }
                    else
                    {
                        Log("openwindow: unknown window '" + which + "' (box, zukan, townmap, shop, boutique, wardrobe, viewer, habitat, compare)");
                        return true;
                    }
                    Log("openwindow: " + which);
                    return true;
                }
                case "closing":
                    return ClosingStep(a, t);       // (PcTestClosing.cs)
                case "setui":
                    return SetuiStep(a, t);         // (PcTestSettings.cs)
                case "lively":
                    return LivelyStep(a, t);        // (PcTestLively.cs)
                case "takes":
                    return TakesStep(a);            // (PcTestTakes.cs)
                case "music":
                    return MusicStep(a, t);
                case "daytime":
                    return DaytimeStep(a, t);       // (PcTestDaylight.cs)
                case "ficklebeam":
                    FickleBeamForce = a.Length > 1 && a[1] == "double" ? 1 : a.Length > 1 && a[1] == "single" ? 0 : -1;
                    Log("ficklebeam " + (FickleBeamForce < 0 ? "random" : FickleBeamForce == 1 ? "always double" : "never double"));
                    return true;
                case "randomencounters":
                    RandomEncountersOff = a.Length > 1 && a[1] == "off";
                    Log("random encounters " + (RandomEncountersOff ? "off (only radar patches start battles)" : "on"));
                    return true;
                case "bodies":
                {
                    // bodies: the drawn size in metres of every visible character of 500 vertices or more, as it stands in this frame
                    var baked = new Mesh();
                    var points = new List<Vector3>();
                    foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>())
                    {
                        if (smr == null || !smr.enabled || smr.forceRenderingOff || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null
                            || smr.sharedMesh.vertexCount < 500) continue;
                        smr.BakeMesh(baked, true);
                        baked.GetVertices(points);
                        var world = smr.transform.localToWorldMatrix;
                        Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
                        for (int k = 0; k < baked.subMeshCount; k++)
                            foreach (int v in baked.GetIndices(k))
                            {
                                var at = world.MultiplyPoint3x4(points[v]);
                                low = Vector3.Min(low, at);
                                high = Vector3.Max(high, at);
                            }
                        if (!(low.x <= high.x)) continue;
                        Log("body " + smr.transform.root.name + "/" + (smr.transform.parent != null ? smr.transform.parent.name + "/" : "") + smr.name
                            + " height " + (high.y - low.y).ToString("F2") + " length " + Mathf.Max(high.x - low.x, high.z - low.z).ToString("F2")
                            + " low " + low.y.ToString("F2") + " at " + smr.transform.position.ToString("F1") + " scale " + smr.transform.lossyScale.y.ToString("F3"));
                    }
                    UnityEngine.Object.Destroy(baked);
                    return true;
                }
                case "skinned":
                {
                    var lines = new List<string>();
                    foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>())
                    {
                        if (smr == null || !smr.enabled || !smr.isVisible || !smr.gameObject.activeInHierarchy)
                            continue;
                        var root = smr.rootBone;
                        lines.Add("'" + smr.name + "' (" + smr.transform.root.name + ") layer " + smr.gameObject.layer + " mode " + smr.motionVectorGenerationMode
                            + " skinnedMV " + smr.skinnedMotionVectors + " offscreen " + smr.updateWhenOffscreen + " quality " + smr.quality
                            + " bones " + smr.bones.Length + " blendshapes " + (smr.sharedMesh != null ? smr.sharedMesh.blendShapeCount : -1)
                            + " root " + (root != null ? root.name + " scale " + root.lossyScale.ToString("F3") : "none") + " priority " + smr.rendererPriority
                            + " static " + smr.gameObject.isStatic + " hasChanged " + smr.transform.hasChanged + " forceOff " + smr.forceRenderingOff
                            + " renderingLayers 0x" + smr.renderingLayerMask.ToString("x")
                            + " lossyScale " + smr.transform.lossyScale.ToString("F3"));
                    }
                    lines.Sort();
                    Log("skinned: " + lines.Count + " visible");
                    foreach (var l in lines)
                        Log("  " + l);
                    return true;
                }
                case "config":
                {
                    // config <ConfigID> <value>: a setting of the save's options (e.g. MessageSpeed 2 = fast text), as the
                    // settings window stores it
                    var id = (global::ConfigID)Enum.Parse(typeof(global::ConfigID), a[1], true);
                    PlayerWork.config.SetValue(id, I(a[2]));
                    ConfigWork.onValueChanged?.Invoke(id, I(a[2]));
                    Log("config " + id + " = " + PlayerWork.config.GetValue(id));
                    return true;
                }
                case "prompts":
                    // prompts <switch|auto|xbox|playstation|keyboard> [device]: the button prompts' style for this run (PcButtonPrompts);
                    // device (Auto): keyboard | xbox | playstation | nintendo | pad | touch;  prompts log: what the key icons show
                    Log("prompts: " + (a.Length > 1 && a[1] != "log" ? PcButtonPrompts.Test(a[1], a.Length > 2 ? a[2] : null) : PcButtonPrompts.Summary()));
                    return true;
                case "uiarea":
                    // uiarea 16:9 | full: the UI area for this run (PcSafeArea; Options > Display > UI Area)
                    PcSafeArea.SetFullWidth(a.Length > 1 && a[1] == "full");
                    Log("uiarea: " + (PcSafeArea.FullWidth ? "full width" : "16:9") + ", UI area " + PcSafeArea.UiRect + ", Switch screen " + PcSafeArea.SwitchRect);
                    return true;
                case "upscaling":
                {
                    // upscaling <render scale | native_aa> <upscaler>: the Render Scale and Upscaler rows for this run (PcUpscaling.Configure, as
                    // the Options page; not saved) | upscaling state [resident=<n>] [dlss=<n>]: the contexts the plugin still holds (PcFsr4.Housekeep)
                    // and settings.ini's own upscaling keys | upscaling locks <render scale | native_aa> <upscaler> [model=0|1] [sharp=0|1]:
                    // whether the Options page greys out the FSR 4 Model and Sharpness rows for those choices (1 = greyed out)
                    if (a[1] == "locks")
                    {
                        var b = PcUpscalingOptions.Backend;
                        bool na = a[2] == PcUpscaling.NativeAaValue, plain = !na && F(a[2]) >= 0.999f;
                        bool modelLocked = b == null || plain || !b.Fsr4(a[3], na), sharpLocked = b == null || plain || !b.Fsr(a[3], na);
                        Log("upscaling locks: " + a[2] + " " + a[3] + " model=" + (modelLocked ? 1 : 0) + " sharp=" + (sharpLocked ? 1 : 0));
                        if (Opt(a, "model=") != null) Check(modelLocked == (I(Opt(a, "model=")) == 1), "upscaling locks: model " + (modelLocked ? "locked" : "open"));
                        if (Opt(a, "sharp=") != null) Check(sharpLocked == (I(Opt(a, "sharp=")) == 1), "upscaling locks: sharpness " + (sharpLocked ? "locked" : "open"));
                        return true;
                    }
                    if (a[1] == "state")
                    {
                        string held = PcFsr4.Resident(out int all, out int dlss);
                        var ini = PcSettingsIni.ReadAll();
                        string Stored(string k) => ini.TryGetValue(k, out string v) ? v : "-";
                        Log("upscaling state: " + held + " | file: render_scale=" + Stored("render_scale") + " upscaler=" + Stored("upscaler")
                            + " anti_aliasing=" + Stored("anti_aliasing"));
                        if (Opt(a, "resident=") != null) Check(all == I(Opt(a, "resident=")), "upscaling state: " + all + " contexts held");
                        if (Opt(a, "dlss=") != null) Check(dlss == I(Opt(a, "dlss=")), "upscaling state: " + dlss + " DLSS contexts held");
                        return true;
                    }
                    bool nativeAa = a[1] == PcUpscaling.NativeAaValue;
                    PcUpscaling.Configure(nativeAa ? 1f : F(a[1]), nativeAa, a[2]);
                    Log("upscaling: " + a[1] + " " + a[2]);
                    return true;
                }
                case "optrow":
                {
                    var row = PcExtrasOptions.RowOf(a[1]);
                    Check(row != null && PcOptionsPages.ShowRow(row), "optrow " + a[1] + ": its row selected");
                    return true;
                }
                case "options":
                {
                    // (options mp: the Multiplayer menu, as the X menu's Multiplayer item opens it - closed again: the field)
                    if (a.Length > 1 && a[1] == "mp")
                    {
                        bool there = global::Dpr.UI.UIManager.Instance._objectPool._dict.ContainsKey(UIWindowID.BACKUP_START);
                        SmartPoint.AssetAssistant.Sequencer.Start(PcStartMenu.WithWindow(there, () => PcStartMenu.OpenMultiplayer(UIWindowID.XMENU, _ => { })));
                        Log("options: opened (multiplayer)");
                        return true;
                    }
                    var window = global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.SettingWindow>(UIWindowID.SETTING);
                    window.Open(UIWindowID.XMENU);
                    Log("options: opened");
                    return true;
                }
                case "orbit":
                {
                    // orbit <yaw deg> <zoom 0..1> [mode 0|1|2] | orbit off | orbit info | orbit probe (the screen's bounds rays) | orbit bounds|climb 0|1: the Field Camera option's free camera at once
                    // (PcFieldOrbit; mode not saved; 0.5 = the original zoom); off = Original and the angle reset
                    if (a[1] == "off") { PcCameraOptions.Set(0); }
                    else if (a[1] == "probe") { Log("orbit probe: " + PcFieldOrbit.Probe()); return true; }
                    else if (a[1] == "bounds") { PcFieldOrbit.BoundsOn = I(a[2]) != 0; }
                    else if (a[1] == "climb") { PcFieldOrbit.ClimbOn = I(a[2]) != 0; }
                    else if (a[1] == "lite") { PcFieldOrbit.forceLite = I(a[2]) != 0; }
                    else if (a[1] == "mirrors")
                    {
                        // the game's planar reflections near the player (MirrorPlane: a mirrored camera from the camera on screen)
                        // and the water surfaces' shaders, for "what does the pond reflect"
                        var pp = Player != null ? Player.transform.position : Vector3.zero;
                        foreach (var m in UnityEngine.Object.FindObjectsByType<MirrorPlane>())
                        {
                            var mr = m.GetComponent<Renderer>();
                            if (mr == null || (mr.bounds.center - pp).magnitude > 40f) continue;
                            Log("orbit mirrors: MirrorPlane " + m.name + " at " + mr.bounds.center.ToString("F0") + " size " + mr.bounds.size.ToString("F0")
                                + " enabled " + (m.isActiveAndEnabled && mr.enabled) + " visible " + mr.isVisible + " shader " + (mr.sharedMaterial != null ? mr.sharedMaterial.shader.name : "-"));
                        }
                        foreach (var wr in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                        {
                            if (wr.gameObject.layer != 4 || (wr.bounds.center - pp).magnitude > 40f) continue;
                            var mat = wr.sharedMaterial;
                            Log("orbit mirrors: water layer " + wr.name + " at " + wr.bounds.center.ToString("F0") + " size " + wr.bounds.size.ToString("F0")
                                + " shader " + (mat != null ? mat.shader.name : "-") + " mirror map " + (mat != null && mat.HasProperty("_MirrorMap") ? "yes" : "no")
                                + " MirrorPlane " + (wr.GetComponent<MirrorPlane>() != null));
                        }
                        return true;
                    }
                    else if (a[1] != "info")
                    {
                        PcCameraOptions.Set(a.Length > 3 ? I(a[3]) : (PcFieldOrbit.Mode == 0 ? 1 : PcFieldOrbit.Mode));
                        PcFieldOrbit.SetNow(F(a[1]), a.Length > 2 ? F(a[2]) : PcFieldOrbit.ZoomDefault);
                    }
                    Log("orbit: " + PcFieldOrbit.Describe());
                    return true;
                }
                case "viewcam":
                {
                    // viewcam <dx> <dy> <dz> [<look height>]: a camera of its own at the player + (dx, dy, dz), looking at the player's
                    // feet + look height (default 1), drawn over the field camera - an eye-level view for shots; viewcam off: removed
                    if (viewCam != null) UnityEngine.Object.Destroy(viewCam.gameObject);
                    viewCam = null;
                    PcWater.ViewOverride = null;
                    if (a[1] == "off") { Log("viewcam off"); return true; }
                    var main = Camera.main;
                    if (Player == null || main == null) { Check(false, "viewcam: no player or field camera"); return true; }
                    var go = new GameObject("PcTestViewCam");
                    viewCam = go.AddComponent<Camera>();
                    viewCam.CopyFrom(main);
                    viewCam.depth = main.depth + 50;
                    viewCam.nearClipPlane = 0.05f;
                    viewCam.fieldOfView = 40f;
                    var pp = Player.transform.position;
                    go.transform.position = pp + new Vector3(F(a[1]), F(a[2]), F(a[3]));
                    go.transform.LookAt(pp + Vector3.up * (a.Length > 4 ? F(a[4]) : 1f));
                    PcWater.ViewOverride = viewCam;      // (the water reflection is rendered for the camera that shows it)
                    Log("viewcam at " + go.transform.position.ToString("F2") + " looking at the player " + pp.ToString("F2"));
                    return true;
                }
                case "cameraoff":
                {
                    int n = 0;
                    foreach (var c in Camera.allCameras)
                        if (c.name == a[1])
                        {
                            c.enabled = false;
                            n++;
                        }
                    Log("cameraoff " + a[1] + ": " + n);
                    return true;
                }
                case "fps":
                    if (a.Length > 1 && a[1] == "stop" && fpsStart >= 0f)
                    {
                        float secs = Time.realtimeSinceStartup - fpsStart;
                        int frames = Time.frameCount - fpsFrame;
                        // (the window's frame times too: the worst frame, the 99th percentile, the hitches; the garbage
                        // collections - IL2CPP's collector stops the game for each)
                        var ft = new List<float>();
                        for (int i = fpsTimesAt; i < frameTimes.Count; i++) ft.Add(frameTimes[i] * 1000f);
                        ft.Sort();
                        float worst = ft.Count > 0 ? ft[ft.Count - 1] : 0f, p99 = ft.Count > 0 ? ft[Mathf.Min(ft.Count - 1, (int)(ft.Count * 0.99f))] : 0f;
                        int over33 = ft.FindAll(x => x > 33.4f).Count, over50 = ft.FindAll(x => x > 50f).Count;
                        var ic = CultureInfo.InvariantCulture;
                        Log("fps" + (a.Length > 2 ? " " + a[2] : "") + ": " + frames + " frames in " + secs.ToString("0.00", ic) + " s = "
                            + (frames / secs).ToString("0.0", ic) + " fps, "
                            + (secs * 1000f / Mathf.Max(1, frames)).ToString("0.000", ic) + " ms per frame, p99 " + p99.ToString("0.0", ic)
                            + " ms, worst " + worst.ToString("0.0", ic) + " ms, " + over33 + " frames > 33 ms, " + over50 + " > 50 ms, "
                            + (System.GC.CollectionCount(0) - fpsGc) + " GCs, gpu "
                            + (gpuN > 0 ? (gpuSum / gpuN).ToString("0.000", ic) + " ms (" + gpuN + " frames)" : "- (no frame timing)"));
                        fpsStart = -1f;
                        gpuTiming = false;
                    }
                    else
                    {
                        if (!gpuHooked)
                        {
                            gpuHooked = true;
                            UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += GpuSample;
                        }
                        gpuTiming = true;
                        gpuSum = 0;
                        gpuN = 0;
                        fpsStart = Time.realtimeSinceStartup;
                        fpsFrame = Time.frameCount;
                        fpsTimesAt = frameTimes.Count;
                        fpsGc = System.GC.CollectionCount(0);
                    }
                    return true;
                case "mem":
                    MemoryReport(a);                // (PcTestMemory.cs)
                    return true;
                case "gfx":
                {
                    // gfx <shadows original|high|ultra> <distance 1|1.5|2> <mirrors original|high>: the Options' Graphics page
                    // quality rows, applied at once (PcQualityOptions; not saved)
                    string[] levels = { "original", "high", "ultra" };
                    int q = Array.IndexOf(levels, a[1].ToLowerInvariant());
                    PcQualityOptions.Set(q < 0 ? I(a[1]) : q, a.Length > 2 ? F(a[2]) : 1f, a.Length > 3 && a[3].ToLowerInvariant() == "high");
                    Log("gfx: shadows " + PcQualityOptions.ShadowQuality + " distance x" + PcQualityOptions.ShadowDistance.ToString(CultureInfo.InvariantCulture)
                        + " mirrors " + (PcQualityOptions.MirrorHigh ? "high" : "original") + " (" + PcShadowSettings.Describe() + ")");
                    return true;
                }
                case "photo":
                {
                    // photo enter | exit | orbit <yaw deg> <pitch deg> <zoom factor> | shot <name>: PcPhotoMode (needs photo_mode=on)
                    // shot holds 0.1 s, as the plain shot step does: ScreenCapture writes at the frame's end, and a step that ended at
                    // once let the next step's input (a press Down) act in the same frame, so the picture showed the cursor already moved
                    // (2026-12-18: the battle switch list looked deaf to the d-pad - it was not)
                    if (r.started)
                        return a[1] != "shot" || t >= 0.1f;
                    r.started = true;
                    switch (a[1])
                    {
                        case "enter": Check(PcPhotoMode.Enter(), "photo enter: photo mode did not start"); break;
                        case "exit": PcPhotoMode.Exit(); break;
                        case "orbit": PcPhotoMode.Orbit(F(a[2]), F(a[3]), a.Length > 4 ? F(a[4]) : 1f); break;
                        case "shot": PcPhotoMode.Capture(a[2]); break;
                    }
                    Log("photo " + a[1] + " (active " + PcPhotoMode.Active + ")");
                    return a[1] != "shot";
                }
                case "gfxset":
                    // gfxset <settings.ini key> <value>: one of the Options' graphics quality rows (PcQualityOptions), applied at once
                    Check(PcQualityOptions.Set(a[1], a[2]), "gfxset: no quality row " + a[1]);
                    Log("gfxset " + a[1] + " " + a[2]);
                    return true;
                case "water":
                    // water <refl 0|1|2> <realistic 0|1> [flip 0|1] [distortion]: the Options' water rows at once (PcWaterOptions; not saved)
                    PcWaterOptions.Set(I(a[1]), I(a[2]) != 0);
                    if (a.Length > 3) PcWater.FlipV = I(a[3]) != 0;
                    if (a.Length > 4) PcWater.Distortion = F(a[4]);
                    Log("water: " + PcWater.Describe());
                    return true;
                case "waterlook":
                    PcWater.Look = new Vector4(F(a[1]), F(a[2]), F(a[3]), F(a[4]));
                    Log("waterlook: " + PcWater.Look);
                    return true;
                case "waterstretch":
                    PcWater.ClearStretch = F(a[1]);
                    Log("waterstretch: " + PcWater.ClearStretch);
                    return true;
                case "waterabsorb":
                    PcWater.Absorb = new Vector4(F(a[1]), F(a[2]), F(a[3]), F(a[4]));
                    Log("waterabsorb: " + PcWater.Absorb);
                    return true;
                case "waterinfo":
                    Log("waterinfo: " + PcWater.Describe());
                    if (a.Length > 1)
                        Log("waterinfo: reflection texture " + (PcWater.SaveReflection(System.IO.Path.Combine(PcInput.ShotFolder, a[1] + ".png")) ? "saved " + a[1] : "none"));
                    return true;
                case "shore":
                    Shore(a.Length > 1 ? I(a[1]) : 0, a.Length > 2 ? I(a[2]) : 40);
                    return true;
                case "timescale":
                    Time.timeScale = F(a[1]);
                    Log("timescale " + Time.timeScale);
                    return true;
                case "cameras":
                {
                    var cams = new List<Camera>(Camera.allCameras);
                    cams.Sort((x, y) => x.depth.CompareTo(y.depth));
                    Log("cameras: " + cams.Count + " enabled (screen " + Screen.width + "x" + Screen.height + ")");
                    foreach (var c in cams)
                    {
                        var rt = c.targetTexture;
                        string urp = "";
                        var extra = c.GetComponent("UniversalAdditionalCameraData");
                        if (extra != null)
                        {
                            var type = extra.GetType();
                            object role = type.GetProperty("renderType")?.GetValue(extra);
                            var stack = type.GetProperty("cameraStack")?.GetValue(extra) as System.Collections.IList;
                            object post = type.GetProperty("renderPostProcessing")?.GetValue(extra);
                            urp = " | urp " + role + " post " + post;
                            if (stack != null && stack.Count > 0)
                            {
                                var names = new List<string>();
                                foreach (var o in stack)
                                    names.Add(o is Camera sc && sc != null ? sc.name + (sc.isActiveAndEnabled ? "" : "(off)") : "null");
                                urp += " stack [" + string.Join(", ", names) + "]";
                            }
                        }
                        Log("  '" + c.name + "' depth " + c.depth + " target " + (rt != null ? rt.name + " " + rt.width + "x" + rt.height
                            + " aa" + rt.antiAliasing : "screen") + " rect " + c.rect + " mask 0x" + c.cullingMask.ToString("x8")
                            + " clear " + c.clearFlags + " fov " + c.fieldOfView.ToString("F1") + (c.orthographic ? " ortho" : "")
                            + " near " + c.nearClipPlane + " far " + c.farClipPlane + urp);
                    }
                    return true;
                }
                case "poketchlarge":
                {
                    var window = global::Dpr.UI.PoketchWindow.Instance;
                    if (window == null) { Check(false, "poketchlarge: no Poketch"); return true; }
                    if (!window.IsLarge)
                        window.ChangePoketchSize();
                    Log("poketchlarge: large " + window.IsLarge);
                    return true;
                }
                case "poketchbutton":
                {
                    var window = global::Dpr.UI.PoketchWindow.Instance;
                    var appButtons = window != null && window.CurrentApp != null ? window.CurrentApp.Buttons : null;
                    if (appButtons == null || I(a[1]) >= appButtons.Length) { Check(false, "poketchbutton: no button " + a[1]); return true; }
                    appButtons[I(a[1])].OnPush();
                    Log("poketchbutton " + a[1] + " on " + window.CurrentApp.AppID);
                    return true;
                }
                case "selftest":
                    SelfTest(a[1]);
                    return true;
                case "soundend":
                    // soundend lose | keep: Wwise's reports of the end of a sound get lost | arrive; soundend stand | run: the sound engine stands
                    // still, as after losing its device | goes on; soundend off | on: the game waits as it did | PcSoundEnd ends the wait
                    // (probe sound_end_made_up)
                    PcSoundEnd.LoseReports = a[1] == "lose" || a[1] != "keep" && PcSoundEnd.LoseReports;
                    PcSoundEnd.Off = a[1] == "off" || a[1] != "on" && PcSoundEnd.Off;
                    if (a[1] == "stand") AkSoundEngine.Suspend(false);
                    if (a[1] == "run") AkSoundEngine.WakeupFromSuspend();
                    Log("soundend " + a[1]);
                    return true;
                case "resetprobes":
                    probes.Clear();
                    return true;
                case "giveitem":
                {
                    int got = I(a[2]) < 0 ? ItemWork.SubItem(I(a[1]), -I(a[2])) : ItemWork.AddItem(I(a[1]), I(a[2]));     // (below 0: taken away)
                    Log("giveitem " + a[1] + " x" + a[2] + " -> " + got + " (now " + ItemCount(I(a[1])) + ")");
                    return true;
                }
                case "shortcut":
                {
                    // shortcut <slot 0-3> <item no> : register an item on the Y shortcut (as the bag's Register does)
                    PlayerWork.SetItemShortcut(I(a[1]), (ushort)I(a[2]));
                    Log("shortcut " + a[1] + " = item " + a[2]);
                    return true;
                }
                case "setmoves":
                {
                    // setmoves <slot> <waza>... : the party member's moves (the rest emptied), full PP
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    for (int k = 0; k < 4; k++)
                    {
                        var w = 2 + k < a.Length ? (global::Pml.WazaNo)I(a[2 + k]) : global::Pml.WazaNo.NULL;
                        pp.SetWaza((byte)k, w);
                    }
                    pp.RecoverWazaPPAll();
                    // (and the whole party healed: the profile tour fights on without a Pokemon Center - in the Lumi-only run
                    // Sunyshore's arrival battle sent the player back to Veilstone's Pokemon Center, a blackout, 2026-11-21)
                    PlayerWork.playerParty.RecoverAll();
                    Log("setmoves party " + a[1] + ": " + string.Join(" ", a, 2, a.Length - 2) + " (party healed)");
                    return true;
                }
                case "setability":
                {
                    // setability <slot> <tokusei no> : the party member's ability (any id - the National Dex Gen 9 battle checks)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    pp.GetAccessor().SetTokuseiNo((uint)I(a[2]));
                    Log("setability party " + a[1] + ": " + a[2]);
                    return true;
                }
                case "setroamer":
                {
                    // setroamer <monsno 481 Mesprit | 488 Cresselia> <level>: that roamer roams the current zone, active
                    var mons = (global::Pml.MonsNo)I(a[1]);
                    int index = EncountDataWork.GetMovePokeIndex(mons);
                    if (index < 0) { Check(false, "setroamer: " + a[1] + " is not a roamer"); return true; }
                    var data = PlayerWork.Enc_SV_Data.MovePokeData[index];
                    data.MonsNo = (uint)mons;
                    data.Lv = (byte)I(a[2]);
                    data.Hp = 999;
                    data.EncountStatus = 1;
                    PlayerWork.Enc_SV_Data.MovePokeData[index] = data;
                    EncountDataWork.SetMovePokeData_ZoneID(index, PlayerWork.zoneID);
                    bool here = EncountDataWork.GetMovePoke_ZoneID(index) == PlayerWork.zoneID;
                    Check(here, "setroamer " + a[1] + " lv " + a[2] + " in " + PlayerWork.zoneID);
                    return true;
                }
                case "radar":
                {
                    // the Poke Radar's shaking grass around the player (what using the item ends in: SwayGrass.LotSwayGrass)
                    var pl = Player;
                    global::Dpr.Field.SwayGrass.SwayGrass_InitSwayGrass();   // a fresh chain, as a new use of the item
                    Vector2Int g = pl.gridPosition;
                    int n = global::Dpr.Field.SwayGrass.LotSwayGrass(ref g, pl.Height);
                    var patches = RadarPatches();
                    Log("radar: " + n + " -> " + patches.Count + " shaking patches: " + string.Join(" ", patches));
                    if (patches.Count == 0)
                        Check(false, "radar: no shaking grass");
                    return true;
                }
                case "encounter":
                {
                    // encounter [timeout s=90]: a player's wild encounter - walk to the nearest reachable encounter grass, then pace in
                    // it (random encounters on for the time) until a battle starts
                    if (PlayerWork.isBattling || PlayerWork.isEncount)
                    {
                        RandomEncountersOff = r.savedEncOff;
                        Check(true, "encounter: a wild battle after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                        return true;
                    }
                    if (t >= r.timeout)
                    {
                        RandomEncountersOff = r.savedEncOff;
                        Check(false, "encounter: no battle in " + r.timeout + " s | " + State());
                        return true;
                    }
                    if (!r.grassFound)
                    {
                        if (Player == null || !Idle) return false;
                        Vector2Int s0 = Grid(Player.worldPosition);
                        var cells = new List<Vector2Int>();
                        for (int dz = -40; dz <= 40; dz++)
                            for (int dx = -40; dx <= 40; dx++)
                            {
                                var c = s0 + new Vector2Int(dx, dz);
                                if (CellKind(c) == 2) cells.Add(c);
                            }
                        cells.Sort((x, y) => (x - s0).sqrMagnitude.CompareTo((y - s0).sqrMagnitude));
                        r.savedEncOff = RandomEncountersOff;
                        for (int k = 0; k < cells.Count && k < 20 && !r.grassFound; k++)
                        {
                            if (!Plan(r, Player.worldPosition, cells[k])) continue;
                            r.goal = cells[k];
                            r.grassB = cells[k];
                            foreach (var d in new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) })
                                if (CellKind(cells[k] + d) == 2) { r.grassB = cells[k] + d; break; }
                            r.grassFound = true;
                        }
                        if (!r.grassFound) { Check(false, "encounter: no reachable encounter grass within 40 cells | " + State()); return true; }
                        Log("encounter: grass at " + r.goal + " / " + r.grassB + " (" + cells.Count + " grass cells near)");
                        r.stepT = t;
                    }
                    if (!r.inGrass)
                    {
                        if (!Walk(r, r.goal, t - r.stepT, ref lx, ref ly)) return false;
                        r.inGrass = true;
                        RandomEncountersOff = false;
                        r.paceT = t;
                    }
                    if (PlayerWork.isPlayerInputActive && Player != null)
                    {
                        var cell = ((int)((t - r.paceT) / 0.6f) % 2 == 0) ? r.grassB : r.goal;
                        Vector3 to = new Vector3(-cell.x, Player.worldPosition.y, cell.y) - Player.worldPosition;
                        Steer(to.sqrMagnitude > 0.04f ? to : new Vector3(1f, 0f, 0f), ref lx, ref ly);
                    }
                    return false;
                }
                case "gotopatch":
                {
                    // walk into the nearest shaking patch; done when a battle starts (or the walk ends). The player is put next to
                    // the patch (a cell that is not one) and takes one step in, so no other grass is walked on and no ordinary wild
                    // encounter can come first. A blocked step is never side-stepped (that walks through ordinary grass): the next
                    // side of the patch is tried, then the next patch.
                    if (PlayerWork.isBattling || PlayerWork.isEncount)
                    {
                        Vector2Int at = Grid(Player.worldPosition);
                        Log("gotopatch: battle at " + at + (at == r.goal ? " (the patch)" : " - NOT the patch " + r.goal) + " | " + State());
                        Check(at == r.goal, "gotopatch: the battle started on the patch");
                        return true;
                    }
                    if (!r.patchPlaced || r.sideStepRefused)
                    {
                        var patches = RadarPatches();
                        if (patches.Count == 0) { Check(false, "gotopatch: no shaking grass"); return true; }
                        Vector2Int s0 = Grid(Player.worldPosition);
                        if (!r.patchPlaced)
                            r.blocked.Clear();
                        patches.Sort((x, y) => (x - s0).sqrMagnitude.CompareTo((y - s0).sqrMagnitude));
                        var sides = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };
                        // (patch, side) pairs, nearest patch first; per patch the sides on plain ground before those in grass (standing
                        // in grass risks an ordinary encounter), never a blocked or water cell or another patch. r.approach is the
                        // index of the last pair tried.
                        var pairs = new List<KeyValuePair<Vector2Int, Vector2Int>>();
                        foreach (var goal in patches)
                            for (int pass = 0; pass < 2; pass++)
                                foreach (var d in sides)
                                {
                                    var n = goal + d;
                                    int kind = CellKind(n);
                                    if (patches.Contains(n) || kind == 0 || (pass == 0) != (kind == 1))
                                        continue;
                                    pairs.Add(new KeyValuePair<Vector2Int, Vector2Int>(goal, n));
                                }
                        bool placed = false;
                        int k0 = r.sideStepRefused ? r.approach + 1 : 0;
                        if (k0 < pairs.Count)
                        {
                            r.approach = k0;
                            r.goal = pairs[k0].Key;
                            Player.gridPositionDirect = pairs[k0].Value;
                            placed = true;
                        }
                        if (!placed) { Check(false, "gotopatch: every side of every patch is blocked"); return true; }
                        // the walk starts over from the new cell
                        r.started = false;
                        r.sideStepRefused = false;
                        r.route = null;
                        r.next = 0;
                        r.stuck = 0f;
                        r.noSideStep = true;
                        r.patchPlaced = true;
                        Log("gotopatch: " + r.goal + " from " + Grid(Player.worldPosition) + " (approach " + r.approach + ")");
                    }
                    bool done = Walk(r, r.goal, t, ref lx, ref ly);
                    if (r.sideStepRefused)
                        return false;           // the next approach on the next tick
                    return done || PlayerWork.isBattling || PlayerWork.isEncount;
                }
                case "partyswap":
                {
                    // (<slot> "last": the newest member, e.g. the one givepoke just added)
                    int other = a[2] == "last" ? (int)PlayerWork.playerParty.GetMemberCount() : I(a[2]);
                    PlayerWork.playerParty.ExchangePosition((byte)(I(a[1]) - 1), (byte)(other - 1));
                    Log("partyswap " + a[1] + " <-> " + other);
                }
                    return true;
                case "markexp":
                    markedExp.Clear();
                    for (int i = 0; i < PartyCount(); i++)
                        markedExp.Add(PlayerWork.playerParty.GetMemberPointer((uint)i).GetExp());
                    Log("markexp: " + string.Join(", ", markedExp));
                    return true;
                case "throwbcl":
                {
                    // an exception whose message comes from the .NET runtime's resources: on Unity 7000 IL2CPP those resources
                    // are missing and the lookup recursed until the game died (SIGILL); PcRuntime switches the lookup off
                    try { var d = new System.Collections.Generic.Dictionary<int, int>(); int x = d[1]; Log("throwbcl: no exception " + x); }
                    catch (System.Exception e) { Log("throwbcl: caught " + e.GetType().Name + ": " + e.Message); }
                    return true;
                }
                case "logtext":
                    Log("on screen: " + string.Join(" | ", ScreenTexts()));
                    return true;
                case "radarchain":
                    // the Poke Radar chain as if this many had been chained (SwayGrass.rensa_count; the next patch's encounter counts it + 1):
                    // radarchain <count> [species no. = 399 Bidoof] [level = 3] - a chain is of one species and level (without them the
                    // patch's encounter makes species 0 and never starts)
                    global::Dpr.Field.SwayGrass.rensa_count = (uint)I(a[1]);
                    global::Dpr.Field.SwayGrass.rensa_mons = (global::Pml.MonsNo)(a.Length > 2 ? I(a[2]) : 399);
                    global::Dpr.Field.SwayGrass.rensa_lv = (uint)(a.Length > 3 ? I(a[3]) : 3);
                    Log("radarchain: " + a[1] + " (the next encounter is number " + (I(a[1]) + 1) + ", RensaTalent " + global::Dpr.Field.SwayGrass.RensaTalent() + ")");
                    return true;
                case "wildtable":
                {
                    // wildtable <zone name>: that zone's wild table as the game loaded it (GameManager.GetFieldEncountData):
                    // "species/form@level" per slot of ground_mons, night, water_mons (National Dex wild placement, 2026-11-28)
                    var data = GameManager.GetFieldEncountData(Zone(a[1]));
                    if (data == null) { Log("wildtable " + a[1] + ": none"); return true; }
                    System.Func<global::MonsLv[], string> fmt = s =>
                    {
                        var l = new List<string>();
                        if (s != null) foreach (var m in s) l.Add(((int)m.monsNo & 0xffff) + "/" + ((int)m.monsNo >> 16) + "@" + m.maxlv);
                        return string.Join(" ", l);
                    };
                    Log("wildtable " + a[1] + ": ground " + fmt(data.ground_mons) + " | night " + fmt(data.night) + " | water " + fmt(data.water_mons));
                    // the National Dex mod's own list for the zone (NatDexWild, NatDex/wild_extra.json)
                    int zid = (int)Zone(a[1]);
                    Log("wildextra " + a[1] + ": ground " + global::NatDexWild.Describe(zid, false) + " | water " + global::NatDexWild.Describe(zid, true));
                    return true;
                }
                case "rift":
                    return RiftStep(a);             // (PcTestRift.cs)
                case "wildsim":
                {
                    // wildsim <times> [water]: the visible-wild roll (Lumi.Encounters.PcRollSymbol_EncounterSlots - the slots as a
                    // walking / surfing encounter fills them, NatDexWild included, no rate / Repel) for the current zone, <times>
                    // times; logs each species' count and how often the National Dex list was used
                    bool water = a.Length > 2 && a[2] == "water";
                    var counts = new SortedDictionary<string, int>();
                    int used = 0, total = 0;
                    for (int k = 0; k < I(a[1]); k++)
                    {
                        var roll = global::Lumi.Encounters.PcRollSymbol_EncounterSlots(water);
                        if (roll == null || roll.Enemy == null || roll.Enemy.Length == 0) continue;
                        total++;
                        if (global::NatDexWild.LastUsed) used++;
                        string key = ((int)roll.Enemy[0]).ToString() + "/" + (roll.karanaForm & 0xffff);
                        counts.TryGetValue(key, out int c); counts[key] = c + 1;
                    }
                    var sb = new System.Text.StringBuilder();
                    foreach (var kv in counts) sb.Append(' ').Append(kv.Key).Append('x').Append(kv.Value);
                    Log("wildsim " + PlayerWork.zoneID + (water ? " water" : "") + ": " + total + " rolls, list used " + used + ":" + sb);
                    Check(total > 0, "wildsim drew Pokemon in " + PlayerWork.zoneID);
                    return true;
                }
                case "logwild":
                {
                    // the wild battle's Pokemon: species, level and IVs (how many are 31)
                    var party = PlayerWork.battleSetupParam?.party?[1];
                    if (party == null || party.GetMemberCount() == 0) { Log("logwild: no wild Pokemon"); return true; }
                    var pp = party.GetMemberPointer(0);
                    var ivs = new List<uint>();
                    for (int i = 0; i < 6; i++)
                        ivs.Add(pp.GetTalentPower((global::Pml.PokePara.PowerID)i));
                    Log("logwild: " + pp.GetMonsNo() + " Lv " + pp.GetLevel() + " IVs " + string.Join("/", ivs) + " (" + ivs.FindAll(v => v == 31).Count + " at 31)" + (pp.IsRare() ? " SHINY" : ""));
                    return true;
                }
                case "npcanims":
                {
                    // every field character: its graphic, the clip playing (AnimationPlayer.currentIndex) and its clips
                    var lines = new List<string>();
                    foreach (var e in UnityEngine.Object.FindObjectsByType<FieldCharacterEntity>())
                    {
                        var ap = e.GetAnimationPlayer();
                        var clips = ap?.clips;
                        string cur = clips != null && ap.currentIndex >= 0 && ap.currentIndex < clips.Length && clips[ap.currentIndex] != null ? clips[ap.currentIndex].name : "-";
                        var names = new List<string>();
                        if (clips != null) foreach (var c in clips) names.Add(c != null ? c.name : "null");
                        lines.Add(e.name + " @" + e.transform.position.ToString("F2") + " playing " + cur + " [" + string.Join(",", names) + "]");
                    }
                    Log("npcanims: " + lines.Count + "\n  " + string.Join("\n  ", lines));
                    return true;
                }
                // ---- multiplayer (docs/MULTIPLAYER_SECURITY.md): two copies of the game, one hosting, one joining
                case "mpselftest":
                {
                    var fails = Udpr.Multiplayer.MpSelfTest.Run(x => Log("mpselftest: " + x));
                    foreach (var f in fails) Check(false, "mpselftest: " + f);
                    Check(fails.Count == 0, "mpselftest: " + (fails.Count == 0 ? "all passed" : fails.Count + " failed"));
                    return true;
                }
                case "mphost":
                {
                    // mphost <port> [code=<file to write the join code to>] [lan] [password=<p>] [current: with the Multiplayer menu's settings, to
                    // which a password is saved: its salt lasts]
                    // [cheats=allow] [boosts=deny]
                    var policy = new Udpr.Multiplayer.MpRules.Policy { Cheats = Opt(a, "cheats=") == "allow", Boosts = Opt(a, "boosts=") != "deny" };
                    string err;
                    if (Array.IndexOf(a, "current") > 0)
                    {
                        var hs = Udpr.Multiplayer.MpProfiles.Current;
                        hs.Port = (ushort)I(a[1]);
                        if (Opt(a, "password=") != null) { hs.SetPassword(Opt(a, "password=")); Udpr.Multiplayer.MpProfiles.SaveCurrent(hs); }
                        err = Udpr.Multiplayer.MpSession.Host(hs);
                    }
                    else err = Udpr.Multiplayer.MpSession.Host((ushort)I(a[1]), Opt(a, "password="), "Test room", Array.IndexOf(a, "lan") > 0, policy);
                    Check(err == null, "mphost " + a[1] + (err != null ? ": " + err : ""));
                    if (err == null && Opt(a, "code=") != null) System.IO.File.WriteAllText(Opt(a, "code="), Udpr.Multiplayer.MpSession.Current.Code);
                    return true;
                }
                case "mpjoin":
                {
                    // mpjoin <code file | lan | saved> [remember] [password=<p>] [tamper=<kind>] [timeout=<s>] - waits for the file / a LAN host
                    string err;
                    bool remember = Array.IndexOf(a, "remember") > 0;
                    if (a[1] == "saved")
                    {
                        var all = Udpr.Multiplayer.MpSavedSessions.All;
                        Udpr.Multiplayer.MpSession.TestTamper = Opt(a, "tamper=");
                        err = all.Count == 0 ? "none" : Udpr.Multiplayer.MpSession.Join(all[0], Opt(a, "password="), remember);
                    }
                    else if (a[1] == "lan")
                    {
                        mpBrowser ??= new Udpr.Multiplayer.MpBeaconBrowser();
                        var hosts = mpBrowser.Hosts;
                        if (hosts.Count == 0) return Wait(false, t, r.timeout, "mpjoin lan: no host heard");
                        Log("mpjoin lan: " + hosts.Count + " host(s); joining '" + hosts[0].Beacon.SessionName + "' at " + hosts[0].Address + ":" + hosts[0].Beacon.Port
                            + " (" + hosts[0].Beacon.Players + "/" + hosts[0].Beacon.Max + ", " + Udpr.Multiplayer.MpJoinCode.Short(hosts[0].Beacon.CertSha256) + ")");
                        Udpr.Multiplayer.MpSession.TestTamper = Opt(a, "tamper=");
                        err = Udpr.Multiplayer.MpSession.Join(hosts[0], Opt(a, "password="), remember);
                        mpBrowser.Dispose(); mpBrowser = null;
                    }
                    else
                    {
                        if (!System.IO.File.Exists(a[1])) return Wait(false, t, r.timeout, "mpjoin: no code in " + a[1]);
                        string code = System.IO.File.ReadAllText(a[1]).Trim();
                        if (Opt(a, "tamper=") == "cert")
                        {
                            // the code of another certificate: the host's must be refused
                            Udpr.Multiplayer.MpSession.TestTamper = null;
                            Udpr.Multiplayer.MpJoinCode.TryParse(code, out var ad, out var pt, out var fp);
                            fp[0] ^= 1;
                            err = Udpr.Multiplayer.MpSession.Join(ad, pt, fp, Opt(a, "password="));
                        }
                        else
                        {
                            Udpr.Multiplayer.MpSession.TestTamper = Opt(a, "tamper=");
                            err = Udpr.Multiplayer.MpSession.JoinCode(code, Opt(a, "password="), remember);
                        }
                    }
                    Check(err == null, "mpjoin " + a[1] + (Opt(a, "tamper=") != null ? " (tampered: " + Opt(a, "tamper=") + ")" : "") + (err != null ? ": " + err : ""));
                    return true;
                }
                case "mpwait":
                {
                    // mpwait joined | ended | prompt | members <n> | hosting | avatars <n> | file <path>, of another player [timeout=<s>]
                    var cur = Udpr.Multiplayer.MpSession.Current;
                    bool ok;
                    switch (a[1])
                    {
                        case "joined": ok = cur != null && cur.State == Udpr.Multiplayer.MpSession.Phase.Joined; break;
                        case "ended": ok = cur == null && Udpr.Multiplayer.MpSession.LastEnded != null; break;
                        case "prompt": ok = cur != null && cur.Prompts.Count > 0; break;
                        case "file": ok = System.IO.File.Exists(a[2]); break;
                        case "members": ok = cur != null && cur.Members.Count == I(a[2]); break;
                        case "hosting": ok = cur != null && cur.State == Udpr.Multiplayer.MpSession.Phase.Hosting; break;
                        case "avatars": ok = cur != null && Udpr.Multiplayer.MpWorldAvatars.Shown == I(a[2]); break;      // (world presence)
                        case "doors": ok = cur != null && Udpr.Multiplayer.MpDoors.Opened >= I(a[2]); break;               // (doors that opened for others)
                        case "doorsclosed": ok = cur != null && Udpr.Multiplayer.MpDoors.Closed >= I(a[2]); break;
                        // an invite to this player is being asked about in the field / the trade box's phase / how it ended
                        case "invite": ok = cur != null && Udpr.Multiplayer.MpTalk.Pending != null; break;
                        case "noinvite": ok = Udpr.Multiplayer.MpTalk.Pending == null; break;
                        case "tradephase": ok = Udpr.Multiplayer.MpTrade.Box != null && Udpr.Multiplayer.MpTrade.Box.TradePhase.ToString() == a[2]; break;
                        case "traderesult": ok = Udpr.Multiplayer.MpTrade.Now == Udpr.Multiplayer.MpTrade.Step.None && Udpr.Multiplayer.MpTrade.LastResult.StartsWith(a[2], StringComparison.Ordinal); break;
                        case "notrade": ok = Udpr.Multiplayer.MpTrade.Now == Udpr.Multiplayer.MpTrade.Step.None && Udpr.Multiplayer.MpDeal.Current == null; break;
                        case "healshown": ok = Udpr.Multiplayer.MpHeal.Shown >= I(a[2]); break;      // (another player's heal steps played here)
                        case "teamcheck": ok = Udpr.Multiplayer.MpTeamCheck.Last == a[2]; break;                  // (same | different | lacks | timeout)
                        case "tradenotice": ok = Udpr.Multiplayer.MpTrade.LastNotice.Contains(string.Join(" ", a, 2, a.Length - 2 - (Opt(a, "timeout=") != null ? 1 : 0)).Replace('_', ' ')); break;
                        case "battlestep": ok = Udpr.Multiplayer.MpBattle.Now.ToString() == a[2]; break;
                        case "battleresult": ok = Udpr.Multiplayer.MpBattle.Now == Udpr.Multiplayer.MpBattle.Step.None && Udpr.Multiplayer.MpBattle.LastResult.StartsWith(a[2], StringComparison.Ordinal); break;
                        default: Check(false, "mpwait: what is " + a[1]); return true;
                    }
                    if (ok) Log("mpwait " + a[1] + (a[1] == "members" ? " " + a[2] : "") + ": yes after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s"
                        + (a[1] == "ended" ? " (" + Udpr.Multiplayer.MpSession.LastEnded + (Udpr.Multiplayer.MpSession.LastDetail.Count > 0 ? ": " + string.Join("; ", Udpr.Multiplayer.MpSession.LastDetail) : "") + ")" : "")
                        + (a[1] == "prompt" ? " (" + cur.Prompts[0].Name + ", " + cur.Prompts[0].ShortId + ")" : ""));
                    if (!ok && t >= r.timeout && (a[1] == "tradephase" || a[1] == "traderesult" || a[1] == "notrade" || a[1] == "invite" || a[1] == "battlestep" || a[1] == "battleresult"))
                        Log("mpwait " + a[1] + ": trade " + Udpr.Multiplayer.MpTrade.Describe() + ", battle " + Udpr.Multiplayer.MpBattle.Describe() + ", talk " + Udpr.Multiplayer.MpTalk.Describe());
                    if (ok && (a[1] == "battlestep" || a[1] == "battleresult")) Log("mpwait " + a[1] + ": battle " + Udpr.Multiplayer.MpBattle.Describe());
                    // (press=A: taps A while waiting - a link battle's menus and turns; never in the field. After the first battle,
                    // B on the game's "battle again?" screen: one battle per test)
                    if (!ok && Opt(a, "press=") == "A" && Udpr.Multiplayer.MpBattle.Now != Udpr.Multiplayer.MpBattle.Step.None)
                    {
                        if (Udpr.Multiplayer.MpBattle.Returns > 0 && global::BattleMatchingManager.PcState == "Resume")
                        {
                            if (t % 1f < 0.1f) Udpr.Multiplayer.MpBattle.TestAnswerRematch(false);     // ("Stop" + "Yes")
                        }
                        else if (t % 0.4f < 0.1f) buttons |= global::nn.hid.NpadButton.A;
                    }
                    return Wait(ok, t, r.timeout, "mpwait " + a[1] + (a.Length > 2 && a[1] != "members" && a[1] != "avatars" ? " " + a[2] : ""));
                }
                case "mpanswer":
                {
                    // mpanswer allow | deny | block - the first waiting joiner
                    var cur = Udpr.Multiplayer.MpSession.Current;
                    if (cur == null || cur.Prompts.Count == 0) { Check(false, "mpanswer: nobody waiting"); return true; }
                    var ans = a[1] == "allow" ? Udpr.Multiplayer.MpSession.Answer.Allow : a[1] == "block" ? Udpr.Multiplayer.MpSession.Answer.Block : Udpr.Multiplayer.MpSession.Answer.Deny;
                    cur.AnswerPrompt(cur.Prompts[0], ans);
                    return true;
                }
                case "mpexpect":
                {
                    // mpexpect ended <reason> | members <n> | known <n> | blocked <n> | saved <n> [none|asked|kept: the first one's password]
                    var cur = Udpr.Multiplayer.MpSession.Current;
                    switch (a[1])
                    {
                        case "saved":
                        {
                            var all = Udpr.Multiplayer.MpSavedSessions.All;
                            string pw = all.Count == 0 ? "" : all[0].PasswordKey != null ? "kept" : all[0].AsksPassword ? "asked" : "none";
                            Check(all.Count == I(a[2]) && (a.Length < 4 || a[3] == pw), "mpexpect saved " + string.Join(" ", a, 2, a.Length - 2) + " (" + all.Count + " " + pw + ")");
                            break;
                        }
                        case "ended": Check(cur == null && Udpr.Multiplayer.MpSession.LastEnded == string.Join(" ", a, 2, a.Length - 2), "mpexpect ended " + a[2] + " (was " + (cur != null ? "still on" : Udpr.Multiplayer.MpSession.LastEnded) + ")"); break;
                        case "members":
                            Check(cur != null && cur.Members.Count == I(a[2]), "mpexpect members " + a[2] + " (" + (cur == null ? "no session" : cur.Members.Count + ": "
                                + string.Join(", ", new List<Udpr.Multiplayer.MpSession.Member>(cur.Members).ConvertAll(m => m.Name))) + ")");
                            break;
                        case "known":
                        case "blocked":
                        {
                            int n = 0;
                            foreach (var e in Udpr.Multiplayer.MpKnownPlayers.All) if (e.Blocked == (a[1] == "blocked")) n++;
                            Check(n == I(a[2]), "mpexpect " + a[1] + " " + a[2] + " (" + n + ")");
                            break;
                        }
                        default: Check(false, "mpexpect: what is " + a[1]); break;
                    }
                    return true;
                }
                case "mpsockets":
                {
                    // mpsockets [expect=<n>]: this process's TCP / UDP sockets (Linux: /proc/self/fd -> /proc/self/net) - rule 1:
                    // none outside a session
                    var found = OwnSockets();
                    Log("mpsockets: " + found.Count + (found.Count > 0 ? " - " + string.Join(", ", found) : ""));
                    if (Opt(a, "expect=") != null) Check(found.Count == I(Opt(a, "expect=")), "mpsockets " + found.Count + " (expected " + Opt(a, "expect=") + ")");
                    return true;
                }
                case "mpprofiles":
                {
                    // the Multiplayer menu's saved settings and profiles (a password shown only as set / none)
                    var c = Udpr.Multiplayer.MpProfiles.Current;
                    var names = new List<string>();
                    foreach (var pr in Udpr.Multiplayer.MpProfiles.All) names.Add(pr.Name);
                    Log("mpprofiles: current name '" + c.Name + "' port " + c.Port + " lan " + c.Lan + " cheats " + c.Cheats + " boosts " + c.Boosts
                        + " players " + c.MaxPlayers + " password " + (c.HasPassword ? "set" : "none") + "; profiles " + names.Count + ": " + string.Join(", ", names));
                    if (Opt(a, "count=") != null) Check(names.Count == I(Opt(a, "count=")), "mpprofiles count " + names.Count);
                    if (Opt(a, "name=") != null) Check(c.Name == Opt(a, "name=").Replace('_', ' '), "mpprofiles name '" + c.Name + "'");
                    return true;
                }
                case "unionroom":
                case "colosseum":
                    return StepRoom(a);
                case "underground":
                {
                    // underground [local|lan]: down into (or up out of) the Underground as the Explorer Kit does
                    // (EvCmd_USE_TANKENSET: the connection type + random matching, then EvDataManager.UG_EnterOrExit; local =
                    // the session's link play - UgFieldManager.StartSession makes a UgNetworkManager; lan = alone)
                    bool alone = a.Length > 1 && a[1] == "lan";
                    global::UgNetworkManager.connectType = alone ? global::INL1.IlcaNetSessionNetworkType.Lan : global::INL1.IlcaNetSessionNetworkType.Local;
                    global::UgNetworkManager.matchingType = global::Dpr.NetworkUtils.MatchingType.Random;
                    global::UgNetworkManager.password = "";
                    global::Dpr.EvScript.EvDataManager.Instanse.UG_EnterOrExit();
                    Log("underground: " + global::UgNetworkManager.connectType + " from " + PlayerWork.zoneID);
                    return true;
                }
                case "ugdig":
                {
                    // ugdig [friend]: stand beside the nearest sparkling wall spot of the Underground (UgFieldManager's dig points;
                    // friend = another player's dig, to join it) on its open side, facing it - then A + Yes in the script digs
                    bool friend = a.Length > 1 && a[1] == "friend";
                    var fi = typeof(global::Dpr.UnderGround.UgFieldManager).GetField("DigPoints", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    var list = fi?.GetValue(null) as System.Collections.IList;
                    if (list == null || Player == null) { Check(false, "ugdig: no dig points"); return true; }
                    global::Dpr.UnderGround.UgFieldManager.DigPointModel best = null; float bd = float.MaxValue; int n = 0;
                    foreach (global::Dpr.UnderGround.UgFieldManager.DigPointModel m in list)
                    {
                        if (m == null || m.cube == null || !m.cube.activeSelf || m.isFriends != friend) continue;
                        n++;
                        float d = Vector3.Distance(m.cube.transform.position, Player.transform.position);
                        if (d < bd) { bd = d; best = m; }
                    }
                    if (best == null) { Check(false, "ugdig: no " + (friend ? "friend's " : "") + "dig point (" + list.Count + " in all)"); return true; }
                    var off = best.GetEffOffset();
                    // (against the wall, as a player walking into it stands: the game's check is a 0.5-unit ray from 0.2 ahead of
                    //  the feet, and the dig spot's collider is smaller than a tile - from the next tile's middle the ray falls short)
                    var at = best.cube.transform.position + new Vector3(off.x, 0f, off.y) * 0.55f;
                    Player.SetPositionDirect(new Vector3(at.x, Player.transform.position.y, at.z));
                    var to = best.cube.transform.position - at;
                    Player.SetYawAngleDirect(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                    // (diagnostic: the game's own wall check - UgFieldManager.GetWallGridPos's raycast and CheckWall's conditions)
                    {
                        var dir = Player.transform.TransformDirection(Vector3.forward);
                        var ray = new Ray(Player.transform.position + dir * 0.2f, dir);
                        string hitS = Physics.Raycast(ray, out RaycastHit hit, 0.5f)
                            ? hit.collider.name + " at " + hit.collider.transform.position.ToString("F2") + (hit.collider.isTrigger ? " (trigger)" : "")
                            : "nothing";
                        var cubeCol = best.cube.GetComponentInChildren<Collider>(true);
                        Physics.SyncTransforms();
                        string hit2 = Physics.Raycast(ray, out RaycastHit h2, 0.5f) ? h2.collider.name + " at " + h2.collider.transform.position.ToString("F2") : "nothing";
                        Log("ugdig check: forward " + dir.ToString("F2") + ", ray hits " + hitS + " (after SyncTransforms: " + hit2 + "); cube collider "
                            + (cubeCol != null ? cubeCol.GetType().Name + (cubeCol.enabled ? "" : " (off)") + " layer " + cubeCol.gameObject.layer
                               + " bounds " + cubeCol.bounds.center.ToString("F2") + " size " + cubeCol.bounds.size.ToString("F2")
                               + " trigger " + cubeCol.isTrigger + " active " + cubeCol.gameObject.activeInHierarchy : "none")
                            + "; physics " + Physics.simulationMode + " hitTriggers " + Physics.queriesHitTriggers
                            + "; cube at " + best.cube.transform.position.ToString("F2") + " scale " + best.cube.transform.lossyScale.ToString("F2")
                            + ", input active " + PlayerWork.isPlayerInputActive + ", grid " + best.gridPos);
                    }
                    Log("ugdig: " + n + " " + (friend ? "friend's" : "own") + " dig points; standing at " + at.ToString("F2") + " facing " + best.cube.transform.position.ToString("F2") + " (station " + best.StationIndex + ")");
                    return true;
                }
                case "ugwall":
                {
                    // ugwall: stand against the nearest plain diggable wall (the zone's wall segments, UnderGroundFossilPos) with no
                    // dig spot or base within 3 cells, facing it - checked with the game's own ray (UgFieldManager.GetWallGridPos):
                    // A there with the Digger Drill makes a secret base
                    var ug = global::Dpr.UnderGround.UgFieldManager.Instance;
                    if (ug == null || Player == null) { Check(false, "ugwall: not in the Underground"); return true; }
                    var pos = ug.GetDataMng().FossilPosDataList.Find(x => x.zoneID == PlayerWork.zoneID);
                    if (pos.PosDataList == null) { Check(false, "ugwall: no wall data for " + PlayerWork.zoneID); return true; }
                    var fi = typeof(global::Dpr.UnderGround.UgFieldManager).GetField("DigPoints", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    var digs = fi?.GetValue(null) as System.Collections.IList;
                    var busy = new List<Vector2Int>();
                    if (digs != null) foreach (global::Dpr.UnderGround.UgFieldManager.DigPointModel m in digs) busy.Add(m.gridPos);
                    if (ug.SecretBases != null) foreach (var b in ug.SecretBases) busy.Add(b.gridPos);
                    var me = new Vector2Int(-Mathf.RoundToInt(Player.transform.position.x), Mathf.RoundToInt(Player.transform.position.z));
                    var cells = new List<Vector2Int>();
                    foreach (var seg in pos.PosDataList)
                        for (int gx = Mathf.Min(seg.start.x, seg.end.x); gx <= Mathf.Max(seg.start.x, seg.end.x); gx++)
                            for (int gy = Mathf.Min(seg.start.y, seg.end.y); gy <= Mathf.Max(seg.start.y, seg.end.y); gy++)
                            {
                                var g = new Vector2Int(gx, gy);
                                bool near = false;
                                foreach (var b in busy) if (Mathf.Abs(b.x - g.x) <= 3 && Mathf.Abs(b.y - g.y) <= 3) { near = true; break; }
                                if (!near) cells.Add(g);
                            }
                    cells.Sort((p1, p2) => (p1 - me).sqrMagnitude.CompareTo((p2 - me).sqrMagnitude));
                    var sides = new[] { new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(1, 0, 0), new Vector3(-1, 0, 0) };
                    int tried = 0;
                    foreach (var g in cells)
                    {
                        if (++tried > 400) break;
                        var wall = new Vector3(-g.x, Player.transform.position.y, g.y);
                        foreach (var sd in sides)
                        {
                            if (global::Dpr.SubContents.Utils.isEnterbleAttribute(wall + sd, global::Ug.MoveType.Fly) != global::Dpr.SubContents.Utils.MoveTypeResult.OK) continue;
                            // (the walls' colliders are 2 x 3-unit blocks reaching ~1 unit out of the wall line: a player walking up
                            //  stops at their face - 0.55 was inside a block, where a ray hits nothing)
                            var at = wall + sd * 1.3f;
                            Player.SetPositionDirect(at);
                            Player.SetYawAngleDirect(Mathf.Atan2(-sd.x, -sd.z) * Mathf.Rad2Deg);
                            Physics.SyncTransforms();
                            var dir = Player.transform.TransformDirection(Vector3.forward);
                            if (!Physics.Raycast(new Ray(Player.transform.position + dir * 0.2f, dir), out RaycastHit hit, 0.5f))
                            {
                                if (tried <= 6) Log("ugwall probe " + g + " side " + sd + ": the ray hits nothing");
                                continue;
                            }
                            var hp = hit.collider.transform.position;
                            var hg = new Vector2Int(-Mathf.RoundToInt(hp.x), Mathf.RoundToInt(hp.z));
                            if (tried <= 6) Log("ugwall probe " + g + " side " + sd + ": hits " + hit.collider.name + " (" + hit.collider.GetType().Name
                                + ") transform " + hp.ToString("F2") + " = grid " + hg + ", point " + hit.point.ToString("F2"));
                            // (the game takes the base's place from the block it hits - GetWallGridPos: the collider's own position -
                            //  and allows it where its wall data has a wall: UgFieldManager.CheckWall)
                            if (!pos.CheckWallPos(hg, out _)) continue;
                            bool hgBusy = false;
                            foreach (var b in busy) if (Mathf.Abs(b.x - hg.x) <= 3 && Mathf.Abs(b.y - hg.y) <= 3) { hgBusy = true; break; }
                            if (hgBusy) continue;
                            Log("ugwall: against wall " + hg + " (probed " + g + ") from " + at.ToString("F2") + " (" + tried + " cells tried)");
                            return true;
                        }
                    }
                    // (diagnostic: what is around the nearest wall cell, and the map's colliders)
                    if (cells.Count > 0)
                    {
                        var w0 = new Vector3(-cells[0].x, 0f, cells[0].y);
                        var around = Physics.OverlapSphere(w0, 2f, ~0, QueryTriggerInteraction.Collide);
                        var names = new List<string>();
                        foreach (var c in around) names.Add(c.name + "(" + c.GetType().Name + " " + c.bounds.center.ToString("F1") + " " + c.bounds.size.ToString("F1") + " layer " + c.gameObject.layer + ")");
                        Log("ugwall around " + cells[0] + ": " + around.Length + " colliders: " + string.Join(", ", names));
                        int all = 0, meshNull = 0, off = 0; var layers = new Dictionary<int, int>();
                        foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                        {
                            all++;
                            if (c is MeshCollider mc && mc.sharedMesh == null) meshNull++;
                            if (!c.enabled || !c.gameObject.activeInHierarchy) off++;
                            layers.TryGetValue(c.gameObject.layer, out int ln); layers[c.gameObject.layer] = ln + 1;
                        }
                        var ls = new List<string>(); foreach (var kv in layers) ls.Add(kv.Key + ":" + kv.Value);
                        Log("ugwall colliders in the scene: " + all + " (mesh colliders without a mesh " + meshNull + ", off / inactive " + off + "), by layer " + string.Join(" ", ls));
                    }
                    Check(false, "ugwall: no wall the game's ray finds (" + tried + " of " + cells.Count + " cells tried)");
                    return true;
                }
                case "ugbase":
                {
                    // ugbase [friend]: stand at the nearest (another player's) secret base entrance (UgFieldManager.SecretBases;
                    // the game enters within 1.75 units: SecretBaseModel.IsCollide) - A + Yes there goes in
                    bool friend = a.Length > 1 && a[1] == "friend";
                    var ug = global::Dpr.UnderGround.UgFieldManager.Instance;
                    if (ug == null || ug.SecretBases == null || Player == null) { Check(false, "ugbase: not in the Underground"); return true; }
                    global::Dpr.UnderGround.UgFieldManager.SecretBaseModel best = null; float bd = float.MaxValue;
                    foreach (var b in ug.SecretBases)
                    {
                        if (b == null || b.go == null || b.isFriends != friend) continue;
                        float d = Vector3.Distance(b.go.transform.position, Player.transform.position);
                        if (d < bd) { bd = d; best = b; }
                    }
                    if (best == null) { Check(false, "ugbase: no " + (friend ? "friend's " : "") + "base (" + ug.SecretBases.Count + " in all)"); return true; }
                    var c = best.go.transform.position;
                    var sides = new[] { new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(1, 0, 0), new Vector3(-1, 0, 0) };
                    foreach (var sd in sides)
                    {
                        if (global::Dpr.SubContents.Utils.isEnterbleAttribute(c + sd, global::Ug.MoveType.Fly) != global::Dpr.SubContents.Utils.MoveTypeResult.OK) continue;
                        // (entering goes through the same wall check as drilling - the ray must hit a wall block first: at the
                        //  block's face, 1.3 out; 0.9 was inside the block. The entrance takes the player within 1.75: IsCollide)
                        var at = c + sd * 1.3f;
                        Player.SetPositionDirect(new Vector3(at.x, Player.transform.position.y, at.z));
                        Player.SetYawAngleDirect(Mathf.Atan2(-sd.x, -sd.z) * Mathf.Rad2Deg);
                        Log("ugbase: at " + (friend ? "the friend's" : "my") + " base " + best.gridPos + " (station " + best.StationIndex + ") from " + at.ToString("F2"));
                        return true;
                    }
                    Check(false, "ugbase: no open side at base " + best.gridPos);
                    return true;
                }
                case "chat":
                case "chatraw":
                {
                    // chat <text...>: says a line (as the chat box's keyboard would; refused here when too fast - "chat!" ...
                    // expects that: chat refused <text>); chatraw sends past this side's rate check (the host's own limit test)
                    bool expectRefused = a.Length > 2 && a[1] == "refused";
                    string line = string.Join(" ", a, expectRefused ? 2 : 1, a.Length - (expectRefused ? 2 : 1));
                    bool sent = global::Udpr.Multiplayer.MpChat.Say(line, a[0] == "chatraw");
                    Check(sent != expectRefused, a[0] + (expectRefused ? ": refused here" : ": sent"));
                    return true;
                }
                case "chatexpect":
                {
                    // chatexpect <count> [text...]: this many lines from others (chat + feed events) so far; with text, the newest
                    // of them contains it (the test's own words - chat contents are never logged otherwise)
                    int got = 0; string newest = null;
                    foreach (var l in global::Udpr.Multiplayer.MpChat.Lines)
                        if (l.Kind == global::Udpr.Multiplayer.MpChat.LineKind.Chat || l.Kind == global::Udpr.Multiplayer.MpChat.LineKind.Event) { got++; newest = l.Name + ": " + l.Text; }
                    string want = a.Length > 2 ? string.Join(" ", a, 2, a.Length - 2) : null;
                    Check(got == I(a[1]) && (want == null || (newest != null && newest.Contains(want))), "chatexpect " + a[1] + (want != null ? " '" + want + "'" : "") + " (got " + got + (newest != null ? ", newest '" + newest + "'" : "") + ")");
                    return true;
                }
                case "chatmute":
                {
                    // chatmute <slot> on|off
                    global::Udpr.Multiplayer.MpChat.SetMuted((byte)I(a[1]), a.Length < 3 || a[2] != "off");
                    return true;
                }
                case "itemevolve":
                {
                    // itemevolve <slot 1..6> <item>: an evolution by an item started as the bag starts one (UIBag ITEMUSE_FLD_EVOLUTION);
                    // a FAIL unless it COMPLETES - B pressed during the demo must not cancel it (EvolveDemoTools: item evolutions)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    var situation = new global::Pml.PokePara.EvolveSituation();
                    global::poketool.poketool_evolution_util.SetupEvolveSituation(situation, false);
                    var param = new global::EvolveDemoTools.Param() { situation = situation, party = PlayerWork.playerParty, pp = pp };
                    ushort before = (ushort)pp.GetMonsNo();
                    bool started = global::EvolveDemoTools.DoEvolve(param, result =>
                        Check(result == global::Dpr.Demo.Demo_Evolve.Result.Complete, "itemevolve " + a[2] + ": " + before + " -> " + (ushort)pp.GetMonsNo() + " (" + result + ")"),
                        null, (global::Pml.ItemNo)I(a[2]));
                    // (itemevolve <slot> <item> 0: it must NOT start - an item route the National Dex options turn off)
                    bool expect = !(a.Length > 3 && a[3] == "0");
                    Check(started == expect, "itemevolve " + a[2] + ": the evolution " + (expect ? "starts" : "does not start"));
                    return true;
                }
                case "levelevolve":
                {
                    // levelevolve <slot 1..6> <species | 0>: the level-up evolution check run as after a level-up (EvolveDemoTools,
                    // no item); <species>: it must start and COMPLETE into that species; 0: it must not start (National Dex mod:
                    // Violet's methods - Gen9Evolve's walked steps, the move routes added from Violet)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    var situation = new global::Pml.PokePara.EvolveSituation();
                    global::poketool.poketool_evolution_util.SetupEvolveSituation(situation, false);
                    var param = new global::EvolveDemoTools.Param() { situation = situation, party = PlayerWork.playerParty, pp = pp };
                    ushort before = (ushort)pp.GetMonsNo();
                    int want = I(a[2]);
                    bool started = global::EvolveDemoTools.DoEvolve(param, result =>
                        Check(result == global::Dpr.Demo.Demo_Evolve.Result.Complete && (int)pp.GetMonsNo() == want,
                              "levelevolve " + a[1] + ": " + before + " -> " + (ushort)pp.GetMonsNo() + " (" + result + ", want " + want + ")"));
                    Check(started == (want != 0), "levelevolve " + a[1] + ": " + before + (want != 0 ? " evolves" : " does not evolve")
                          + " (steps " + global::Gen9Evolve.Steps(pp) + ")");
                    return true;
                }
                case "rnd":
                {
                    // the wild Pokemon randomizer (PcRandomizer):
                    //   rnd set <off|global|area> <degree> <keep stage 0|1> <legendaries 0|1> <seed hex> [statics gifts starters 0..2]
                    //       writes this game's randomizer.txt (as the start menu does)
                    //   rnd check            every species' replacement against the rules (fails on broken rules)
                    //   rnd roll <n>         n wild Pokemon rolled here the game's way (FieldEncount.PcRollSymbol -> LastProc): how many
                    //                        are this place's original table species (should be few)
                    //   rnd map <species>    its replacement here
                    switch (a[1])
                    {
                        case "set":
                        {
                            var st = new global::PcRandomizer.Settings
                            {
                                Mode = a[2] == "global" ? global::PcRandomizer.RMode.Global : a[2] == "area" ? global::PcRandomizer.RMode.Area : global::PcRandomizer.RMode.Off,
                                Degree = I(a[3]), KeepStage = a[4] == "1", Legendaries = a[5] == "1",
                                Seed = ulong.Parse(a[6], System.Globalization.NumberStyles.HexNumber),
                            };
                            if (a.Length > 9) { st.Statics = a[7] == "1"; st.Gifts = a[8] == "1"; st.Starters = (global::PcRandomizer.RStarters)I(a[9]); }
                            // [... wild% trainer% fully-evolved-level]
                            if (a.Length > 12) { st.WildLevelPct = I(a[10]); st.TrainerLevelPct = I(a[11]); st.FullyEvolvedLevel = I(a[12]); }
                            global::PcRandomizer.Write(global::PcPlatform.PcMods.Game, st);
                            Log("rnd set: " + global::PcRandomizer.Current.Describe() + " seed " + global::PcRandomizer.Current.Seed.ToString("X") + " -> " + global::PcRandomizer.FileOf(global::PcPlatform.PcMods.Game));
                            Check(global::PcRandomizer.Current.Mode == st.Mode, "rnd set " + a[2]);
                            return true;
                        }
                        case "check":
                        {
                            string rep = global::PcRandomizer.Audit((int)PlayerWork.zoneID, out bool ok);
                            Log("rnd check: " + rep);
                            Check(ok, "rnd check");
                            return true;
                        }
                        case "is":
                        {
                            // rnd is <off|global|area> [seed hex]: the randomizer in use (in a session: the host's)
                            var cur = global::PcRandomizer.Current;
                            var want = a[2] == "global" ? global::PcRandomizer.RMode.Global : a[2] == "area" ? global::PcRandomizer.RMode.Area : global::PcRandomizer.RMode.Off;
                            bool ok = cur.Mode == want && (a.Length < 4 || cur.Seed == ulong.Parse(a[3], System.Globalization.NumberStyles.HexNumber));
                            Check(ok, "rnd is " + a[2] + (a.Length > 3 ? " " + a[3] : "") + " (in use: " + cur.Describe() + ", seed " + cur.Seed.ToString("X")
                                + (global::PcRandomizer.InSession ? ", the session's" : ", this game's own") + ")");
                            return true;
                        }
                        case "trainer":
                        {
                            // rnd trainer <TrainerID>: the trainer's team made the game's way (TrainerSystem) - species and levels
                            var party = new global::Pml.PokeParty();
                            global::TrainerSystem.EncountTrainerPokeDataMake(party, null, (global::Dpr.Trainer.TrainerID)I(a[2]), null);
                            var sb = new System.Text.StringBuilder();
                            for (uint k = 0; k < party.GetMemberCount(); k++)
                            {
                                var pp = party.GetMemberPointer(k);
                                sb.Append(' ').Append((int)pp.GetMonsNo()).Append(" Lv").Append(pp.GetLevel());
                            }
                            Log("rnd trainer " + a[2] + ":" + sb);
                            Check(party.GetMemberCount() > 0, "rnd trainer " + a[2]);
                            return true;
                        }
                        case "final":
                        {
                            // rnd final <species> <level> [expect]: "fully evolved from level" for that Pokemon
                            int to = global::PcRandomizer.FullyEvolved(I(a[2]), I(a[3]));
                            Log("rnd final " + a[2] + " Lv" + a[3] + " -> " + to);
                            if (a.Length > 4) Check(to == I(a[4]), "rnd final " + a[2] + " Lv" + a[3] + " == " + a[4] + " (is " + to + ")");
                            return true;
                        }
                        case "stats":
                        {
                            // rnd stats <slot 1..6>: level and stats (No levels mode: PcNoLevels)
                            var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                            pp.RecalculateCalcData();
                            Log("rnd stats " + a[2] + ": #" + (int)pp.GetMonsNo() + " Lv" + pp.GetLevel() + " HP " + pp.GetMaxHp() + " Atk " + pp.GetPower(global::Pml.PokePara.PowerID.ATK)
                                + " Def " + pp.GetPower(global::Pml.PokePara.PowerID.DEF) + " Spe " + pp.GetPower(global::Pml.PokePara.PowerID.AGI)
                                + " | no levels " + global::PcNoLevels.On + " (badges " + global::PcNoLevels.Badges() + " -> Lv" + global::PcNoLevels.LevelFor(global::PcNoLevels.Badges()) + ")");
                            return true;
                        }
                        case "map":
                        {
                            int sp = I(a[2]);
                            Log("rnd map " + sp + " -> " + global::PcRandomizer.Wild(sp, (int)PlayerWork.zoneID) + " (static " + global::PcRandomizer.Static(sp, (int)PlayerWork.zoneID)
                                + ", starter " + global::PcRandomizer.Starter(sp) + ", egg " + global::PcRandomizer.Egg(sp, (int)PlayerWork.zoneID) + ")");
                            return true;
                        }
                        case "roll":
                        {
                            int n = I(a[2]);
                            var orig = new HashSet<int>();
                            var data = GameManager.GetFieldEncountData(PlayerWork.zoneID);
                            if (data != null && data.ground_mons != null) foreach (var m in data.ground_mons) orig.Add((int)m.monsNo & 0xFFFF);
                            var counts = new SortedDictionary<int, int>();
                            int got = 0, same = 0;
                            long lvSum = 0;
                            for (int k = 0; k < n; k++)
                            {
                                var er = global::Dpr.Field.FieldEncount.PcRollSymbol(false);
                                if (er == null) continue;
                                int sp = (int)er.Enemy[0] & 0xFFFF;
                                got++;
                                lvSum += er.Level[0];
                                if (orig.Contains(sp)) same++;
                                counts.TryGetValue(sp, out int c); counts[sp] = c + 1;
                            }
                            var sb = new System.Text.StringBuilder();
                            foreach (var kv in counts) sb.Append(' ').Append(kv.Key).Append('x').Append(kv.Value);
                            Log("rnd roll: " + got + " rolled, " + same + " of this place's own table species (" + orig.Count + " there), mean level " + (got > 0 ? (lvSum / (double)got).ToString("0.0") : "-") + ", " + counts.Count + " species:" + sb);
                            Check(got > 0 && (!global::PcRandomizer.On || same * 4 <= got), "rnd roll: mostly replaced (" + same + "/" + got + ")");
                            return true;
                        }
                    }
                    Check(false, "rnd: unknown " + a[1]);
                    return true;
                }
                case "cry":
                {
                    // cry <event name>: posts a cry event (the game's bank or the National Dex mod's NatDexVoice.bnk) on the sound
                    // manager and keeps its playing id for crypos; 0 = Wwise knows no such event (the bank is not loaded / lacks it)
                    var am = global::Audio.AudioManager.Instance;
                    s_cryDurMs = -1f; s_cryEnded = false;
                    s_cryId = global::AkSoundEngine.PostEvent(global::AkSoundEngine.GetIDFromString(a[1]), am.gameObject,
                        (uint)(global::AkCallbackType.AK_Duration | global::AkCallbackType.AK_EndOfEvent), (cookie, type, info) =>
                        {
                            if (type == global::AkCallbackType.AK_Duration) s_cryDurMs = (info as global::AkDurationCallbackInfo).fEstimatedDuration;
                            else if (type == global::AkCallbackType.AK_EndOfEvent) s_cryEnded = true;
                        }, null);
                    Log("cry " + a[1] + ": playing id " + s_cryId + ", " + NatDexCries.Bank + " loaded " + (am.FindAudioData(NatDexCries.Bank) != null));
                    Check(s_cryId != 0, "cry " + a[1] + " posted");
                    return true;
                }
                case "crypos":
                {
                    // crypos <min ms>: Wwise read the last cry's media - its duration callback gave at least <min ms> (the clip's
                    // length from the file's header; works with the test's muted output, where voices have no play position)
                    Log("crypos: duration " + s_cryDurMs.ToString("F0") + " ms, ended " + s_cryEnded);
                    Check(s_cryDurMs >= I(a[1]), "cry media read, duration >= " + a[1] + " ms");
                    return true;
                }
                case "fossil":
                {
                    // fossil <item> <species> [<dig item>]: the National Dex mod's Gen 5-8 fossils (fossils.py / NatDexFossils) - the
                    // museum's table revives <item> as <species>; with <dig item>: the Underground dig item maps to <item>, has its
                    // Underground name, and its wall / result art loads (the mod's NatDex/icons when the atlas lacks it)
                    var tf = typeof(global::Dpr.EvScript.EvDataManager).GetField("KasekiFukugenTable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    var table = tf.GetValue(null) as Dictionary<int, global::Pml.MonsNo>;
                    NatDexFossils.Extend(table);
                    int item = I(a[1]), want = I(a[2]);
                    int got = table != null && table.TryGetValue(item, out var mn) ? (int)mn : 0;
                    Log("fossil " + item + " revives #" + got + " (table " + (table != null ? table.Count : 0) + " fossils, mod " + NatDexFossils.On + ")");
                    bool ok = got == want;
                    if (a.Length > 3)
                    {
                        int ug = I(a[3]);
                        var row = global::Pml.Item.UgItemManager.Instance.GetUgItemData(ug);
                        string nm = global::Dpr.Message.MessageManager.Instance.GetNameMessageDataModel("dp_underground_name", ug)?.GetName();
                        bool wall = NatDexIcons.Get(string.Format("dig_dep_{0:D3}_0", ug)) != null || ug < 900;
                        bool res = NatDexIcons.Get(string.Format("dig_item_{0:D3}", ug)) != null || ug < 900;
                        Log("fossil dig item " + ug + ": row " + row.UgItemID + " -> item " + row.ItemTableID + ", name '" + nm + "', wall art " + wall + ", result art " + res);
                        ok &= row.UgItemID == ug && row.ItemTableID == item && !string.IsNullOrEmpty(nm) && wall && res;
                    }
                    Check(ok, "fossil " + item + " -> #" + want + (a.Length > 3 ? " (dig item " + a[3] + ")" : ""));
                    return true;
                }
                case "cutinfx":
                {
                    // cutinfx: the field-move cut-in's parts as they are now (2026-11-28, the URP cut-in shows only the Pokemon) - its
                    // phase, the Pokemon camera, the capture canvas / picture and EVERY renderer of its light-streak effect (also the
                    // ones no camera draws), with their layers
                    var cut = global::Dpr.EvScript.EvDataManager.Instanse.FieldWazaCutIn;
                    var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var comp = typeof(global::FieldWazaCutIn).GetField("Components", bf).GetValue(cut) as global::FieldWazaCutInComponents;
                    var fx = typeof(global::FieldWazaCutIn).GetField("Effect", bf).GetValue(cut) as global::Effect.EffectInstance;
                    Log("cutinfx: busy " + cut.IsBusy + " phase " + typeof(global::FieldWazaCutIn).GetField("Phase", bf).GetValue(cut) + " effect " + (fx != null && fx.gameObject != null ? fx.gameObject.name : "none"));
                    if (comp != null)
                    {
                        var pc = comp.PokemonCamera;
                        if (pc != null)
                            Log("  PokemonCamera '" + pc.name + "' active " + pc.isActiveAndEnabled + " depth " + pc.depth + " mask 0x" + pc.cullingMask.ToString("x8") + " clear " + pc.clearFlags
                                + " target " + (pc.targetTexture != null ? pc.targetTexture.name : "screen") + " urp " + (pc.GetComponent("UniversalAdditionalCameraData") is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData d ? d.renderType.ToString() : "-"));
                        var cv = comp.CaptureCanvas;
                        if (cv != null)
                        {
                            var canvas = cv.GetComponentInChildren<Canvas>(true);
                            Log("  CaptureCanvas active " + cv.gameObject.activeInHierarchy + (canvas != null ? " mode " + canvas.renderMode + " camera " + (canvas.worldCamera != null ? canvas.worldCamera.name : "-") + " plane " + canvas.planeDistance + " layer " + canvas.gameObject.layer + " order " + canvas.sortingOrder : ""));
                        }
                        var ri = comp.CaptureRenderImage;
                        if (ri != null)
                            Log("  CaptureRenderImage active " + ri.isActiveAndEnabled + " colour " + ri.color + " texture " + (ri.texture != null ? ri.texture.name + " " + ri.texture.width + "x" + ri.texture.height : "none") + " layer " + ri.gameObject.layer);
                        if (comp.Capture != null)
                            Log("  Capture on '" + comp.Capture.name + "' enabled " + comp.Capture.enabled + " camera " + (comp.Capture.GetComponent<Camera>() != null) + " picture " + (comp.Capture.RenderTexture != null ? comp.Capture.RenderTexture.IsCreated().ToString() : "none"));
                    }
                    if (fx != null)
                        foreach (var rend in fx.gameObject.GetComponentsInChildren<Renderer>(true))
                        {
                            var m = rend.sharedMaterial;
                            Log("  fx '" + rend.name + "' " + rend.GetType().Name + " layer " + rend.gameObject.layer + " (" + LayerMask.LayerToName(rend.gameObject.layer) + ") active " + rend.gameObject.activeInHierarchy
                                + " enabled " + rend.enabled + " visible " + rend.isVisible + " shader " + (m != null && m.shader != null ? m.shader.name + " supported " + m.shader.isSupported : "-") + " queue " + (m != null ? m.renderQueue : -1)
                                + " at " + rend.bounds.center + " size " + rend.bounds.size);
                        }
                    return true;
                }
                case "icon":
                {
                    // icon <slot 1..6> [own]: the box / party icon UIManager picks for that Pokemon (National Dex mod, ui_rows.py):
                    // the icon row must be the Pokemon's own (not the egg row 0 the lookup falls back to) and its sprite must
                    // load; "own": a shiny one must come from the mod's NatDex/icons (a true recolour), else from the atlas.
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    bool egg = pp.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                    int uid = global::GameData.DataManager.GetUniqueID(pp);
                    var row = global::Dpr.UI.UIManager.Instance.GetPokemonIconData(pp.GetMonsNo(), pp.GetFormNo(), pp.GetSex(), pp.GetRareType(), egg);
                    var sp = global::Dpr.UI.UIManager.Instance.LoadSpritePokemonDirect(pp.GetMonsNo(), pp.GetFormNo(), pp.GetSex(), pp.GetRareType(), egg);
                    bool own = sp != null && sp.texture != null && sp.texture.name == row.AssetName && NatDexIcons.Get(row.AssetName) == sp;
                    Log("icon " + a[1] + ": #" + (int)pp.GetMonsNo() + " form " + pp.GetFormNo() + " " + pp.GetSex() + " " + pp.GetRareType() + " id " + uid + " -> row " + row.UniqueID + " " + row.AssetName
                        + " sprite " + (sp != null ? sp.name + " " + sp.rect.width + "x" + sp.rect.height : "NONE") + (own ? " (the mod's own)" : " (atlas)")
                        + " | footprint " + global::Dpr.UI.UIManager.Instance.GetAshiatoIconData(pp.GetMonsNo(), pp.GetFormNo(), pp.GetSex(), pp.GetRareType(), egg).UniqueID);
                    bool wantOwn = a.Length > 2 && a[2] == "own";
                    Check(row.UniqueID == uid && sp != null && (!wantOwn || own), "icon " + a[1] + " #" + (int)pp.GetMonsNo() + "/" + pp.GetFormNo() + " row " + row.UniqueID + " == " + uid + (wantOwn ? ", the mod's shiny icon" : ""));
                    return true;
                }
                case "demo":
                {
                    // demo hatch <slot 1..6> | trade <slot given> <slot received> | fame | gift <slot>: the scene of an egg hatching, a trade, the
                    // Hall of Fame (the whole party) or a Mystery Gift with Pokemon of the party; nothing else happens to them
                    Pml.PokePara.PokemonParam Member(int i) => PlayerWork.playerParty.GetMemberPointer((uint)(I(a[i]) - 1));
                    global::Dpr.Demo.DemoBase demo = null;
                    if (a[1] == "hatch") demo = new global::Dpr.Demo.Demo_Hatch(Member(2));
                    else if (a[1] == "fame") demo = new global::Dpr.Demo.Demo_HallOfFame();
                    else if (a[1] == "gift") demo = new global::Dpr.Demo.Demo_MysteryGift { gift_Pokemon = Member(2), isGetMons = true };
                    else if (a[1] == "trade")
                    {
                        var trade = new global::Dpr.Demo.Demo_Trade { MyPokeParam_Copy = Member(2), FriendPokeParam_Copy = Member(3) };
                        trade.SetParam((int)PlayerWork.playerStatus.id, 1, "Lustre", false, PlayerWork.msgLangID);
                        demo = trade;
                    }
                    Check(demo != null, "demo " + a[1]);
                    if (demo != null)
                    {
                        demo.OnEndDemo = () => Probe("demo_end");
                        FieldCanvas.PlayDemo(demo, true);
                    }
                    return true;
                }
                case "tradeevolve":
                {
                    // tradeevolve <slot 1..6> <species | 0> [<pair species> [<held item>]]: the trade evolution check as a trade runs it
                    // on the received Pokemon (CanEvolveByTrade with the Pokemon given in return, then Evolve) - <species>: it must
                    // evolve into that; 0: it must not. The held item (0 = none) is set first; the log shows it after (a trade
                    // evolution holding an item uses it up). National Dex mod: NatDexEvolveOptions' "Trade evolutions" option.
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    int want = I(a[2]);
                    global::Pml.PokePara.PokemonParam pair = a.Length > 3
                        ? new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[3]), 30, (ulong)UnityEngine.Random.Range(1, int.MaxValue)) : null;
                    if (a.Length > 4) pp.SetItem((ushort)I(a[4]));
                    ushort before = (ushort)pp.GetMonsNo();
                    var next = global::Pml.MonsNo.NULL; uint root = 0;
                    bool can = pp.CanEvolveByTrade(pair, ref next, ref root);
                    if (can) pp.Evolve(next, root);
                    Check(want == 0 ? !can : can && (int)pp.GetMonsNo() == want,
                          "tradeevolve " + a[1] + ": " + before + " -> " + (ushort)pp.GetMonsNo() + " (want " + want + ", route " + root
                          + ", held item now " + pp.GetItem() + ", option " + PcGameOptions.Get("natdex.trade") + ")");
                    return true;
                }
                case "ugpool":
                {
                    // ugpool <randmark>: the hideaway's pool as loaded (UgResManager, in the Underground): every entry
                    // "species/version/zukanflag" and, for #494+, its UgPokemonData "t<type1>,<type2> s<size> m<movetype>"
                    var enc = global::UgResManager.GetUgEncount(I(a[1]));
                    var sb = new System.Text.StringBuilder();
                    int n = 0;
                    foreach (var e in enc.table)
                    {
                        n++;
                        sb.Append(' ').Append((int)e.monsno).Append('/').Append(e.version).Append('/').Append(e.zukanflag);
                        if ((int)e.monsno >= 494)
                        {
                            var d = global::UgResManager.GetUgPokeData((global::Pml.MonsNo)e.monsno);
                            sb.Append(d == null ? "[no data]" : "[t" + d.type1ID + "," + d.type2ID + " s" + (int)d.size + " m" + (int)d.movetype + "]");
                        }
                    }
                    Log("ugpool " + a[1] + ": " + n + " entries:" + sb);
                    Check(n > 0, "ugpool " + a[1] + " loaded");
                    return true;
                }
                case "ugstatues":
                {
                    // ugstatues <type> <n> [<type> <n>] | off: what the statues of the effective Secret Base add to each type's rate, set by hand
                    // (StatueBuff; in the Underground, until the Secret Base is entered or changed)
                    var add = global::Dpr.UnderGround.UgFieldManager.Instance.statueBuff.AddTypeKakurituDic;
                    add.Clear();
                    for (int k = 1; k + 1 < a.Length; k += 2) add[I(a[k])] = I(a[k + 1]);
                    Log(string.Join(" ", a));
                    return true;
                }
                case "ugplace":
                {
                    // ugplace <species> <form> shiny|plain <dx> <dz>: a Pokemon stands in the hideaway the player is in, so far from
                    // the player, made as the hideaway's own are (UgMainProc.CreatePoke, then the assets asked for)
                    var pp = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[1]), 30, (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    if (I(a[2]) > 0) pp.ChangeFormNo((ushort)I(a[2]));
                    if (a[3] == "shiny") pp.SetRare();
                    var ug = global::FieldManager.Instance.GetUgMainProc();
                    Check(ug != null && pp.IsRare() == (a[3] == "shiny"), "ugplace " + a[1] + " " + a[3] + ", option ugshiny " + PcGameOptions.On("ugshiny"));
                    if (ug == null) return true;
                    ug.CreatePoke(pp, EntityManager.activeFieldPlayer.transform.position + new Vector3(F(a[4]), 0f, F(a[5])));
                    SmartPoint.AssetAssistant.Sequencer.Start(ug.CreateObject());
                    return true;
                }
                case "uglottery":
                {
                    // uglottery <randmark> <times> [natdex] [seed=<n>] [keep=<name>] [same=<name>] [statues=<points>]: the hideaway lottery run <times>
                    // times (UgPokeLottery.DoLottery, in the Underground); logs how often each species came up. natdex: the National Pokedex
                    // flag on first (story step 6). seed: the random numbers start from n; keep / same: remembers every Pokemon drawn, or
                    // compares with a remembered run. statues: each statue type's part of the draw is what the rates say (Lumi.StatueTypes'
                    // rule worked out here again), within so many points of a hundred.
                    if (a.Length > 3 && a[3] == "natdex") global::ZukanWork.ZenkokuON();
                    if (Opt(a, "seed=") != null) UnityEngine.Random.InitState(I(Opt(a, "seed=")));
                    var counts = new SortedDictionary<int, int>();
                    var drawn = new System.Text.StringBuilder();
                    var ofType = new int[18];
                    int total = 0, slots = 0;
                    global::Dpr.UnderGround.UgPokeLottery last = null;
                    for (int k = 0; k < I(a[2]); k++)
                        foreach (var s in (last = new global::Dpr.UnderGround.UgPokeLottery()).DoLottery(I(a[1])))
                        {
                            if (s.param == null) continue;
                            int sp = (int)s.param.GetMonsNo();
                            drawn.Append(sp).Append('.').Append(s.param.GetFormNo()).Append('.').Append(s.param.GetLevel()).Append('.').Append(s.param.GetPersonalRnd()).Append(' ');
                            if (s.type != global::Pml.PokeType.NULL)            // (not the rare one that comes on top)
                            {
                                slots++;
                                int t1 = (int)s.param.GetType1(), t2 = (int)s.param.GetType2();
                                ofType[t1]++; if (t2 != t1) ofType[t2]++;
                            }
                            counts.TryGetValue(sp, out int c); counts[sp] = c + 1; total++;
                        }
                    var sb = new System.Text.StringBuilder();
                    int newer = 0;
                    foreach (var kv in counts) { sb.Append(' ').Append(kv.Key).Append('x').Append(kv.Value); if (kv.Key >= 494) newer += kv.Value; }
                    Log("uglottery " + a[1] + ": " + total + " Pokemon, " + newer + " of #494+:" + sb);
                    Check(total > 0, "uglottery " + a[1] + " drew Pokemon");
                    if (Opt(a, "keep=") != null) lotteries[Opt(a, "keep=")] = drawn.ToString();
                    if (Opt(a, "same=") != null) Check(lotteries.TryGetValue(Opt(a, "same="), out string had) && had == drawn.ToString(), "uglottery " + a[1] + ": the same " + total + " Pokemon as " + Opt(a, "same="));
                    if (Opt(a, "statues=") != null)
                    {
                        var list = last.GetEnablePokes(last.GetVersionNo(), last.GetStoryNo());
                        var have = new int[18];
                        foreach (var e in list) { var (t1, t2) = global::Lumi.StatueTypes.TypesOf((uint)e.monsno); have[t1]++; if (t2 != t1) have[t2]++; }
                        var add = global::Dpr.UnderGround.UgFieldManager.Instance.statueBuff.AddTypeKakurituDic;
                        double rates = 0, statues = 0;
                        for (int k = 0; k < 18; k++) if (have[k] > 0) { rates += last.randMarkData.typerate[k]; if (add.TryGetValue(k, out int n)) statues += n; }
                        foreach (var kv in add)
                        {
                            // (with one statue type; with more a Pokemon can have both, and the part is at least this)
                            double want = have[kv.Key] == 0 ? 0 : 100 * (rates * have[kv.Key] / list.Length + kv.Value) / (rates + statues), got = 100.0 * ofType[kv.Key] / slots;
                            bool good = add.Count == 1 ? Math.Abs(got - want) <= F(Opt(a, "statues=")) : got >= want - F(Opt(a, "statues="));
                            Check(good, "uglottery " + a[1] + ": type " + kv.Key + " +" + kv.Value + ": " + got.ToString("F1") + "% of " + slots + ", by the rates " + want.ToString("F1") + "% ("
                                + have[kv.Key] + " of " + list.Length + " in the list, " + (100.0 * have[kv.Key] / list.Length).ToString("F1") + "% without)");
                        }
                    }
                    return true;
                }
                case "setsteps":
                {
                    // setsteps <slot 1..6> <n>: that Pokemon's steps walked as the partner (Gen9Evolve)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[1]) - 1));
                    global::Gen9Evolve.SetSteps(pp, I(a[2]));
                    Log("setsteps " + a[1] + " = " + global::Gen9Evolve.Steps(pp));
                    return true;
                }
                case "findui":
                {
                    // findui <TypeName>: every object with that component (inactive ones too), with its path - e.g. the battle's
                    // dormant BUISituation
                    var type = typeof(global::Dpr.Battle.View.UI.BattleViewUICanvasBase).Assembly.GetType(a[1]) ?? Type.GetType(a[1]);
                    if (type == null) { Check(false, "findui: no type " + a[1]); return true; }
                    var found = UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include);
                    foreach (var o in found)
                    {
                        var c = o as Component; var tr = c != null ? c.transform : null; string path = "";
                        for (var x = tr; x != null; x = x.parent) path = "/" + x.name + path;
                        Log("findui " + a[1] + ": " + path + (c != null && c.gameObject.activeInHierarchy ? " (active)" : " (inactive)"));
                    }
                    Check(found.Length > 0, "findui " + a[1] + ": " + found.Length + " found");
                    return true;
                }
                case "ridebike":
                {
                    // ridebike [expect bicycle|map]: gets on (or off) the bike as the bike button does (FieldManager.RidBicycle);
                    // with "expect", checks the field music then playing: the cycling theme or the area's
                    FieldManager.Instance.RidBicycle(null);
                    uint now = PlayerWork.SystemData.fd_bgmEvnet;          // (the field music last set - FieldManager.SetBgmEvent)
                    bool bike = now == AK.EVENTS.BICYCLE;
                    Log("ridebike: on the bike " + PlayerWork.IsFormBicycle() + ", music " + (bike ? "bicycle" : "the area's (" + now + ")"));
                    if (a.Length > 2 && a[1] == "expect") Check(bike == (a[2] == "bicycle"), "ridebike: music " + a[2]);
                    return true;
                }
                case "tpnpc":
                {
                    // tpnpc: the player stands 1.6 units on the +x world side of the nearest person (stick right then walks into them)
                    var me = EntityManager.activeFieldPlayer;
                    FieldCharacterEntity best = null; float bd = float.MaxValue;
                    foreach (var e in UnityEngine.Object.FindObjectsByType<FieldCharacterEntity>())
                    {
                        if (e == me || !e.gameObject.activeInHierarchy || e is FieldPlayerEntity) continue;
                        if (e is FieldObjectEntity fo && (fo.IsIgnorePlayerCollision || fo.EventParams.Sit || fo.EventParams.isNoPlayerHit)) continue;
                        float d = (e.worldPosition - me.worldPosition).sqrMagnitude;
                        if (d < bd) { bd = d; best = e; }
                    }
                    Check(best != null, "tpnpc: a person nearby");
                    if (best == null) return true;
                    me.SetPositionDirect(best.worldPosition + new Vector3(1.6f, 0f, 0f));
                    Log("tpnpc: next to " + best.name + " @" + best.worldPosition.ToString("F1"));
                    return true;
                }
                case "timepenalty":
                {
                    // timepenalty on|off: the save's clock-change penalty (SystemData.PenaltyTime.saveCount), as a clock change sets it
                    var sd = PlayerWork.SystemData;
                    sd.PenaltyTime.saveCount = a.Length > 1 && a[1] == "off" ? 0u : 1u;
                    PlayerWork.SystemData = sd;
                    Log("timepenalty: saveCount " + sd.PenaltyTime.saveCount + ", IsPenalty " + SystemTimeWork.IsPenalty());
                    return true;
                }
                case "battlestate":
                {
                    // battlestate: each front battler - real species / level / HP, and whether it wears a disguise (Illusion: the
                    // Pokemon it appears as)
                    var vs = global::Dpr.Battle.View.BattleViewCore.Instance != null ? global::Dpr.Battle.View.BattleViewCore.Instance.ViewSystem : null;
                    if (vs == null) { Log("battlestate: no battle"); return true; }
                    for (int vp = 0; vp < 4; vp++)
                    {
                        var bpp = vs.GetBattlePokeParam((global::Dpr.Battle.Logic.BtlvPos)vp);
                        if (bpp == null) continue;
                        Log("battlestate: pos " + vp + " mons " + bpp.GetMonsNo() + " lv " + bpp.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_LEVEL)
                            + " hp " + bpp.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_HP) + (bpp.IsFakeEnable() ? " disguised as poke " + bpp.GetFakeTargetPokeID() : ""));
                    }
                    return true;
                }
                case "partner":
                {
                    // partner <party slot 0..5>: that Pokemon walks with the player (as the party menu's "walk together" sets it)
                    var fw = FieldManager.fwMng;
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)I(a[1]));
                    Check(fw != null && pp != null && fw.IsPokeParaOK(pp), "partner " + a[1]);
                    if (fw == null || pp == null) return true;
                    // (as the party menu: the one that is out goes first, else the new one keeps its model)
                    if (fw.GetPartnerPokeController() != null) fw.Destroy(true);
                    fw.SetPartnerPoke(pp);
                    fw.CreateTurearuki();
                    return true;
                }
                case "ruletweak":
                {
                    // ruletweak atk <species> <form> <value> | drop <species> | power <move> <value> | off: this game's own tables as another import
                    // would have them (link tests of MpTeamCheck / MpTrade, one side only); off puts everything back
                    if (a[1] == "off") { for (int i = ruleTweaks.Count - 1; i >= 0; i--) ruleTweaks[i](); ruleTweaks.Clear(); Log("ruletweak off"); return true; }
                    if (a[1] == "power")
                    {
                        var w = global::Pml.WazaData.WazaDataSystem.s_wazaTable.Waza[I(a[2])]; byte old = w.power;
                        ruleTweaks.Add(() => w.power = old); w.power = (byte)I(a[3]);
                    }
                    else
                    {
                        var d = global::Pml.Personal.PersonalSystem.GetPersonalData((global::Pml.MonsNo)I(a[2]), (ushort)(a[1] == "atk" ? I(a[3]) : 0));
                        if (a[1] == "atk") { byte old = d.basic_atk; ruleTweaks.Add(() => d.basic_atk = old); d.basic_atk = (byte)I(a[4]); }
                        else { bool old = d.valid_flag; ruleTweaks.Add(() => d.valid_flag = old); d.valid_flag = false; }
                    }
                    Log(string.Join(" ", a));
                    return true;
                }
                case "mpinvite":
                {
                    // mpinvite trade|battle [<slot>|refused]: invites the other player (the only other one by default) as the talk menu
                    // does - the waiting message stays up until the answer; "refused" expects the invite not to be sent
                    // (mpinvite battle single|double [<slot>|refused])
                    var kind = a[1] == "battle" ? global::Udpr.Multiplayer.MpDeal.Kind.Battle : a[1] == "team" ? global::Udpr.Multiplayer.MpDeal.Kind.Team : global::Udpr.Multiplayer.MpDeal.Kind.Trade;
                    var mode = global::Udpr.Multiplayer.MpDeal.Mode.None;
                    if (kind == global::Udpr.Multiplayer.MpDeal.Kind.Battle)
                    {
                        mode = a.Length > 2 && a[2] == "double" ? global::Udpr.Multiplayer.MpDeal.Mode.Double : global::Udpr.Multiplayer.MpDeal.Mode.Single;
                        if (a.Length > 2 && (a[2] == "single" || a[2] == "double")) a = Array.FindAll(a, x => x != "single" && x != "double");
                    }
                    int slot = -1;
                    if (a.Length > 2 && a[2] != "refused") slot = I(a[2]);
                    else foreach (var kv in global::Udpr.Multiplayer.MpWorld.Peers) { slot = kv.Key; break; }
                    bool sent = slot >= 0 && global::Udpr.Multiplayer.MpTalk.Invite(kind, (byte)slot, mode);
                    bool wantRefused = a.Length > 2 && a[2] == "refused";
                    Check(sent != wantRefused, "mpinvite " + a[1] + " #" + slot + (wantRefused ? ": not sent" : ": sent"));
                    return true;
                }
                case "mpreply":
                {
                    // mpreply yes|no: answers the waiting invite as the Multiplayer menu's Players-page row does (MpTalk.Choose: a yes is sent in the field);
                    // mpreply talk: opens the box that A in front of the inviter opens
                    if (a[1] == "talk") { Check(global::Udpr.Multiplayer.MpTalk.TestAsked(), "mpreply talk"); return true; }
                    Check(global::Udpr.Multiplayer.MpTalk.TestAnswer(a[1] == "yes"), "mpreply " + a[1]);
                    return true;
                }
                case "talkwords":
                    TalkWords(a);
                    return true;
                case "mptrade":
                {
                    // mptrade pick party <0..5> | pick box <tray> <pos> | agree | reselect | confirm | quit | state [timeout=<s>]: the trade
                    // box's choices, made as soon as the box is ready for them (a message the box shows first is closed, as A would)
                    var box = global::Udpr.Multiplayer.MpTrade.Box;
                    bool ok = false;
                    switch (a[1])
                    {
                        case "pick": ok = box != null && (a[2] == "party" ? box.PcTestPick(-1, I(a[3])) : box.PcTestPick(I(a[3]), I(a[4]))); break;
                        case "agree": ok = box != null && box.PcTestDecide(true); break;
                        case "reselect": ok = box != null && box.PcTestDecide(false); break;
                        case "confirm": ok = box != null && (box.PcTestConfirm() || box.TradePhase >= global::Dpr.UI.BoxWindow.NetTradePhase.Complete); break;   // (its OK closes by itself after 7 s)
                        case "quit": ok = box != null && box.PcTestQuit(); break;
                        case "state": ok = true; break;
                    }
                    if (ok || t >= r.timeout) Log("mptrade " + a[1] + ": " + global::Udpr.Multiplayer.MpTrade.Describe());
                    return Wait(ok, t, r.timeout, "mptrade " + a[1]);
                }
                case "emote":
                {
                    // emote <0..11> [refused]: an emote as the list sends it (refused: too soon after the last); emote raw <byte...>: a frame past this
                    // side's checks; emote seen <count> [number]: so many of the others' were shown here (the last one was that)
                    if (a[1] == "raw")
                    {
                        var frame = new byte[a.Length - 2];
                        for (int i = 0; i < frame.Length; i++) frame[i] = (byte)I(a[i + 2]);
                        global::Udpr.Multiplayer.MpEmote.TestSendRaw(frame);
                    }
                    else if (a[1] == "seen")
                        Check(global::Udpr.Multiplayer.MpEmote.Shown == I(a[2]) && (a.Length < 4 || global::Udpr.Multiplayer.MpEmote.LastShown == I(a[3])),
                            "emote seen " + a[2] + " (got " + global::Udpr.Multiplayer.MpEmote.Shown + ", the last " + global::Udpr.Multiplayer.MpEmote.LastShown + ")");
                    else Check(global::Udpr.Multiplayer.MpEmote.Send(I(a[1])) != (a.Length > 2 && a[2] == "refused"), string.Join(" ", a));
                    return true;
                }
                case "chatmuted":
                {
                    // chatmuted <slot> yes|no: whether this player muted that slot (the Multiplayer menu's Players page)
                    bool want = a.Length < 3 || a[2] != "no";
                    Check(global::Udpr.Multiplayer.MpChat.IsMuted((byte)I(a[1])) == want, "chatmuted " + a[1] + " " + (want ? "yes" : "no"));
                    return true;
                }
                case "feedtell":
                {
                    // feedtell caught|evolved|hatched <species>: a feed event as the game's hooks send it
                    var kind = a[1] == "evolved" ? global::Udpr.Multiplayer.MpChat.EventKind.Evolved : a[1] == "hatched" ? global::Udpr.Multiplayer.MpChat.EventKind.Hatched : global::Udpr.Multiplayer.MpChat.EventKind.Caught;
                    global::Udpr.Multiplayer.MpChat.Tell(kind, I(a[2]));
                    return true;
                }
                case "worldstate":
                {
                    // worldstate [avatars N | map N | followers N]: the other players' world presence, one line each (MpWorld + MpWorldAvatars); with
                    // "avatars N", checks that N avatars stand in this area
                    foreach (var line in global::Udpr.Multiplayer.MpWorldAvatars.Describe()) Log("worldstate: " + line);
                    global::Udpr.Multiplayer.MpTownmap.MyCell(out var wcx, out var wcy);
                    Log("worldstate: " + global::Udpr.Multiplayer.MpWorldAvatars.Shown + " avatar(s) shown, " + global::Udpr.Multiplayer.MpTownmap.Shown + " on the Town Map, my map cell " + wcx + "," + wcy + ", wardrobe " + global::Udpr.Multiplayer.MpWardrobe.Count
                        + ", my look " + global::Udpr.Multiplayer.MpWardrobe.MyLook() + " (" + global::Udpr.Multiplayer.MpWardrobe.MyCharacter() + "), refused " + global::Udpr.Multiplayer.MpWorld.Refused);
                    if (a.Length > 2 && a[1] == "followers")
                        Check(global::Udpr.Multiplayer.MpWorldAvatars.FollowersShown == int.Parse(a[2], CultureInfo.InvariantCulture), "worldstate: " + a[2] + " other players' Pokemon out");
                    if (a.Length > 2 && a[1] == "map")
                        Check(global::Udpr.Multiplayer.MpTownmap.Shown == int.Parse(a[2], CultureInfo.InvariantCulture), "worldstate: " + a[2] + " player(s) on the Town Map");
                    if (a.Length > 2 && a[1] == "avatars")
                        Check(global::Udpr.Multiplayer.MpWorldAvatars.Shown == int.Parse(a[2], CultureInfo.InvariantCulture), "worldstate: " + a[2] + " avatar(s) shown");
                    return true;
                }
                case "contestinfo":
                {
                    // contestinfo: the contest's section, the BGM's play position, the dance's end conditions (link contest tests)
                    var cc = UnityEngine.Object.FindAnyObjectByType<global::Dpr.Contest.ContestController>();
                    if (cc == null) { Log("contestinfo: no ContestController"); return true; }
                    var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                    object F(object o, string n) { var f = o?.GetType().GetField(n, bf); return f?.GetValue(o); }
                    var view = F(cc, "contestViewSystem") as global::Dpr.Contest.ContestViewSystem;
                    var dance = F(cc, "danceSection");
                    var sp = global::Dpr.Contest.ContestSoundPlayer.player;
                    Log("contestinfo: section " + F(cc, "currentSectionID") + " -> " + F(cc, "nextSectionID")
                        + ", multi " + global::Dpr.Contest.ContestWork.IsMultiMode
                        + ", bgm " + (sp != null ? sp.GetBGMPlayPosition().ToString("0.00", CultureInfo.InvariantCulture) + " s playing " + sp.PlayingMusic : "no player")
                        + ", view end " + (view != null ? view.IsEnd.ToString() : "?")
                        + ", dance finished " + F(dance, "isFinishDance") + " active " + F(dance, "active")
                        + ", " + (1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)).ToString("0", CultureInfo.InvariantCulture) + " fps");
                    return true;
                }
                case "evjump":
                {
                    // evjump <label>: run an event-script label as if an NPC or trigger had started it (EvDataManager.JumpLabel, as
                    // the game's own UI does - RetireSafari). Every script's labels are loaded, but a label that changes the map or
                    // talks to an object expects its zone: warp there first.
                    var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                    string label = a.Length > 1 ? a[1] : "";
                    Check(ev != null && ev.JumpLabel(label, null), "evjump " + label);
                    return true;
                }
                case "advanceto":
                {
                    // advanceto <words> [timeout=<s>]: tap A every 1.5 s (dialogue moves on) until a text on screen contains the
                    // words - checked before each tap, so the tap never goes past it
                    var words = new List<string>();
                    for (int i = 1; i < a.Length; i++) if (!a[i].StartsWith("timeout=", StringComparison.Ordinal)) words.Add(a[i]);
                    string want = string.Join(" ", words);
                    foreach (var txt in ScreenTexts())
                        if (txt.IndexOf(want, StringComparison.Ordinal) >= 0)
                        {
                            Log("advanceto '" + want + "': on screen after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                            return true;
                        }
                    if (t >= r.timeout) { Check(false, "advanceto '" + want + "' timed out after " + r.timeout + " s | on screen: " + string.Join(" | ", ScreenTexts())); return true; }
                    if (t % 1.5f < 0.1f) buttons |= global::nn.hid.NpadButton.A;
                    return false;
                }
                case "waittext":
                {
                    // waittext <words> [timeout=<s>]: until a text on screen contains the words (ScreenTexts, as logtext lists them)
                    var words = new List<string>();
                    for (int i = 1; i < a.Length; i++) if (!a[i].StartsWith("timeout=", StringComparison.Ordinal)) words.Add(a[i]);
                    string want = string.Join(" ", words);
                    bool seen = false;
                    foreach (var txt in ScreenTexts()) if (txt.IndexOf(want, StringComparison.Ordinal) >= 0) { seen = true; break; }
                    if (seen) Log("waittext '" + want + "': on screen after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                    return Wait(seen, t, r.timeout, "waittext '" + want + "'");
                }
                case "gotoopc":
                {
                    // gotoopc [timeout]: walk to the tile south of the other player's avatar (OpcController) - then "press Up" faces
                    // them; the walk itself is the goto step (this step becomes it)
                    global::OpcController other = null;
                    foreach (var o in UnityEngine.Object.FindObjectsByType<global::OpcController>())
                        if (o != null && o.isActiveAndEnabled) { other = o; break; }
                    if (other == null) return Wait(false, t, a.Length > 1 ? F(a[1]) : 30f, "gotoopc: no other player shown");
                    // (the field grid: x = -world x, y = world z - PcTest's State() shows both)
                    int gx = Mathf.RoundToInt(-other.transform.position.x), gy = Mathf.RoundToInt(other.transform.position.z) + 1;
                    Log("gotoopc: the other player at " + other.transform.position.ToString("F1") + " -> goto " + gx + " " + gy);
                    r.op = "goto";
                    r.t = new[] { "goto", gx.ToString(CultureInfo.InvariantCulture), gy.ToString(CultureInfo.InvariantCulture), a.Length > 1 ? a[1] : "30" };
                    r.timeout = a.Length > 1 ? F(a[1]) : 30f;
                    return false;
                }
                case "uitexdump":
                {
                    if (a.Length < 3) { Check(false, "uitexdump needs <under> <outdir>"); return true; }
                    string under = a[1], dir = a[2];
                    System.IO.Directory.CreateDirectory(dir);
                    var seen = new HashSet<Texture>();
                    var list = new System.Text.StringBuilder();
                    foreach (var g in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Graphic>())
                    {
                        bool inside = false;
                        for (var tr = g.transform; tr != null; tr = tr.parent)
                            if (tr.name.IndexOf(under, StringComparison.OrdinalIgnoreCase) >= 0) { inside = true; break; }
                        if (!inside) continue;
                        Texture tex = g is UnityEngine.UI.Image im && im.sprite != null ? im.sprite.texture : (g as UnityEngine.UI.RawImage)?.texture;
                        if (tex == null || !seen.Add(tex)) continue;
                        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                        Graphics.Blit(tex, rt);
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        var t2 = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                        t2.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); t2.Apply(false);
                        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                        string safe = System.Text.RegularExpressions.Regex.Replace(tex.name, "[^A-Za-z0-9_.-]", "_");
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, safe + "_" + tex.width + "x" + tex.height + ".png"), t2.EncodeToPNG());
                        UnityEngine.Object.Destroy(t2);
                        list.Append(safe).Append('\t').Append(tex.width).Append('x').Append(tex.height).Append('\t').Append(g.name).Append('\n');
                    }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "textures.txt"), list.ToString());
                    Log("uitexdump: " + seen.Count + " textures under '" + under + "' -> " + dir);
                    Check(seen.Count > 0, "uitexdump " + under);
                    return true;
                }
                case "faceopc":
                {
                    // faceopc: stand exactly one unit south of the other player's avatar, facing it (the Union Room talks within
                    // OnlinePlayerCharacter.talkDistance = 1.0 of the avatar's own position, which a walk does not hit exactly)
                    global::OpcController other = null;
                    foreach (var o in UnityEngine.Object.FindObjectsByType<global::OpcController>())
                        if (o != null && o.isActiveAndEnabled) { other = o; break; }
                    if (other == null || Player == null) { Check(false, "faceopc: no other player shown"); return true; }
                    var at = other.transform.position;
                    Player.SetPositionDirect(new Vector3(at.x, Player.transform.position.y, at.z + 0.98f));
                    Player.SetYawAngleDirect(180f);
                    Log("faceopc: at " + Player.transform.position.ToString("F2") + ", the other player at " + at.ToString("F2")
                        + ", distance " + Vector3.Distance(Player.worldPosition, at).ToString("F2"));
                    return true;
                }
                case "unionstate":
                {
                    // the game's room as MpRooms sees it, and the other players shown here (OpcController)
                    var st = new List<string>();
                    foreach (var x in Udpr.Multiplayer.MpRooms.Stations) st.Add(x.Index + (x == Udpr.Multiplayer.MpRooms.Me ? "*" : "") + (x == Udpr.Multiplayer.MpRooms.Owner ? "o" : ""));
                    int others = 0;
                    var desc = new List<string>();
                    foreach (var o in UnityEngine.Object.FindObjectsByType<global::OpcController>())
                    {
                        if (o == null) continue;
                        if (o.isActiveAndEnabled) others++;
                        int shown = 0, all = 0;
                        foreach (var rr in o.GetComponentsInChildren<Renderer>(true)) { all++; if (rr.enabled && rr.gameObject.activeInHierarchy) shown++; }
                        float dist = Player != null ? Vector3.Distance(Player.worldPosition, o.transform.position) : -1f;
                        desc.Add(o.GetType().Name + " " + o.name + " at " + o.transform.position.ToString("F2") + (o.gameObject.activeInHierarchy ? "" : " (inactive)") + " renderers " + shown + "/" + all
                            + " distance " + dist.ToString("F2") + " state " + o.GetOpcOnlineState() + (o.IsCanTalkState() ? " talkable" : " not talkable"));
                    }
                    Log("unionstate: traffic " + Udpr.Multiplayer.MpRooms.Traffic + " | " + string.Join("; ", desc));
                    Log("unionstate: zone " + PlayerWork.zoneID + ", room " + (Udpr.Multiplayer.MpRooms.InRoom ? Udpr.Multiplayer.MpRooms.RoomId.ToString() : "none")
                        + " stations [" + string.Join(" ", st) + "] dropped " + Udpr.Multiplayer.MpRooms.Dropped + ", other players shown " + others);
                    if (Opt(a, "others=") != null) Check(others == I(Opt(a, "others=")), "unionstate others " + others);
                    return true;
                }
                case "gameoption":
                {
                    // gameoption <key> <value index>: a game option for the game being played (PcGameOptions.Set, as the Options page)
                    PcGameOptions.Set(PcMods.Game, a[1], I(a[2]));
                    Log("gameoption " + a[1] + " = " + PcGameOptions.Get(a[1]));
                    return true;
                }
                case "mpleave":
                    Udpr.Multiplayer.MpSession.Leave();
                    Log("mpleave");
                    return true;
                case "mpforget":
                {
                    // every allowed and blocked player
                    var ids = new List<string>();
                    foreach (var e in Udpr.Multiplayer.MpKnownPlayers.All) ids.Add(e.Id);
                    foreach (var id in ids) Udpr.Multiplayer.MpKnownPlayers.Remove(id);
                    Log("mpforget: " + ids.Count);
                    return true;
                }
                case "msgdump":
                {
                    // every label of a message file and its text in the game's language (msgdump ss_net_mystery)
                    var mm = global::Dpr.Message.MessageManager.Instance;
                    var labels = mm?.GetMsgFile(a[1])?.GetAllLabelDataArray();
                    if (labels == null) { Log("msgdump " + a[1] + ": no such file loaded"); return true; }
                    var sb = new System.Text.StringBuilder();
                    foreach (var ld in labels)
                    {
                        string text = null;
                        try { text = mm.GetSimpleMessage(a[1], ld.labelName); } catch (Exception) { }
                        sb.Append("\n  ").Append(ld.labelName).Append(" = ").Append((text ?? "").Replace("\n", " / "));
                    }
                    Log("msgdump " + a[1] + ": " + labels.Length + " labels" + sb);
                    return true;
                }
                case "label":
                {
                    var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                    bool ok = ev != null && ev.JumpLabel(a[1]);
                    Check(ok, "label " + a[1] + " started");
                    return true;
                }
                case "assert":
                    Assert(a);
                    return true;
                case "inputtrace":
                    inputTraceUntil = Time.unscaledTime + F(a[1]);
                    Log("inputtrace for " + a[1] + " s");
                    return true;
                case "quit":
                    Log(FrameStats());
                    Log("RESULT " + (Failed == 0 ? "OK" : "FAILED") + ": " + Passed + " passed, " + Failed + " failed");
                    PcClosing.ExitCode = Failed == 0 ? 0 : 1;
                    Application.Quit(PcClosing.ExitCode);
                    return true;
                case "goto":
                    return Walk(r, new Vector2Int(I(a[1]), I(a[2])), t, ref lx, ref ly);
                case "gotodoor":
                    if (r.doorZone == ZoneID.UNKNOWN)
                        r.doorZone = Zone(a[1]);
                    return WalkDoor(r, r.doorZone, t, ref lx, ref ly);
                case "gotozone":
                {
                    ZoneID target = Zone(a[1]);
                    if (PlayerWork.zoneID == target && (Idle || !PlayerWork.isPlayerInputActive))
                    {
                        Check(true, "gotozone " + target);
                        return true;
                    }
                    if (t >= r.timeout)
                    {
                        Check(false, "gotozone " + target + ": timed out");
                        return true;
                    }
                    if (r.inEvent)
                    {
                        // a story scene stopped the walk: tap A through it, then plan again from wherever it left the player
                        if (Idle && t - r.eventT > 0.5f)
                        {
                            r.inEvent = false;
                            r.stepping = false;
                            r.started = false;
                            r.route = null;
                            r.blocked.Clear();
                            Log("gotozone " + target + ": scene " + r.events + " over | " + State());
                        }
                        else if ((t - r.eventT) % 0.2f < 0.1f)
                            buttons |= global::nn.hid.NpadButton.A;
                        return false;
                    }
                    if (!r.stepping)
                    {
                        if (!Idle)
                            return false;
                        r.stepping = true;
                        if (!PickZoneGoal(r, target))
                        {
                            Check(false, "gotozone " + target + ": no reachable cell of it from here");
                            return true;
                        }
                        r.started = true;   // PickZoneGoal planned the route already
                        Log("gotozone " + target + ": heading for " + r.goal + " (" + r.route.Length + " waypoints)");
                    }
                    bool done = Walk(r, r.goal, t, ref lx, ref ly);
                    if (done && PlayerWork.zoneID != target && (ScriptRunning || !PlayerWork.isPlayerInputActive) && r.events < 10)
                    {
                        r.events++;
                        r.inEvent = true;
                        r.eventT = t;
                        Log("gotozone " + target + ": scene " + r.events + " started on the way: " + RunningLabel());
                        return false;
                    }
                    if (done && PlayerWork.zoneID != target)
                    {
                        Check(false, "gotozone " + target + ": reached " + r.goal + " but the zone is still " + PlayerWork.zoneID);
                        return true;
                    }
                    return done;
                }
            }
            return true;
        }

        static readonly Dictionary<string, string> lotteries = new Dictionary<string, string>();        // (uglottery keep=)
        static readonly List<Action> ruleTweaks = new List<Action>();        // (ruletweak)

        static bool Wait(bool cond, float t, float timeout, string what)
        {
            if (cond)
                return true;
            if (t < timeout)
                return false;
            Check(false, what + " timed out after " + timeout + " s");
            return true;
        }

        static void Assert(string[] a)
        {
            string k = a[1].ToLowerInvariant();
            switch (k)
            {
                case "soundout":
                {
                    string now = PcWwiseOutput.Now(out uint channels);
                    Check(channels == I(a[2]), "sound output with " + a[2] + " channels (" + now + ")");
                    break;
                }
                case "flag":
                    Check(PlayerWork.GetBool((global::Dpr.EvScript.EvWork.FLAG_INDEX)I(a[2])) == (I(a[3]) != 0), "flag " + a[2] + " == " + a[3]);
                    break;
                case "sys":
                    Check(PlayerWork.GetSytemFlag((global::Dpr.EvScript.EvWork.SYSFLAG_INDEX)I(a[2])) == (I(a[3]) != 0), "sys " + a[2] + " == " + a[3]);
                    break;
                case "work":
                {
                    int v = PlayerWork.GetInt((global::Dpr.EvScript.EvWork.WORK_INDEX)I(a[2]));
                    Check(v == I(a[3]), "work " + a[2] + " == " + a[3] + " (is " + v + ")");
                    break;
                }
                case "zone":
                    Check(PlayerWork.zoneID == Zone(a[2]), "zone == " + a[2]);
                    break;
                case "party":
                    Check(PartyCount() == I(a[2]), "party == " + a[2]);
                    break;
                case "ruletweak":
                {
                    // assert ruletweak power <move> <value> | valid <species> 0|1: what the tables hold now
                    int now = a[2] == "power" ? global::Pml.WazaData.WazaDataSystem.s_wazaTable.Waza[I(a[3])].power
                        : global::Pml.Personal.PersonalSystem.GetPersonalData((global::Pml.MonsNo)I(a[3]), 0).valid_flag ? 1 : 0;
                    Check(now == I(a[4]), a[2] + " of " + a[3] + " is " + a[4] + " (is " + now + ")");
                    break;
                }
                case "boxmon":
                {
                    // assert boxmon <box 1..40> <slot 1..30> <species, 0 = empty>
                    int got = BoxSpecies(I(a[2]) - 1, I(a[3]) - 1);
                    Check(got == I(a[4]), "box " + a[2] + " slot " + a[3] + " is species " + a[4] + " (got " + got + "; box: " + BoxList(I(a[2]) - 1) + ")");
                    break;
                }
                case "boxcount":
                {
                    int got = 0;
                    for (int pos = 0; pos < global::Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
                        if (BoxSpecies(I(a[2]) - 1, pos) != 0) got++;
                    Check(got == I(a[3]), "box " + a[2] + " holds " + a[3] + " (got " + got + ": " + BoxList(I(a[2]) - 1) + ")");
                    break;
                }
                case "owned":
                {
                    // assert owned <species> <n>: in the party and all the boxes together
                    int want = I(a[2]), got = 0;
                    for (int i = 0; i < PartyCount(); i++)
                        if ((int)PlayerWork.playerParty.GetMemberPointer((uint)i).GetMonsNo() == want) got++;
                    for (int tray = 0; tray < global::Dpr.Box.BoxPokemonWork.TRAY_MAX; tray++)
                        for (int pos = 0; pos < global::Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
                            if (BoxSpecies(tray, pos) == want) got++;
                    Check(got == I(a[3]), "species " + a[2] + " owned " + a[3] + " times (got " + got + ")");
                    break;
                }
                case "partymon":
                {
                    // assert partymon <slot 1..6> <species>
                    var pm = I(a[2]) - 1 < PartyCount() ? PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)) : null;
                    int got = pm != null ? (int)pm.GetMonsNo() : 0;
                    Check(got == I(a[3]), "party slot " + a[2] + " is species " + a[3] + " (got " + got + ")");
                    break;
                }
                case "timepenalty":
                    // assert timepenalty yes|no: SystemTimeWork.IsPenalty (daily events held back)
                    Check(SystemTimeWork.IsPenalty() == (a.Length < 3 || a[2] != "no"), "time penalty " + (a.Length < 3 || a[2] != "no" ? "on" : "off"));
                    break;
                case "escapeitems":
                {
                    // assert escapeitems yes|no: whether escape items (Poke Doll, Fluffy Tail, Smoke Ball) work in this battle
                    var vs = global::Dpr.Battle.View.BattleViewCore.Instance != null ? global::Dpr.Battle.View.BattleViewCore.Instance.ViewSystem : null;
                    var mm = vs != null ? vs.GetMainModule() : null;
                    bool want = a.Length < 3 || a[2] != "no";
                    Check(mm != null && mm.CanUseEscapeItem() == want, "escape items " + (want ? "usable" : "refused"));
                    break;
                }
                case "battling":
                {
                    // assert battling [no]: a battle is (not) going on
                    bool want = a.Length < 3 || a[2] != "no";
                    Check(PlayerWork.isBattling == want, "battling " + (want ? "yes" : "no"));
                    break;
                }
                case "idle":
                    Check(Idle, "idle");
                    break;
                case "item":
                {
                    int n = ItemCount(I(a[2]));
                    Check(n == I(a[3]), "item " + a[2] + " count == " + a[3] + " (is " + n + ")");
                    break;
                }
                case "hasmove":
                {
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    bool has = false;
                    for (int w = 0; w < 4; w++)
                        has |= (int)pp.GetWazaNo((byte)w) == I(a[3]);
                    Check(has, "party " + a[2] + " knows move " + a[3]);
                    break;
                }
                case "matchlocked":
                {
                    // assert matchlocked yes|no: every Match option that applies to this game (PcGameOptions.Applicable, MpRule.Match -
                    // the ones the session's rules carry, MpRules.Mine) is (not) held at the session's value - locked, with an agreed
                    // value that is the one in use
                    bool want = a[2] == "yes";
                    var keys = new List<string>();
                    bool ok = true;
                    foreach (var d in PcGameOptions.Applicable(PcMods.Game))
                    {
                        if (d.Mp != PcGameOptions.MpRule.Match) continue;
                        bool agreed = global::Udpr.Multiplayer.MpSession.AgreedMatch(d.Key, out int ai);
                        bool held = PcGameOptions.SessionLocked(d) && agreed && PcGameOptions.EffectiveIndex(d.Key) == ai;
                        ok &= held == want;
                        keys.Add(d.Key + (held ? " held at " + ai : " free"));
                    }
                    Check(ok && keys.Count > 0, "every Match option " + (want ? "held" : "free") + " (" + string.Join(", ", keys) + ")");
                    break;
                }
                case "inuse":
                {
                    // assert inuse <game option key> <value index>: the value code using the option reads (EffectiveIndex; for
                    // roaming also PcRoaming.Mode, read when the option or the session changed)
                    int got = PcGameOptions.EffectiveIndex(a[2]);
                    bool ok = got == I(a[3]);
                    if (a[2] == "roaming") ok &= PcRoaming.Mode == I(PcGameOptions.Find("roaming").Values[I(a[3])].value);
                    Check(ok, "option " + a[2] + " in use " + a[3] + " (got " + got + (a[2] == "roaming" ? ", roaming mode " + PcRoaming.Mode : "")
                        + "; the option itself " + PcGameOptions.Index(PcMods.Game, a[2]) + ")");
                    break;
                }
                case "optrow":
                {
                    // assert optrow <key> <value index> locked|open; assert optrow <key> shown|hidden
                    var row = PcExtrasOptions.RowOf(a[2]);
                    if (a[3] == "shown" || a[3] == "hidden")
                    {
                        Check(row != null && PcExtrasOptions.Hidden(row) == (a[3] == "hidden") && row.gameObject.activeInHierarchy == (a[3] == "shown"), "optrow " + a[2] + " is " + a[3]
                            + (row == null ? " (no row)" : ""));
                        break;
                    }
                    bool wantLocked = a[4] == "locked";
                    Check(row != null && row.selectIndex == I(a[3]) && row.isPcLocked == wantLocked,
                        "optrow " + a[2] + " shows " + a[3] + ", " + a[4] + (row == null ? " (no row)" : " (got " + row.selectIndex + ", " + (row.isPcLocked ? "locked" : "open") + ")")
                        + ", option index " + PcGameOptions.Index(PcMods.Game, a[2]) + ", in use " + PcGameOptions.EffectiveIndex(a[2]));
                    break;
                }
                case "at":
                {
                    // assert at <x> <y>: the player stands on that field square
                    var here = Player != null ? Player.gridPosition : new Vector2Int(int.MinValue, int.MinValue);
                    Check(here.x == I(a[2]) && here.y == I(a[3]), "at " + a[2] + "," + a[3] + " (is " + here.x + "," + here.y + ")");
                    break;
                }
                case "probe":
                {
                    // assert probe <name> <min count> [max count]
                    probes.TryGetValue(a[2], out int n);
                    int min = I(a[3]), max = a.Length > 4 ? I(a[4]) : int.MaxValue;
                    Check(n >= min && n <= max, "probe " + a[2] + " count " + n + " in " + min + ".." + (max == int.MaxValue ? "" : max.ToString()));
                    break;
                }
                case "steps":
                {
                    // assert steps <slot 1..6> <min> [max]: the steps that Pokemon walked as the partner (Gen9Evolve)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    int n = global::Gen9Evolve.Steps(pp), lo = I(a[3]), hi = a.Length > 4 ? I(a[4]) : int.MaxValue;
                    Check(n >= lo && n <= hi, "steps of party " + a[2] + " in " + lo + ".." + (a.Length > 4 ? a[4] : "") + " (is " + n + ")");
                    break;
                }
                case "dexformname":
                {
                    // assert dexformname <monsno> <form> <text...>: the Pokedex's form name (ss_zkn_form ZKN_FORM_<monsno>_<form>, as
                    // ZukanInfo reads it)
                    string label = string.Format("ZKN_FORM_{0:D3}_{1:D3}", I(a[2]), I(a[3]));
                    string want = string.Join(" ", a, 4, a.Length - 4);
                    string got = global::Dpr.Message.MessageManager.Instance?.GetSimpleMessage("ss_zkn_form", label);
                    Check(got == want, "dexformname " + label + " == '" + want + "' (got '" + got + "')");
                    break;
                }
                case "teamtext":
                {
                    // assert teamtext <words, _ for spaces>: the last text of the rule check before a link battle has them
                    string text = Udpr.Multiplayer.MpTeamCheck.LastText, want = a[2].Replace('_', ' ');
                    Check(text.Contains(want), "teamtext '" + text + "' has '" + want + "'");
                    break;
                }
                case "tradequiet":
                {
                    // assert tradequiet: this trade showed no line about the Pokemon
                    Check(Udpr.Multiplayer.MpTrade.LastNotice == "", "no line in the trade ('" + Udpr.Multiplayer.MpTrade.LastNotice + "')");
                    break;
                }
                case "ownstats":
                {
                    // assert ownstats <slot 1..6> <species>: that party member's stats are what this game's own tables give for its data, and a link
                    // battle would take it (MpPeerData)
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    var core = (byte[])pp.GetCoreData().Clone();
                    var fresh = Udpr.Multiplayer.MpPeerData.Pokemon(core, out string why);
                    string have = "", want = "";
                    for (int s = 0; s < 6; s++) { have += pp.GetPower((global::Pml.PokePara.PowerID)s) + " "; want += (fresh != null ? fresh.GetPower((global::Pml.PokePara.PowerID)s) : 0) + " "; }
                    Check((int)pp.GetMonsNo() == I(a[3]) && fresh != null && have == want, "party " + a[2] + " species " + (int)pp.GetMonsNo() + " stats " + have + "= " + want + (why ?? ""));
                    break;
                }
                case "dexform":
                {
                    // assert dexform <monsno> <form> <0|1> [shiny] [m|f]: the Pokedex has that form (normal / shiny; of that sex) as caught or seen
                    // (ZukanWork.IsGet - the National Dex mod's per-form flags, ZukanFormEx, for species past the base game's 13)
                    bool shiny = Array.IndexOf(a, "shiny", 5 <= a.Length ? 5 : a.Length) >= 0;
                    string sex = a.Length > 5 && a[a.Length - 1] is "m" or "f" ? a[a.Length - 1] : "";
                    bool got = sex != "f" && global::ZukanWork.IsGet((uint)I(a[2]), global::Pml.Sex.MALE, I(a[3]), shiny)
                        || sex != "m" && global::ZukanWork.IsGet((uint)I(a[2]), global::Pml.Sex.FEMALE, I(a[3]), shiny);
                    Check(got == (I(a[4]) != 0), "dexform " + a[2] + "/" + a[3] + (shiny ? " shiny" : "") + (sex == "" ? "" : " " + sex) + " == " + a[4] + " (formex " + global::ZukanFormEx.Active +
                        ", " + global::ZukanFormEx.Describe((uint)I(a[2])) + ")");
                    break;
                }
                case "enemy":
                {
                    // assert enemy <monsno> | assert enemy not <monsno> : the first wild / enemy Pokemon of the battle set up
                    var party = PlayerWork.battleSetupParam != null ? PlayerWork.battleSetupParam.party[1] : null;
                    int mons = party != null && party.GetMemberCount() > 0 ? (int)party.GetMemberPointer(0).GetMonsNo() : -1;
                    bool not = a[2] == "not";
                    int want = I(a[not ? 3 : 2]);
                    Check(not ? mons != want : mons == want, "enemy " + (not ? "not " : "") + want + " (is " + mons + ")");
                    break;
                }
                case "menupivot":
                {
                    // assert menupivot <x> <y> : the open context menu's pivot (its placement anchor)
                    Vector2? pivot = null;
                    foreach (var w in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.ContextMenuWindow>())
                        if (w != null && w.isActiveAndEnabled && w.PcTest_WindowRoot != null)
                            pivot = w.PcTest_WindowRoot.pivot;
                    Vector2 want = new Vector2(F(a[2]), F(a[3]));
                    Check(pivot.HasValue && (pivot.Value - want).sqrMagnitude < 1e-4f,
                        "context menu pivot == " + want + " (is " + (pivot.HasValue ? pivot.Value.ToString() : "no open menu") + ")");
                    break;
                }
                case "menuselect":
                {
                    // assert menuselect <n> : the open context menu's selected item (either kind)
                    int sel = -1;
                    var plain = OpenContextMenu();
                    if (plain != null && Private(plain, "_selectIndex") is int chosen)
                        sel = chosen;   // (ContextMenuWindow's items all say index 0: Setup does not number them)
                    else
                    {
                        foreach (var w in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.ContextMenuScrolledWindow>())
                            if (w != null && w.isActiveAndEnabled && w.selectItem != null)
                                sel = w.selectItem.index;
                    }
                    Check(sel == I(a[2]), "context menu selection == " + a[2] + " (is " + sel + ")");
                    break;
                }
                case "partyselect":
                {
                    var party = OpenParty();
                    int sel = party != null ? party.selectIndex : -1;
                    Check(sel == I(a[2]), "party selection == " + a[2] + " (is " + sel + ")");
                    break;
                }
                case "partyswap":
                {
                    var party = OpenParty();
                    bool swapping = party != null && Private(party, "_fromSwapItem") != null;
                    Check(swapping == (a[2] == "1"), "party swap in progress == " + a[2] + " (is " + (swapping ? 1 : 0) + ")");
                    break;
                }
                case "xmenuswap":
                {
                    var xmenu = OpenXMenu();
                    bool swapping = xmenu != null && Private(xmenu, "_fromSwapItem") != null;
                    Check(swapping == (a[2] == "1"), "X menu swap in progress == " + a[2] + " (is " + (swapping ? 1 : 0) + ")");
                    break;
                }
                case "xmenuquitlast":
                {
                    var list = XMenuItems(OpenXMenu());
                    int at = list != null ? list.FindIndex(PcXMenuQuit.Is) : -1;
                    Check(list != null && at == list.Count - 1, "Quit Game is the X menu's last item (at " + at + " of " + (list != null ? list.Count : 0) + ")");
                    break;
                }
                case "levelcap":
                {
                    int cap = global::Lumi.LevelCap.GetMaxLevel();
                    Check(cap == I(a[2]), "level cap == " + a[2] + " (is " + cap + ")");
                    break;
                }
                case "monslimit":
                    Check(global::Pml.MonsLimit.End == I(a[2]), "species end == " + a[2] + " (is " + global::Pml.MonsLimit.End + ", egg "
                        + global::Pml.MonsLimit.Tamago + ")");
                    break;
                case "level":
                {
                    // assert level <party slot, 1-based> <level>
                    var pp = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    Check(pp.GetLevel() == (uint)I(a[3]), "party " + a[2] + " level == " + a[3] + " (is " + pp.GetLevel() + ")");
                    break;
                }
                case "expgain":
                {
                    // assert expgain <party slot, 1-based> zero|positive : against the last markexp
                    int slot = I(a[2]) - 1;
                    uint now = PlayerWork.playerParty.GetMemberPointer((uint)slot).GetExp();
                    long gain = slot < markedExp.Count ? (long)now - markedExp[slot] : long.MinValue;
                    bool ok = a[3] == "zero" ? gain == 0 : a[3] == "positive" ? gain > 0 : gain == I(a[3]);
                    Check(ok, "party " + a[2] + " exp gain " + a[3] + " (gained " + gain + ")");
                    break;
                }
                case "text":
                {
                    // assert text <words...> : some visible UI text contains them (case-insensitive)
                    string want = string.Join(" ", a, 2, a.Length - 2);
                    var texts = ScreenTexts();
                    bool ok = texts.Exists(x => x.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                    Check(ok, "text \"" + want + "\" on screen" + (ok ? "" : " (seen: " + string.Join(" | ", texts) + ")"));
                    break;
                }
                case "notext":
                {
                    // assert notext <words...> : no visible UI text contains them (case-insensitive)
                    string want = string.Join(" ", a, 2, a.Length - 2);
                    var texts = ScreenTexts();
                    bool ok = !texts.Exists(x => x.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                    Check(ok, "text \"" + want + "\" not on screen" + (ok ? "" : " (seen: " + string.Join(" | ", texts) + ")"));
                    break;
                }
                default:
                    if (a[1] == "fusion") { FusionAssert(a); break; }     // (PcTestFusion.cs)
                    if (a[1] == "raid") { Check(global::NatDex.RaidBattle.LastResult.ToString().EndsWith(a[3]), "raid result " + a[3] + " (was " + global::NatDex.RaidBattle.LastResult + ")"); break; }
                    if (a[1] == "wildtera") { WildTeraAssert(a); break; }
                    if (a[1] == "alpha") { AlphaAssert(a); break; }     // (PcTestAlpha.cs)
                    if (a[1] == "setui") { SetuiAssert(a); break; }     // (PcTestSettings.cs)
                    if (LivelyAssert(a) || RiftAssert(a))    // (PcTestLively.cs, PcTestRift.cs)
                        return;
                    if (MegaAssert(a))      // (Mega/PcTestMega.cs)
                        break;
                    Check(false, "unknown assert " + k);
                    break;
            }
        }

        // The screen against the picture the compositor copied to it: at a render scale below 1 that copy goes to the back buffer by a way of
        // its own, and from 2026-11 to 2026-12-23 it was upside down there without any test noticing.
        static string uprightFile;
        static bool Upright(float t)
        {
            if (uprightFile == null)
            {
                uprightFile = System.IO.Path.Combine(PcPaths.UserDir, "cache", "upright.png");
                System.IO.File.Delete(uprightFile);
                ScreenCapture.CaptureScreenshot(uprightFile);
                return false;
            }
            var screen = new Texture2D(2, 2);
            bool there = System.IO.File.Exists(uprightFile);
            try { there = there && screen.LoadImage(System.IO.File.ReadAllBytes(uprightFile)) && screen.width > 8; }
            catch (System.IO.IOException) { there = false; }
            var source = PcUrpCameras.CompositorPicture;
            if (!there || source == null)
            {
                UnityEngine.Object.Destroy(screen);
                if (t < 10f) return false;
                uprightFile = null;
                Check(false, "upright: " + (source == null ? "no compositor's picture here" : "no picture of the screen"));
                return true;
            }
            uprightFile = null;
            const int W = 64, H = 36;
            Color32[] a = Small(screen, W, H), b = Small(source, W, H);
            UnityEngine.Object.Destroy(screen);
            long same = 0, turned = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Color32 s = a[y * W + x], p = b[y * W + x], q = b[(H - 1 - y) * W + x];
                    same += Math.Abs(s.r - p.r) + Math.Abs(s.g - p.g) + Math.Abs(s.b - p.b);
                    turned += Math.Abs(s.r - q.r) + Math.Abs(s.g - q.g) + Math.Abs(s.b - q.b);
                }
            Check(same < turned, "upright: render scale " + PcUpscaling.RenderScale + " " + PcUpscaling.ActiveId + ", difference " + same + ", turned over " + turned);
            return true;
        }

        static Color32[] Small(Texture picture, int width, int height)
        {
            var before = RenderTexture.active;
            RenderTexture half = RenderTexture.GetTemporary(width * 4, height * 4), small = RenderTexture.GetTemporary(width, height);
            var read = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Graphics.Blit(picture, half);
            Graphics.Blit(half, small);
            RenderTexture.active = small;
            read.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            var pixels = read.GetPixels32();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(half);
            RenderTexture.ReleaseTemporary(small);
            UnityEngine.Object.Destroy(read);
            return pixels;
        }

        // ---- doors ------------------------------------------------------------------------------------------------------------
        // Every loaded field entity that leads to another zone: the area's MapWarp warps (EvDataManager.CreateWarpEntity) and the
        // doors placed in the map (house doors are these, not MapWarp rows). dir = the world direction pressed to go through.
        class Door
        {
            public Vector2Int grid;
            public ZoneID zone;
            public int index;
            public Vector2 stick;     // stick direction that goes through it (x right, y up); camera-relative like all field input
            public string name;
            // a door entity (FieldEventDoorEntity): the middle of the segment EvDataManager.WarpSegmentHitCheck tests (the entity's
            // position + offset, size wide) and the world direction that goes through it - the entity's grid cell can be beside
            // it (the 2026-11-21 tour: the push into most Pokemon Centers and gyms stopped 0.9 cell short, "did not take")
            public bool seg;
            public Vector3 segMid, push;
            public float half;        // half the segment's width (along it: x for Up/Down, z for Left/Right)
            public global::FieldEventDoorEntity entity;
        }

        static List<Door> Doors()
        {
            var list = new List<Door>();
            foreach (var e in UnityEngine.Object.FindObjectsByType<global::FieldEventEntity>())
            {
                if (e == null || e.transitionZone == ZoneID.UNKNOWN || !e.gameObject.activeInHierarchy)
                    continue;
                var d = new Door { grid = e.gridPositionDirect, zone = e.transitionZone, index = e.locatorIndex, name = e.name, stick = new Vector2(0f, 1f) };
                var door = e as global::FieldEventDoorEntity;
                d.entity = door;
                if (door != null)
                {
                    switch (door.startVectol)
                    {
                        case global::FieldDoor.StartVectol.Left: d.stick = new Vector2(-1f, 0f); break;
                        case global::FieldDoor.StartVectol.Down: d.stick = new Vector2(0f, -1f); break;
                        case global::FieldDoor.StartVectol.Right: d.stick = new Vector2(1f, 0f); break;
                    }
                    float x = e.worldPosition.x - e.offset.x, z = e.worldPosition.z + e.offset.y, y = e.worldPosition.y;
                    switch (door.startVectol)
                    {
                        case global::FieldDoor.StartVectol.Up: d.seg = true; d.segMid = new Vector3(x - e.size.x / 2f, y, z); d.push = new Vector3(0f, 0f, -1f); break;
                        case global::FieldDoor.StartVectol.Down: d.seg = true; d.segMid = new Vector3(x - e.size.x / 2f, y, z - e.size.y); d.push = new Vector3(0f, 0f, 1f); break;
                        case global::FieldDoor.StartVectol.Left: d.seg = true; d.segMid = new Vector3(x - e.size.x, y, z - e.size.y / 2f); d.push = new Vector3(1f, 0f, 0f); break;
                        case global::FieldDoor.StartVectol.Right: d.seg = true; d.segMid = new Vector3(x, y, z - e.size.y / 2f); d.push = new Vector3(-1f, 0f, 0f); break;
                    }
                    d.half = (door.startVectol == global::FieldDoor.StartVectol.Left || door.startVectol == global::FieldDoor.StartVectol.Right ? e.size.y : e.size.x) / 2f;
                }
                list.Add(d);
            }
            return list;
        }

        static Vector2Int Grid(Vector3 p) { return new Vector2Int((int)(0.5f - p.x), (int)(p.z + 0.5f)); }

        // The bloom's safety net (PcEffectFrame.Finite) on a picture of every kind of value: healthy texels come back bit for bit, the others black.
        static bool finiteWaits;
        static int finiteAsked;
        static void FiniteCheck()
        {
            int asked = ++finiteAsked;
            const int Size = 128;
            var random = new System.Random(1);
            var picture = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true);
            var data = new ushort[Size * Size * 4];
            for (int i = 0; i < data.Length; i++) data[i] = (ushort)random.Next(0x10000);           // (1 in 32 is infinite or no number)
            picture.SetPixelData(data, 0);
            picture.Apply(false);
            var from = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var to = new RenderTexture(from.descriptor);
            from.Create(); to.Create();
            Graphics.CopyTexture(picture, from);
            var material = new Material(Resources.Load<Shader>("PcFinite"));
            var cmd = new UnityEngine.Rendering.CommandBuffer();
            cmd.SetRenderTarget(to);
            UnityEngine.Rendering.Blitter.BlitTexture(cmd, from, new Vector4(1, 1, 0, 0), material, 0);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            UnityEngine.Rendering.AsyncGPUReadback.Request(to, 0, r =>
            {
                int healthy = 0, dropped = 0, wrong = 0;
                var got = r.hasError ? default : r.GetData<ushort>();
                for (int p = 0; !r.hasError && p < data.Length; p += 4)
                {
                    bool bad = false, denormal = false;
                    for (int c = 0; c < 4; c++) { int e = data[p + c] & 0x7C00; bad |= e == 0x7C00; denormal |= e == 0 && (data[p + c] & 0x3FF) != 0; }
                    bool same = true;
                    for (int c = 0; c < 4; c++) same &= got[p + c] == (bad ? 0 : data[p + c]);
                    if (bad) dropped++; else healthy++;
                    if (!same && !denormal) wrong++;                   // (a driver may write the smallest halves as 0)
                }
                if (asked == finiteAsked) Check(!r.hasError && wrong == 0 && dropped > 0, "finite: " + healthy + " healthy texels unchanged, " + dropped + " without a number black, " + wrong + " wrong");
                UnityEngine.Object.Destroy(picture); UnityEngine.Object.Destroy(material); from.Release(); to.Release();
                if (asked == finiteAsked) finiteWaits = false;
            });
        }

        static void LogDoors()
        {
            var d = Doors();
            Log("doors of " + PlayerWork.zoneID + ": " + d.Count);
            foreach (var x in d)
                Log("  " + x.name + " grid " + x.grid + " -> " + x.zone + " #" + x.index + " press " + x.stick);
        }

        // ---- shore (water screenshots) ----------------------------------------------------------------------------------------------
        // The walkable cells of the player's zone within `radius`, ranked by the water cells in a window in front of them (screen up =
        // smaller grid y: 10 rows up, 1 down, 8 columns each side) - most water first, but cells with no land around them (a
        // cell in mid-lake: a bridge) rank below cells at a shore. Teleports to the n-th.
        static void Shore(int n, int radius)
        {
            var p = Player;
            if (p == null) { Check(false, "shore: no player"); return; }
            Vector2Int c = Grid(p.worldPosition);
            var matrix = GameManager.GetMapAttributeMattrix();
            var zone = PlayerWork.zoneID;
            var found = new List<KeyValuePair<int, Vector2Int>>();
            int Kind(int x, int y)          // 0 blocked, 1 walkable, 2 water
            {
                GameManager.GetAttribute(matrix, new Vector2Int(x, y), out int code, out int stop);
                var at = GameManager.GetAttributeTable(code);
                if (at == null) return 0;
                if (at.Water) return 2;
                return at.Entry ? 1 : 0;
            }
            for (int y = c.y - radius; y <= c.y + radius; y++)
                for (int x = c.x - radius; x <= c.x + radius; x++)
                {
                    if (Kind(x, y) != 1 || GameManager.GetGridZoneID(new Vector2Int(x, y)) != zone)
                        continue;
                    int wet = 0, land = 0;
                    for (int dy = -10; dy <= 1; dy++)
                        for (int dx = -8; dx <= 8; dx++)
                        {
                            int k = Kind(x + dx, y + dy);
                            if (k == 2) wet++; else if (k == 1) land++;
                        }
                    if (wet == 0)
                        continue;
                    int score = wet * 10 + Math.Min(land, 40) * 4 - (Math.Abs(x - c.x) + Math.Abs(y - c.y)) / 8;
                    found.Add(new KeyValuePair<int, Vector2Int>(score, new Vector2Int(x, y)));
                }
            if (found.Count == 0)
            {
                // no water cells (cave pools, decorative water): the walkable cell nearest to a water renderer of PcWater's shaders,
                // preferring cells with the water in front (screen up = smaller world z)
                var waters = PcWater.WaterBounds();
                int walk = 0;
                for (int y = c.y - radius; y <= c.y + radius; y++)
                    for (int x = c.x - radius; x <= c.x + radius; x++)
                    {
                        if (Kind(x, y) != 1)
                            continue;
                        var gz = GameManager.GetGridZoneID(new Vector2Int(x, y));
                        if (gz != zone && gz != ZoneID.UNKNOWN)
                            continue;
                        walk++;
                        var wp = new Vector3(-x, 0f, y);
                        float best = float.MaxValue;
                        foreach (var b in waters)
                        {
                            wp.y = b.center.y;
                            float d = (b.ClosestPoint(wp) - wp).magnitude + (b.center.z > wp.z ? 6f : 0f);
                            if (d > 0.5f && d < best) best = d;
                        }
                        if (best < float.MaxValue)
                            found.Add(new KeyValuePair<int, Vector2Int>(-(int)(best * 10f), new Vector2Int(x, y)));
                    }
                Log("shore: no water cells; " + waters.Count + " water renderers, " + walk + " walkable cells within " + radius
                    + (waters.Count > 0 ? ", first water at " + waters[0].center : ""));
            }
            if (found.Count == 0) { Check(false, "shore: no water within " + radius + " cells of " + c + " in " + zone); return; }
            found.Sort((u, v) => v.Key.CompareTo(u.Key));
            var pick = found[Math.Min(n, found.Count - 1)];
            p.gridPositionDirect = pick.Value;
            Log("shore #" + n + " of " + found.Count + " (score " + pick.Key + ") -> " + State());
        }

        // ---- map -------------------------------------------------------------------------------------------------------------
        // The cells around the player as the camera shows them (screen up = smaller grid y, screen right = larger grid x):
        // @ player, N another character, D a door / warp, # not walkable, ~ water, " encounter grass, . walkable; a cell of another
        // zone shows its zone's letter (legend below).
        static void LogMap(int radius)
        {
            var p = Player;
            if (p == null) { Log("map: no player"); return; }
            Vector2Int c = Grid(p.worldPosition);
            var matrix = GameManager.GetMapAttributeMattrix();
            var npcs = new HashSet<Vector2Int>();
            foreach (var e in UnityEngine.Object.FindObjectsByType<global::FieldCharacterEntity>())
                if (e != null && e != p && e.gameObject.activeInHierarchy)
                    npcs.Add(Grid(e.worldPosition));
            var doors = new HashSet<Vector2Int>();
            foreach (var d in Doors())
                doors.Add(d.grid);
            var letters = new Dictionary<ZoneID, char>();
            var sb = new System.Text.StringBuilder();
            sb.Append("map around ").Append(c).Append(" in ").Append(PlayerWork.zoneID).Append(", W64 = ")
              .Append(PlayerWork.GetInt((global::Dpr.EvScript.EvWork.WORK_INDEX)64)).Append('\n');
            for (int y = c.y - radius; y <= c.y + radius; y++)
            {
                sb.Append(y.ToString("D4", CultureInfo.InvariantCulture)).Append(' ');
                for (int x = c.x - radius; x <= c.x + radius; x++)
                {
                    var cell = new Vector2Int(x, y);
                    char ch;
                    if (cell == c) ch = '@';
                    else if (npcs.Contains(cell)) ch = 'N';
                    else if (doors.Contains(cell)) ch = 'D';
                    else
                    {
                        GameManager.GetAttribute(matrix, cell, out int code, out int stop);
                        var t = GameManager.GetAttributeTable(code);
                        if (t == null || (!t.Entry && !t.Water)) ch = '#';
                        else if (t.Water) ch = '~';
                        else if (AttributeID.MATR_IsShiftingSand(code)) ch = AttributeID.MATR_IsShiftingSandUpper(code) ? '^' : '/';   // the bike's muddy slope
                        else if (t.Encount) ch = '"';
                        else ch = '.';
                        ZoneID z = GameManager.GetGridZoneID(cell);
                        if (ch == '.' && z != PlayerWork.zoneID && z != ZoneID.UNKNOWN)
                        {
                            if (!letters.TryGetValue(z, out ch))
                            {
                                ch = (char)('a' + letters.Count % 26);
                                letters[z] = ch;
                            }
                        }
                    }
                    sb.Append(ch);
                }
                sb.Append('\n');
            }
            sb.Append("     x from ").Append(c.x - radius).Append(" (left) to ").Append(c.x + radius);
            foreach (var kv in letters)
                sb.Append(" | ").Append(kv.Value).Append(" = ").Append(kv.Key);
            Log(sb.ToString());
        }

        // ---- walking ----------------------------------------------------------------------------------------------------------
        static bool Walk(Run r, Vector2Int goal, float t, ref int lx, ref int ly)
        {
            var p = Player;
            if (!r.started)
            {
                if (!Idle)
                    return Wait(false, t, r.timeout, "goto: player not idle");
                r.started = true;
                if (!Plan(r, p.worldPosition, goal))
                {
                    Check(false, "goto " + goal + ": no route");
                    return true;
                }
                Log("goto " + goal + ": " + r.route.Length + " waypoints");
            }
            if (p == null)
                return Wait(false, t, r.timeout, "goto: player gone");
            if (PlayerWork.zoneID != ZoneID.UNKNOWN && !PlayerWork.isPlayerInputActive)
            {
                // a script / door took over on the way: done, the next step waits for it
                Log("goto " + goal + ": interrupted by an event | " + State());
                return true;
            }
            Vector3 pos = p.worldPosition;
            while (r.next < r.route.Length && Flat(r.route[r.next] - pos).sqrMagnitude < 0.04f)
                r.next++;
            if (r.next >= r.route.Length)
            {
                Check(Grid(pos) == goal, "goto " + goal);
                return true;
            }
            if (Flat(pos - r.lastPos).sqrMagnitude < 0.0001f)
                r.stuck += Time.deltaTime;
            else
                r.stuck = 0f;
            r.lastPos = pos;
            if (t > r.timeout || r.nudges > 12)
            {
                Check(false, "goto " + goal + (t > r.timeout ? ": timed out" : ": stuck") + " at waypoint " + r.next + "/" + r.route.Length
                    + " (next " + Grid(r.route[r.next]) + ")");
                return true;
            }
            Vector3 want = r.route[r.next] - pos;
            if (r.nudgeT > 0f)
            {
                // blocked by something the attribute matrix does not know (a mailbox, a sign, an NPC): side-step, alternating sides
                r.nudgeT -= Time.deltaTime;
                Vector3 side = Vector3.Cross(Vector3.up, Flat(want).normalized) * ((r.nudges & 1) == 0 ? 1f : -1f);
                Steer(side, ref lx, ref ly);
                return false;
            }
            if (r.stuck > (r.noSideStep ? 2f : 0.4f))     // gotopatch: give the turn towards the patch time before calling it blocked
            {
                r.stuck = 0f;
                // the cell we are pressing into is blocked by something the attribute matrix does not know (a mailbox, a sign,
                // an NPC): remember it and plan again around it; side-step only when no other route exists
                Vector3 w = Flat(want).normalized;
                Vector2Int cell = Grid(pos) + new Vector2Int(-Mathf.RoundToInt(w.x), Mathf.RoundToInt(w.z));
                if (cell != goal && r.replans < 24 && r.blocked.Add(cell) && Plan(r, pos, goal))
                {
                    r.replans++;
                    Log("goto " + goal + ": " + cell + " is blocked, new route of " + r.route.Length + " waypoints");
                    return false;
                }
                if (r.noSideStep)
                {
                    r.sideStepRefused = true;
                    Log("goto " + goal + ": blocked near " + Grid(pos) + ", no side-step");
                    return true;
                }
                r.nudges++;
                r.nudgeT = 0.25f * (1 + r.nudges / 2);
                Log("goto " + goal + ": blocked near " + Grid(pos) + ", side-step " + r.nudges);
            }
            Steer(want, ref lx, ref ly);
            return false;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // 0 = not walkable (or water), 1 = walkable, 2 = encounter grass
        static int CellKind(Vector2Int cell)
        {
            var matrix = GameManager.GetMapAttributeMattrix();
            GameManager.GetAttribute(matrix, cell, out int code, out int stop);
            var t = GameManager.GetAttributeTable(code);
            if (t == null || !t.Entry || t.Water)
                return 0;
            return t.Encount ? 2 : 1;
        }

        // The nearest walkable cell of the target zone: the area's zone grid (GameManager.GetGridZoneID, 32x32-cell blocks) gives
        // the blocks of that zone; their cells, nearest first, are tried with the route search until one has a route.
        static bool PickZoneGoal(Run r, ZoneID target)
        {
            var zd = GameManager.mapInfo[(int)PlayerWork.zoneID];
            if (zd.ZoneGrid == null)
                return false;
            Vector3 start = Player.worldPosition;
            Vector2Int s0 = Grid(start);
            var cells = new List<Vector2Int>();
            int w = zd.ZoneGrid.Width, h = zd.ZoneGrid.Length / Math.Max(1, w);
            for (int by = 0; by < h; by++)
                for (int bx = 0; bx < w; bx++)
                {
                    if (zd.ZoneGrid[bx, by] != target)
                        continue;
                    // the cells of the block, 2 in from its edges (well inside the zone), every other one
                    for (int y = by * 32 + 2; y < by * 32 + 30; y += 2)
                        for (int x = bx * 32 + 2; x < bx * 32 + 30; x += 2)
                            cells.Add(new Vector2Int(x, y));
                }
            if (cells.Count == 0)
                return false;
            cells.Sort((p, q) => (p - s0).sqrMagnitude.CompareTo((q - s0).sqrMagnitude));
            for (int i = 0; i < cells.Count && i < 40; i++)
            {
                if (Plan(r, start, cells[i]))
                {
                    r.goal = cells[i];
                    return true;
                }
            }
            return false;
        }

        // The game's own route search (A* over the zone's attribute matrix) in a box big enough for the trip, avoiding the cells
        // this walk found blocked.
        static bool Plan(Run r, Vector3 start, Vector2Int goal)
        {
            Vector2Int s0 = Grid(start);
            int w = Mathf.Clamp(Mathf.Abs(goal.x - s0.x) * 2 + 24, 32, 256), h = Mathf.Clamp(Mathf.Abs(goal.y - s0.y) * 2 + 24, 32, 256);
            var nd = global::Dpr.RouteSearch.FieldObjectRoute.CreateNodeData(w, h);
            var avoid = new List<Vector2Int>(r.blocked);
            if (PartyCount() == 0)
            {
                // no Pokemon yet: keep out of the encounter grass (the story stops the player there - "Don't go into the tall
                // grass"), except where the walk starts or ends
                var matrix = GameManager.GetMapAttributeMattrix();
                Vector2Int c = (s0 + goal) / 2;
                for (int y = c.y - h / 2; y < c.y + h / 2; y++)
                    for (int x = c.x - w / 2; x < c.x + w / 2; x++)
                    {
                        var cell = new Vector2Int(x, y);
                        if (cell == s0 || cell == goal)
                            continue;
                        GameManager.GetAttribute(matrix, cell, out int code, out int stop);
                        var table = GameManager.GetAttributeTable(code);
                        if (table != null && table.Encount)
                            avoid.Add(cell);
                    }
            }
            // other doors' cells: a route across a door mat goes through that door (Oreburgh: the walk from the Mart to the gym
            // crossed the Pokemon Center's mat, and the gym battle then started inside a door transition)
            // (and every cell along the door's trigger segment and just in front of it: Oreburgh's Mart door is at (52, 740) but
            // its segment covers (53, 740) too - the walk out of the Mart to the gym stepped north from (53, 741) straight back
            // in, and Roark's battle was skipped; 2026-11-21)
            foreach (var d in Doors())
            {
                if (d.grid != goal && d.grid != s0)
                    avoid.Add(d.grid);
                if (!d.seg || (Grid(d.segMid) - goal).sqrMagnitude <= 4)   // (not the door this walk goes to)
                    continue;
                Vector3 along = Mathf.Abs(d.push.z) > 0.5f ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 0f, 1f);
                for (float s = -d.half; s <= d.half + 0.01f; s += 0.5f)
                    for (float k = -0.5f; k <= 0.51f; k += 0.5f)
                    {
                        var cell = Grid(d.segMid + along * s + d.push * k);
                        if (cell != goal && cell != s0 && !avoid.Contains(cell))
                            avoid.Add(cell);
                    }
            }
            if (avoid.Count > 0)
                nd.AddCantEntryObjectsPositions = avoid.ToArray();
            Vector3 goalPos = new Vector3(-goal.x, start.y, goal.y);
            var route = global::Dpr.RouteSearch.FieldObjectRoute.Search(global::Dpr.RouteSearch.ObjectType.LAND, start, goalPos, GameManager.GetMapAttributeMattrix(), nd);
            if (route == null || route.Length == 0)
                return false;
            r.route = route;
            r.next = 0;
            r.lastPos = start;
            return true;
        }

        // The field camera's right and forward on the ground (world space).
        static void CamAxes(out Vector3 right, out Vector3 up)
        {
            right = new Vector3(-1f, 0f, 0f); up = new Vector3(0f, 0f, -1f);   // fallback; measured in Twinleaf: stick right = world -x
            var cam = Camera.main;
            if (cam == null)
                return;
            Vector3 r = cam.transform.right; r.y = 0f;
            Vector3 f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) { f = cam.transform.up; f.y = 0f; }
            if (r.sqrMagnitude > 1e-4f && f.sqrMagnitude > 1e-4f) { right = r.normalized; up = f.normalized; }
        }

        // Stick for a world-space move, relative to the field camera (the player moves camera-relative): stick right = the camera's
        // right, stick up = its forward, both flattened onto the ground.
        static void Steer(Vector3 d, ref int lx, ref int ly)
        {
            d.y = 0f;
            if (d.sqrMagnitude < 1e-6f)
                return;
            d.Normalize();
            CamAxes(out Vector3 right, out Vector3 up);
            float sx = Vector3.Dot(d, right), sy = Vector3.Dot(d, up);
            float m = Mathf.Max(Mathf.Abs(sx), Mathf.Abs(sy));
            if (m > 0f) { sx /= m; sy /= m; }
            lx += (int)(Mathf.Clamp(sx, -1f, 1f) * 32767f);
            ly += (int)(Mathf.Clamp(sy, -1f, 1f) * 32767f);
        }

        static unsafe void ClipBlobs(string folder, string outDir, int max)
        {
            var getData = typeof(AnimationClip).GetMethod("GetBlobData", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var getVersion = typeof(AnimationClip).GetMethod("GetBlobVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (getData == null) { Check(false, "clipblobs: AnimationClip.GetBlobData not found (stripped?)"); return; }
            System.IO.Directory.CreateDirectory(outDir);
            var index = new System.Text.StringBuilder("bundle\tclip\tsize\thash\tversion\n");
            int bundles = 0, clips = 0, failed = 0;
            string root = System.IO.Path.GetFullPath(folder);
            foreach (var file in System.IO.Directory.EnumerateFiles(root, "*", System.IO.SearchOption.AllDirectories))
            {
                if (bundles >= max) break;
                if (file.EndsWith(".resS") || file.EndsWith(".resource") || file.EndsWith(".bin") || file.EndsWith(".json")) continue;
                AssetBundle ab = null;
                try { ab = AssetBundle.LoadFromFile(file); } catch (Exception) { }
                if (ab == null) continue;
                bundles++;
                string rel = file.Substring(root.Length).TrimStart('/').Replace('/', '_');
                try
                {
                    foreach (var clip in ab.LoadAllAssets<AnimationClip>())
                    {
                        try
                        {
                            var args = new object[] { 0UL, 0U };
                            object ret = getData.Invoke(clip, args);
                            void* ptr = System.Reflection.Pointer.Unbox(ret);
                            ulong hash = (ulong)args[0]; uint size = (uint)args[1];
                            int version = getVersion != null ? (int)getVersion.Invoke(clip, null) : -1;
                            if (ptr == null || size == 0) { failed++; continue; }
                            var bytes = new byte[size];
                            System.Runtime.InteropServices.Marshal.Copy(new IntPtr(ptr), bytes, 0, (int)size);
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, rel + "__" + clip.name + ".blob"), bytes);
                            index.Append(rel).Append('\t').Append(clip.name).Append('\t').Append(size).Append('\t').Append(hash.ToString("x16")).Append('\t').Append(version).Append('\n');
                            clips++;
                        }
                        catch (Exception e) { failed++; if (failed < 5) Log("clipblobs: " + clip.name + ": " + e.GetType().Name + " " + e.Message); }
                    }
                }
                finally { ab.Unload(true); }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "index.tsv"), index.ToString());
            Check(clips > 0, "clipblobs: " + clips + " clips from " + bundles + " bundles (" + failed + " failed) -> " + outDir);
        }

        static bool WalkDoor(Run r, ZoneID target, float t, ref int lx, ref int ly)
        {
            if (!r.started && !r.stepping)
            {
                Door door = null;
                foreach (var d in Doors())
                    if (d.zone == target) { door = d; break; }
                if (door == null && PlayerWork.zoneID == target)
                {
                    // already there: walking back from the door inside took the player out through it (the tour's way out)
                    Check(true, "gotodoor " + target + ": already there");
                    return true;
                }
                if (door == null)
                {
                    Check(false, "gotodoor " + target + ": no door to it here");
                    return true;
                }
                CamAxes(out Vector3 right, out Vector3 up);
                r.doorWorld = right * door.stick.x + up * door.stick.y;
                // stand on the cell in front of the door (opposite the direction pressed), then press towards it (grid x = -world x)
                Vector2Int front = door.grid - new Vector2Int(-Mathf.RoundToInt(r.doorWorld.x), Mathf.RoundToInt(r.doorWorld.z));
                r.doorSeg = door.seg;
                if (door.seg)
                {
                    // the cell in front of the trigger segment's middle; the push aims just past the middle
                    front = Grid(door.segMid - door.push * 0.9f);
                    r.doorTarget = door.segMid + door.push * 0.5f;
                }
                r.goal = front;
                Log("gotodoor " + target + ": " + door.name + " at " + door.grid + ", press " + door.stick + ", approach " + front);
                r.stepping = true;
                r.started = false;
                r.stepT = t;
            }
            if (r.route == null || r.next < r.route.Length)
            {
                bool walked = Walk(r, r.goal, t - r.stepT, ref lx, ref ly);
                if (!walked)
                    return false;
                r.route = new Vector3[0];
                r.stepT = t;
            }
            // push towards the door until the zone changes; a story event that starts on the doorstep ends the step too (the next
            // step - advance, waitzone - deals with it)
            if (PlayerWork.zoneID == target && Idle)
            {
                Check(true, "gotodoor " + target);
                return true;
            }
            if (ScriptRunning && PlayerWork.zoneID != target)
            {
                Log("gotodoor " + target + ": an event started at the door | " + State());
                return true;
            }
            if (t - r.stepT > 15f)
            {
                Check(false, "gotodoor " + target + ": the door did not take");
                return true;
            }
            // a fresh press, again every 1.5 s: held on from the route walk, the push often did not take (the 2026-11-21 tour: 14 of
            // 15 doors), while a press from a released stick went through the same door at once
            if (PlayerWork.isPlayerInputActive && PlayerWork.transitionZoneID == ZoneID.UNKNOWN && (t - r.stepT) % 1.5f >= 0.25f)
            {
                if (r.doorSeg && Player != null)
                {
                    Vector3 to = r.doorTarget - Player.worldPosition;
                    Steer(to.sqrMagnitude > 0.01f ? to : r.doorWorld, ref lx, ref ly);
                }
                else
                    Steer(r.doorWorld, ref lx, ref ly);
            }
            return false;
        }

    }
}
#endif
