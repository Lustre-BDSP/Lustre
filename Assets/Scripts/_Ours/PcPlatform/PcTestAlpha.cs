#if !SWITCH
// -pcinput commands for Alpha Pokemon (PcAlphas). Our own (2026-12-22).
//   alpha next [off]                    the next wild Pokemon that can be an Alpha is one (visible or in the grass)
//   alpha spawn [<species> [<form>]] [near=<tiles>] [still] [plain] [shiny]    a visible Alpha beside the player now, camera or not; another
//                                       species than the area's; still: it stands; plain: the same without being an Alpha (to compare)
//   alpha touch                         start the battle with the visible Alpha, as walking into it does
//   alpha make <party slot>             a party member gets what an Alpha gets (IVs, move, mark)
//   alpha fish <rod 1-3> [<species> [<form>]] [lv=<n>]    fishes at the nearest water from casting to the battle (A at the bite and through
//                                       the message); without a species, what this water's table gives, a bite made sure of
//   alpha steady <seconds>              the wild battler is drawn at one size all that time (imported extra animations play in it)
//   alpha sample <n> [all|none] rod=<1-3> [feebas]        the sample below, on the hook of that rod; feebas: on one of today's Feebas tiles
//   alpha sample <n> [all|none]         n rolls of this area's visible Pokemon (all: every one of them an Alpha; none: not one may be):
//                                       how many are, and that each is within the rules, the level cap and the game's limits
//   alpha list                          log what is an Alpha: party, visible, enemy; sizes and eyes
//   assert alpha party <slot> | box <box> <slot> | enemy yes|no    the mark
//   assert alpha visible <n>            Alphas on the field now
//   assert alpha eyes <min>|none        eye materials turned red on what is on screen
//   assert alpha page red|own           the eyes of the model on the page that is open (summary, party, Boxes)
//   assert alpha follower big|plain     the size of the Pokemon behind the player against its species' own
//   alpha front [<position>] | off      in battle: a camera of its own before that battler's face (default 1, the wild one)
using System;
using System.Collections.Generic;
using System.Globalization;
using Pml;
using Pml.PokePara;
using Pml.WazaData;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool AlphaStep(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            switch (a.Length > 1 ? a[1] : "")
            {
                case "next":
                    PcAlphas.Force = a.Length < 3 || a[2] != "off";
                    Check(PcAlphas.On || !PcAlphas.Force, "alpha next: the option is on");
                    return true;
                case "spawn":
                {
                    int species = 0, form = 0, near = 4, n = 0;
                    bool still = false, plain = false, rare = false;
                    for (int i = 2; i < a.Length; i++)
                        if (a[i] == "still") still = true;
                        else if (a[i] == "plain") plain = true;
                        else if (a[i] == "shiny") rare = true;
                        else if (a[i].StartsWith("near=", StringComparison.Ordinal)) near = I(a[i].Substring(5));
                        else if (n++ == 0) species = I(a[i]);
                        else form = I(a[i]);
                    string why = PcRoaming.TestSpawn(species, form, near, still, !plain, rare);
                    if (why != null && t < 10f) return false;
                    Check(why == null, "alpha spawn" + (why == null ? "" : ": " + why));
                    return true;
                }
                case "front":
                {
                    if (viewCam != null) UnityEngine.Object.Destroy(viewCam.gameObject);
                    viewCam = null;
                    if (a.Length > 2 && a[2] == "off") return true;
                    var core = global::Dpr.Battle.View.BattleViewCore.Instance;
                    var model = core?.ViewSystem?.GetPokeModel((global::Dpr.Battle.Logic.BtlvPos)(a.Length > 2 ? I(a[2]) : 1));
                    if (model == null || Camera.main == null) { Check(false, "alpha front: no battler"); return true; }
                    if (!PcBattleFraming.Box(System.Linq.Enumerable.Where(model.GetComponentsInChildren<SkinnedMeshRenderer>(), s => s.enabled), out var box))
                        box = new Bounds(model.transform.position, Vector3.one);
                    var go = new GameObject("PcTestViewCam");
                    viewCam = go.AddComponent<Camera>();
                    viewCam.CopyFrom(Camera.main);
                    viewCam.depth = Camera.main.depth + 50;
                    viewCam.fieldOfView = 40f;
                    foreach (var r in model.GetComponentsInChildren<Renderer>()) viewCam.cullingMask |= 1 << r.gameObject.layer;     // (battlers have a camera of their own)
                    var ahead = (model.transform.forward + model.transform.right * .35f).normalized;
                    go.transform.position = box.center + ahead * (box.extents.magnitude * 2.4f + .5f) + Vector3.up * box.extents.y * .3f;
                    go.transform.LookAt(box.center);
                    Log("alpha front: " + box.size.ToString("F2") + " from " + go.transform.position.ToString("F2"));
                    return true;
                }
                case "audit":       // (PcTestAlphaEyes.cs)
                    return AlphaAuditStep(a);
                case "touch":
                    Check(PcRoaming.TestTouch(), "alpha touch: a visible Alpha is there");
                    return true;
                case "make":
                {
                    var p = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    PcAlphas.Make(p);
                    Log("alpha make: " + AlphaText(p));
                    return true;
                }
                case "sample":
                    AlphaSample(I(a[2]), a.Length > 3 && a[3] == "all", a.Length > 3 && a[3] == "none",
                        Opt(a, "rod=") != null ? I(Opt(a, "rod=")) : 0, Array.IndexOf(a, "feebas") > 0);
                    return true;
                case "steady":
                    if (steady == null) steady = new GameObject("PcTestAlphaSteady").AddComponent<AlphaSteady>();
                    if (t < F(a[2])) return false;
                    Check(steady.Frames > 10 && steady.High <= steady.Low * 1.01f, string.Format(CultureInfo.InvariantCulture,
                        "the wild one is drawn at a steady size ({0:0.00} to {1:0.00}, {2} frames)", steady.Low, steady.High, steady.Frames));
                    if (steady.Imported && PcAlphas.Shown(EnemyFirst()))
                        Check(steady.Low >= AlphaRules.LeastGrowth * .99f, "the imported Alpha is drawn bigger than its species");
                    UnityEngine.Object.Destroy(steady.gameObject);
                    steady = null;
                    return true;
                case "fish":
                    return AlphaFish(a, t, ref buttons);
                case "list":
                    for (int i = 0; i < PartyCount(); i++) Log("alpha party " + (i + 1) + ": " + AlphaText(PlayerWork.playerParty.GetMemberPointer((uint)i)));
                    foreach (var s in PcRoaming.TestSymbols())
                        Log("alpha visible: " + AlphaText(s.param) + (s.go != null ? ", scale " + s.go.transform.localScale.y.ToString("0.00", CultureInfo.InvariantCulture)
                            + " (x " + s.growth.ToString("0.00", CultureInfo.InvariantCulture) + ") at " + s.go.transform.position : ", not placed"));
                    if (EnemyFirst() != null) Log("alpha enemy: " + AlphaText(EnemyFirst()));
                    foreach (var look in AlphaLooks()) Log("alpha eyes: " + look.name + " " + look.Count + ": " + look.Describe());
                    return true;
                default:
                    Check(false, "alpha: unknown command");
                    return true;
            }
        }

        static PcAlphaLook[] AlphaLooks() => UnityEngine.Object.FindObjectsByType<PcAlphaLook>(FindObjectsInactive.Exclude);

        static string AlphaText(PokemonParam p)
        {
            if (p == null || p.IsNull()) return "none";
            var ivs = new int[6];
            for (int i = 0; i < 6; i++) ivs[i] = (int)p.GetNativeTalentPower((PowerID)i);
            var moves = new List<string>();
            for (byte i = 0; i < 4; i++) if (p.GetWazaNo(i) != WazaNo.NULL) moves.Add(((int)p.GetWazaNo(i)).ToString());
            return (PcAlphas.Marked(p) ? "ALPHA " : "") + (int)p.GetMonsNo() + "/" + p.GetFormNo() + " Lv " + p.GetLevel() + (p.IsRare() ? " shiny" : "")
                + " HP " + p.GetHp() + "/" + p.GetMaxHp() + " IV " + string.Join("/", ivs) + " moves " + string.Join(" ", moves);
        }

        // Each one through the game's own making of a wild party, as PcRoaming does it.
        static void AlphaSample(int n, bool all, bool none, int rod = 0, bool feebas = false)
        {
            var tile = default(Vector2Int);
            int feebasCount = 0;
            if (feebas)
            {
                var table = global::Dpr.Field.SpFishing._rareFishTable;
                if (table == null) { Check(false, "alpha sample: no Feebas tiles here"); return; }
                var points = new int[global::Dpr.Field.SpFishing.FISH_POINT_MAX];
                global::Dpr.Field.SpFishing.LotPoint(ref points);
                tile = new Vector2Int(table.tengan[points[0]].X_axis, table.tengan[points[0]].Y_axis);
            }
            var player = EntityManager.activeFieldPlayer;
            int alphas = 0, bad = 0, rare = 0, special = 0;
            string first = null;
            var levels = new SortedSet<int>();
            for (int i = 0; i < n; i++)
            {
                var result = rod == 0 ? global::Dpr.Field.FieldEncount.PcRollSymbol(player != null && player.IsSwim()) : Bite((global::FishingRod)rod, tile);
                if (result == null) { Check(false, "alpha sample: no wild Pokemon here"); return; }
                int level = result.Level[0];
                if (all) PcAlphas.Force = true;
                var party = rod == 0 ? PcAlphas.VisibleParty(result, true, true)
                    : PcAlphas.Fished(result.Enemy[0], level, MonsNo.NULL, 1, null, 255, 65535, 255, 65535, 0, 0, 0);
                if (party.GetMemberPointer(0).GetMonsNo() == MonsNo.HINBASU) feebasCount++;
                PcAlphas.Force = false;
                var p = party.GetMemberPointer(0);
                if (p.IsRare()) rare++;
                bool legend = global::PcRandomizer.IsLegendary((int)p.GetMonsNo());
                if (!PcAlphas.Marked(p))
                {
                    if (p.GetLevel() != level || all && !legend) { bad++; first ??= "plain " + AlphaText(p) + " rolled at " + level; }
                    continue;
                }
                alphas++;
                int perfect = 0;
                for (int s = 0; s < 6; s++) if (p.GetNativeTalentPower((PowerID)s) == AlphaRules.MaxIV) perfect++;
                var usual = new PokemonParam(p.GetMonsNo(), (ushort)p.GetLevel(), 1ul);
                if (p.GetFormNo() != 0) usual.ChangeFormNo(p.GetFormNo());
                usual.SetDefaultWaza();
                bool learned = false;
                for (byte s = 0; s < 4; s++) if (p.GetWazaNo(s) != WazaNo.NULL && !usual.HaveWaza(p.GetWazaNo(s))) learned = true;
                if (learned) special++;
                p.SetItem(0);       // (a few National Dex species hold an item the item table lacks: any trade refuses those)
                var bytes = new byte[CoreParam.DATASIZE];
                p.Serialize_Core(bytes);
                var again = global::Udpr.Multiplayer.MpPeerData.Pokemon(bytes, out string why);
                int bonus = (int)p.GetLevel() - level;
                levels.Add(bonus);
                bool ok = perfect >= AlphaRules.PerfectIVs && !legend && bonus >= 0 && bonus <= AlphaRules.MaxBonus && p.GetHp() == p.GetMaxHp()
                    && (PcAlphas.Cap() == 0 || p.GetLevel() <= Math.Max(level, PcAlphas.Cap())) && again != null && PcAlphas.Marked(again) && !again.IsEgg(EggCheckType.ONLY_ILLEGAL_EGG);
                if (!ok) { bad++; first ??= AlphaText(p) + " rolled at " + level + (why != null ? ", refused: " + why : ""); }
            }
            Check(bad == 0 && (!all || alphas > 0) && (!none || alphas == 0) && (!feebas || feebasCount > 0), "alpha sample: " + (rod > 0 ? "rod " + rod + ", " : "")
                + (feebas ? feebasCount + " Feebas, " : "") + alphas + " Alphas in " + n + ", " + special + " with a special move, level +"
                + string.Join(" +", levels) + ", cap " + PcAlphas.Cap() + ", " + rare + " shiny" + (first != null ? "; " + bad + " wrong, first: " + first : ""));
        }

        // A bite from this water's own table (the rod's chance fails most casts).
        static global::Dpr.Field.EncountResult Bite(global::FishingRod rod, Vector2Int tile)
        {
            global::Dpr.Field.EncountResult result = null;
            for (int i = 0; i < 400 && result == null; i++) result = global::Dpr.Field.FieldEncount.SetFishingEncount(rod, tile);
            return result;
        }

        static AlphaSteady steady;

        // The wild battler's own size as each picture is drawn: after the game's and the imported takes' late updates.
        sealed class AlphaSteady : MonoBehaviour
        {
            internal float Low = 99f, High;
            internal int Frames;
            internal bool Imported;

            void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Begin;
            void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Begin;

            void Begin(UnityEngine.Rendering.ScriptableRenderContext context, Camera camera)
            {
                if (camera.name != "BattleCamera_Main") return;
                var model = global::Dpr.Battle.View.BattleViewCore.Instance?.ViewSystem?.GetPokeModel(global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_FAR_1);
                if (model == null || !model.IsEnable || model.Entity._origin == null) return;
                float size = model.Entity._origin.lossyScale.y;
                foreach (var node in model.GetComponentsInChildren<Transform>())       // (an imported model does not hang from Origin)
                    if (node.name == "Imported rig") { size = node.lossyScale.y; Imported = true; }
                Low = Mathf.Min(Low, size);
                High = Mathf.Max(High, size);
                Frames++;
            }
        }

        static int fishStage;
        static float fishSince;

        static bool AlphaFish(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            var fm = FieldManager.Instance;
            var rod = (global::FishingRod)I(a[2]);
            if (fishStage == 0)
            {
                string where = FacingWater(rod);
                if (where == null) { Check(false, "alpha fish: no water near"); return true; }
                Log("alpha fish: " + where);
                fishStage = 1;
                fishSince = t;
                return false;
            }
            var fishing = fm._fishing;
            if (t > 60f)
            {
                Check(false, "alpha fish: no battle after 60 s, stage " + fishStage + ", " + fishing._seqNo + " " + fishing._returnResult.state);
                fishStage = 0;
                return true;
            }
            switch (fishStage)
            {
                case 1:
                    if (t - fishSince < 1f) return false;
                    fishing._returnResult.isFishing = false;
                    fm._useRod = rod;
                    fishStage = 2;
                    return false;
                case 2:
                    if (!fishing._returnResult.isFishing || (int)fishing._seqNo < 1) return false;
                    int species = 0, form = 0, level = 20, n = 0;
                    for (int i = 3; i < a.Length; i++)
                        if (a[i].StartsWith("lv=", StringComparison.Ordinal)) level = I(a[i].Substring(3));
                        else if (n++ == 0) species = I(a[i]);
                        else form = I(a[i]);
                    if (species > 0)
                    {
                        var made = new global::Dpr.Field.EncountResult { karanaForm = form };
                        made.Enemy[0] = (MonsNo)species;
                        made.Level[0] = level;
                        fishing._returnResult.encResult = made;
                    }
                    else fishing._returnResult.encResult ??= Bite(rod, fishing._grid);
                    Log("alpha fish: on the hook " + (fishing._returnResult.encResult == null ? "nothing" : fishing._returnResult.encResult.Enemy[0] + " Lv " + fishing._returnResult.encResult.Level[0]));
                    fishStage = 3;
                    return false;
                case 3:
                    // the bite: A; then through the message
                    bool bite = fishing._returnResult.isFishing && fishing._seqNo.ToString() == "HitInput", landed = !fishing._returnResult.isFishing;
                    if ((bite || landed) && t % .4f < .1f) buttons |= global::nn.hid.NpadButton.A;
                    if (!PlayerWork.isBattling) return false;
                    fishStage = 0;
                    Check(true, "alpha fish: rod " + a[2] + ", in battle");
                    return true;
            }
            return false;
        }

        // Turns the player to water beside them, or puts them on the nearest shore.
        static string FacingWater(global::FishingRod rod)
        {
            var fm = FieldManager.Instance;
            var player = EntityManager.activeFieldPlayer;
            if (fm == null || player == null) return null;
            var here = player.gridPosition;
            for (int ring = 0; ring <= (player.IsSwim() ? 0 : 30); ring++)
                for (int dx = -ring; dx <= ring; dx++)
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        var at = here + new Vector2Int(dx, dy);
                        if (ring > 0)
                        {
                            GameManager.GetAttribute(at, out int code, out int stop, false);
                            if (stop != 0 || AttributeID.MATR_IsWater(GameManager.GetAttributeTable(code).Code)) continue;
                            bool near = false;
                            foreach (var side in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                            {
                                GameManager.GetAttribute(at + side, out int wet, out int closed, false);
                                near |= closed != 128 && AttributeID.MATR_IsWater(GameManager.GetAttributeTable(wet).Code);
                            }
                            if (!near) continue;
                            player.gridPositionDirect = at;
                        }
                        for (int yaw = 0; yaw < 360; yaw += 90)
                        {
                            player.SetYawAngleDirect(yaw);
                            if (fm._fishing.StartFishing(rod)) return "from " + at + ", yaw " + yaw;
                        }
                    }
            player.gridPositionDirect = here;
            return null;
        }

        static void AlphaAssert(string[] a)
        {
            bool Want(int at) => a.Length <= at || a[at] == "yes";
            switch (a.Length > 2 ? a[2] : "")
            {
                case "party":
                {
                    var p = I(a[3]) <= PartyCount() ? PlayerWork.playerParty.GetMemberPointer((uint)(I(a[3]) - 1)) : null;
                    Check(PcAlphas.Marked(p) == Want(4), "party slot " + a[3] + " is " + (Want(4) ? "" : "not ") + "an Alpha (" + AlphaText(p) + ")");
                    return;
                }
                case "box":
                {
                    var p = global::Dpr.Box.BoxPokemonWork.GetPokemon(I(a[3]) - 1, I(a[4]) - 1);
                    Check(PcAlphas.Marked(p) == Want(5), "box " + a[3] + " slot " + a[4] + " is " + (Want(5) ? "" : "not ") + "an Alpha (" + AlphaText(p) + ")");
                    return;
                }
                case "shiny":       // assert alpha shiny <party slot>
                {
                    var p = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[3]) - 1));
                    Check(PcAlphas.Marked(p) && p.IsRare(), "party slot " + a[3] + " is a shiny Alpha (" + AlphaText(p) + ")");
                    return;
                }
                case "enemy":
                    Check(PcAlphas.Marked(EnemyFirst()) == Want(3), "the enemy is " + (Want(3) ? "" : "not ") + "an Alpha (" + AlphaText(EnemyFirst()) + ")");
                    return;
                case "visible":
                {
                    int n = 0;
                    foreach (var s in PcRoaming.TestSymbols()) if (s.alpha && s.go != null) n++;
                    Check(n == I(a[3]), a[3] + " visible Alphas (got " + n + ")");
                    return;
                }
                case "follower":
                {
                    var fw = FieldManager.fwMng;
                    var entity = fw?.GetPartnerPokeController()?.model?.entity;
                    if (entity == null) { Check(false, "assert alpha follower: nobody is there"); return; }
                    float times = entity.transform.localScale.y / global::Dpr.SubContents.Utils.GetPokemonCatalog(fw.PartnerPokeParam).FieldWalkingScale;
                    Check(a[3] == "big" ? times >= AlphaRules.LeastGrowth - .01f : Mathf.Abs(times - 1f) < .01f,
                        "the follower is " + a[3] + " (x " + times.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                    return;
                }
                case "page":
                {
                    var shown = global::Dpr.UI.UIManager.Instance?.modelView?.modelParam?.gameObject;
                    var look = shown != null ? shown.GetComponent<PcAlphaLook>() : null;
                    Check(shown != null && (look != null && look.Count > 0) == (a[3] == "red"), "the page's model has " + a[3] + " eyes (" + (shown == null ? "no model" : shown.name + ", " + (look != null ? look.Count : 0) + " red") + ")");
                    return;
                }
                case "eyes":
                {
                    int n = 0;
                    foreach (var look in AlphaLooks()) n += look.Count;
                    if (a[3] == "none") Check(n == 0, "no red eyes (got " + n + ")");
                    else Check(n >= I(a[3]), "at least " + a[3] + " red eye materials (got " + n + ")");
                    return;
                }
                default:
                    Check(false, "assert alpha: unknown check");
                    return;
            }
        }
    }
}
#endif
