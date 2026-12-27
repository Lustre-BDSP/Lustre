#if !SWITCH
// -pcinput commands for the livelier followers and visible wild Pokemon (PcLivelyField).
// <who>: f (the follower), p (another player's) or w<n> (the n-th visible wild Pokemon, 0 the first).
//   lively spawn <species> <level> <form> <m|f|-> <dx> <dz> [chase] [water] [battle] [asleep] [alpha]   a visible wild Pokemon that many cells from the player
//   lively drop                         every visible wild Pokemon away
//   lively peace                        every trainer counts as beaten (before a warp: none walks up to the player)
//   lively ask <who> <act>              that act next (Look, Search, Notice, Glad, Hate, Inquire, Rest, Sleep, Eat)
//   lively wait <who> <act|act|None> <timeout s> [part]    until it does that
//   lively trace                        log every change of what a wild one does
//   lively state                        what each one does, its motions and where they come from
//   lively zzz [n]                      the balloon of each, how its height came about, and that the canvas shows as many (n)
//   lively scale <who> <factor>         its size on the field
//   lively hour <0..24>                 the time of day
//   lively cam <who> <angle> <distance> <height>   a camera of its own beside it that follows (angle from its front); viewcam off removes it
//   lively ledge [n]                    the player above the n-th ledge of the map he can jump down (then: stick L 0 -1 1)
//   lively cost start | stop            milliseconds a frame spent on the acts (all Pokemon), and the garbage made
//   assert lively <who> <act|act> [part]
using System;
using System.Collections.Generic;
using Pml.PokePara;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool LivelyStep(string[] a, float t)
        {
            switch (a[1])
            {
                case "spawn":
                {
                    var p = new PokemonParam((global::Pml.MonsNo)I(a[2]), (ushort)I(a[3]), (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    if (I(a[4]) != 0) p.ChangeFormNo((ushort)I(a[4]));
                    if (a[5] == "m" || a[5] == "f") p.ChangeSex(a[5] == "f" ? global::Pml.Sex.FEMALE : global::Pml.Sex.MALE);
                    if (Array.IndexOf(a, "alpha") > 0) PcAlphas.Make(p);
                    if (Array.IndexOf(a, "shiny") > 0) p.SetRare();
                    var at = Player.transform.position + new Vector3(-F(a[6]), 0f, F(a[7]));
                    Check(PcRoaming.TestSpawn(p, at, Player.IsSwim() || Array.IndexOf(a, "water") > 0, Array.IndexOf(a, "chase") > 0, Array.IndexOf(a, "battle") > 0, Array.IndexOf(a, "asleep") > 0), "lively spawn " + a[2] + "/" + a[4]);
                    return true;
                }
                case "drop": PcRoaming.TestDrop(); return true;
                case "trace": PcLivelyField.Life.Trace = true; return true;
                case "peace":
                    for (int id = 1; id < 1000; id++) try { TrainerWork.SetWinFlag(id); } catch (Exception) { break; }
                    Log("lively peace: no trainer looks for a battle");
                    return true;
                case "hour":
                {
                    double ticks = (F(a[2]) - GameManager.elapsedTimeOfDay) / 24.0 * TimeSpan.TicksPerDay;
                    GameManager.tickOffset = (GameManager.tickOffset + (long)ticks + TimeSpan.TicksPerDay) % TimeSpan.TicksPerDay;
                    Log("lively hour " + GameManager.elapsedTimeOfDay.ToString("F1") + " " + GameManager.currentPeriodOfDay);
                    return true;
                }
                case "ask":
                {
                    var life = Lively(a[2]);
                    if (life != null && (life.Moving || life.Stepping) && t < 10f) return false;       // (not on the way)
                    var act = (LivelyAct)Enum.Parse(typeof(LivelyAct), a[3], true);
                    Check(life != null && life.Mind != null && life.Mind.Ask(act, life.Stage), "lively ask " + a[2] + " " + act);
                    return true;
                }
                case "wait":
                    return Wait(Doing(a[2], a[3], a.Length > 5 ? I(a[5]) : -1), t, F(a[4]), "lively wait " + a[2] + " " + a[3]);
                case "state":
                    LivelyLog("f");
                    for (int i = 0; i < PcRoaming.TestLives().Count; i++) LivelyLog("w" + i);
                    return true;
                case "zzz":
                {
                    int over = 0;
                    var all = PcRoaming.TestLives();
                    foreach (var life in all)
                    {
                        var b = life.Balloon;
                        if (b != null && b.Visible) over++;
                        var screen = Camera.main.WorldToViewportPoint(life.Owner.transform.position);
                        Log("lively zzz: " + life.Species + "/" + life.Form + " " + life.Stage.Shown + (b != null && b.Visible ? " balloon, " : " no balloon, ") + (b != null ? b.Measured : "never slept")
                            + (b != null ? ", tip " + (b.Tip.y - life.Owner.transform.position.y).ToString("F3") : "") + ", scale " + life.Owner.transform.lossyScale.y.ToString("F2")
                            + ", at " + (-life.Owner.transform.position.x).ToString("F1") + "," + life.Owner.transform.position.z.ToString("F1")
                            + ", screen " + (screen.x * Screen.width).ToString("F0") + "," + ((1f - screen.y) * Screen.height).ToString("F0"));
                    }
                    // what the canvas really shows
                    int drawn = 0;
                    foreach (var item in UnityEngine.Object.FindAnyObjectByType<FieldCanvas>().GetComponentsInChildren<RectTransform>())
                        if (item.name == "balloon") drawn++;
                    Check(drawn == over && (a.Length < 3 || drawn == I(a[2])), "lively zzz: " + drawn + " balloons on the canvas, " + over + " Pokemon with one");
                    return true;
                }
                case "scale":
                    Lively(a[2]).Owner.transform.localScale *= F(a[3]);
                    return true;
                case "cam":
                {
                    var life = Lively(a[2]);
                    if (viewCam != null) UnityEngine.Object.Destroy(viewCam.gameObject);
                    viewCam = null;
                    var owner = life != null ? life.Owner : a[2] == "f" ? PartnerObject() : null;
                    if (owner == null || Camera.main == null) { Check(false, "lively cam: nobody"); return true; }
                    var go = new GameObject("PcTestViewCam");
                    viewCam = go.AddComponent<Camera>();
                    viewCam.CopyFrom(Camera.main);
                    viewCam.depth = Camera.main.depth + 50;
                    viewCam.nearClipPlane = .05f;
                    viewCam.fieldOfView = 40f;
                    var follow = go.AddComponent<PcLivelyCam>();
                    follow.Target = owner.transform;
                    follow.Offset = Quaternion.Euler(0f, owner.transform.eulerAngles.y + F(a[3]), 0f) * new Vector3(0f, F(a[5]), F(a[4]));
                    return true;
                }
                case "ledge":
                {
                    int skip = a.Length > 2 ? I(a[2]) : 0;
                    var grid = Player.gridPosition;
                    var found = new List<Vector2Int>();
                    for (int x = -90; x <= 90; x++)
                        for (int y = -90; y <= 90; y++)
                        {
                            var cell = grid + new Vector2Int(x, y);
                            if (cell.x < 0 || cell.y < 2) continue;
                            bool free = true;
                            for (int k = 1; k <= 4 && free; k++) free = Cell(cell + new Vector2Int(0, -k), out int c) && !AttributeID.MATR_IsJumpDown(c);
                            for (int k = 1; k <= 3 && free; k++) free = Cell(cell + new Vector2Int(0, k), out _);
                            if (free && AttributeID.MATR_IsJumpDown(LedgeCode(cell))) found.Add(cell);
                        }
                    found.Sort((p, q) => (p - grid).sqrMagnitude.CompareTo((q - grid).sqrMagnitude));
                    Check(found.Count > skip, "lively ledge " + skip + " of " + found.Count);
                    if (found.Count <= skip) return true;
                    var top = found[skip] + new Vector2Int(0, -3);
                    var at = new Vector3(-top.x, Player.transform.position.y + 8f, top.y);
                    at.y = PcRoaming.GroundY(at, at.y);
                    Player.SetPositionDirect(at);
                    Log("lively ledge at " + found[skip] + ", the player at " + at.ToString("F1"));
                    return true;
                }
                case "cost":
                    if (a[2] == "start") { costFrom = Time.frameCount; PcLively.Cost.Start(); return true; }
                    PcLively.Cost.Stop(out double ms, out long bytes);
                    int frames = Math.Max(1, Time.frameCount - costFrom);
                    Log("lively cost: " + (ms / frames).ToString("F3") + " ms and " + (bytes / frames) + " bytes a frame over " + frames + " frames, " + PcRoaming.TestLives().Count + " wild"
                        + (PcLivelyField.Follower != null ? " + the follower" : ""));
                    return true;
            }
            Check(false, "lively: what is " + a[1]);
            return true;
        }

        static int costFrom;

        static int LedgeCode(Vector2Int cell) { GameManager.GetAttribute(cell, out int code, out int stop); return code; }
        static bool Cell(Vector2Int cell, out int code)
        {
            GameManager.GetAttribute(cell, out code, out int stop);
            return stop == 0;
        }

        static GameObject PartnerObject()
        {
            var c = FieldManager.fwMng != null ? FieldManager.fwMng.GetPartnerPokeController() : null;
            return c != null ? c.gameObject : null;
        }

        static PcLivelyField.Life Lively(string who)
        {
            if (who == "f") return PcLivelyField.Follower;
            if (who == "p") return PcLivelyField.LastPeer;
            var all = PcRoaming.TestLives();
            int n = I(who.Substring(1));
            return n < all.Count ? all[n] : null;
        }

        static bool Doing(string who, string acts, int part)
        {
            var life = Lively(who);
            if (life == null) return acts == "Nobody";
            return Array.IndexOf(acts.Split('|'), life.Stage.Shown.ToString()) >= 0 && (part < 0 || life.Part == part);
        }

        static void LivelyLog(string who)
        {
            var life = Lively(who);
            if (life == null) { Log("lively " + who + ": -"); return; }
            var has = new List<string>();
            foreach (LivelyAct act in Enum.GetValues(typeof(LivelyAct)))
                if (life.Stage.Has(act)) has.Add(act + (life.Stage.Imported(act) ? "*" : ""));
            Log("lively " + who + ": " + life.Species + "/" + life.Form + " " + life.Stage.Shown + " part " + life.Part + (life.Mind != null ? " at " + life.Mind.Time.ToString("F1") + " " + life.Mind.Feeling : " (a peer's)")
                + (life.Stage.OnModel ? " imported model" : " own model") + (life.Stage.Water ? " swims" : "") + (life.Moving ? " moves" : "")
                + " y " + life.Owner.transform.position.y.ToString("F2") + "; has " + string.Join(" ", has) + " (* imported)" + (life.Owner.GetComponentInChildren<PcBattleModel>() is { } drawn ? "; the loop is for " + drawn.Stride.ToString("F2") + " m/s" : ""));
        }

        static bool LivelyAssert(string[] a)
        {
            if (a[1].ToLowerInvariant() != "lively") return false;
            var life = Lively(a[2]);
            Check(Doing(a[2], a[3], a.Length > 4 ? I(a[4]) : -1), "lively " + a[2] + " is " + a[3] + " (" + (life == null ? "nobody" : life.Stage.Shown + " part " + life.Part) + ")");
            return true;
        }
    }

    sealed class PcLivelyCam : MonoBehaviour
    {
        internal Transform Target;
        internal Vector3 Offset;
        void LateUpdate()
        {
            if (Target == null) return;
            transform.position = Target.position + Offset;
            transform.LookAt(Target.position + Vector3.up * Mathf.Min(.8f, Offset.y * .5f));
        }
    }
}
#endif
