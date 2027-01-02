// What came of a model's extra takes, in numbers: for comparing two versions of Lustre, or a phone with a PC (the test command "takes",
// PcTestTakes.cs). One line per take: where it went, whether it leaves the place of the idle, and the sums of its keys.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    internal static class PcTakesCheck
    {
        [ThreadStatic] static MotionVariants last;
        /// <summary>Where the poses of every take go (first, middle and last frame of all joints, as floats); null: nowhere.</summary>
        internal static Stream Poses;

        internal static void Begin() => MotionVariants.Told = v => last = v;
        internal static void End() { MotionVariants.Told = null; Poses?.Dispose(); Poses = null; }

        /// <summary>An imported model: its battle or field takes, and on the field its livelier motions too. Any thread.</summary>
        internal static string Model(string index, bool field, int species, int look, string lively)
        {
            last = null;
            var (model, unit) = PcBattleModel.LoadForCheck(index, field, species, look);
            string name = (field ? "dexf " : "dexb ") + species + "_" + look;
            return Report(name, lively == null ? null : LivelyFile.Open(lively), _ => model, unit, null);
        }

        /// <summary>One of BDSP's own models. The main thread.</summary>
        internal static string Native(string name, GameObject owner, Transform root, AnimationClip[] clips, string file, string lively)
        {
            last = null;
            var takes = PcNativeTakes.BuildForCheck(owner, root, clips, file);
            return Report(name, lively == null ? null : LivelyFile.Open(lively), takes.LivelyRig, 1, takes.Stands());
        }

        static string Report(string name, LivelyFile lively, Func<TrinityModel, TrinityModel> rig, float unit, TrinityMotion stands)
        {
            var text = new StringBuilder();
            using var poses = new MemoryStream();
            using var w = new BinaryWriter(poses);
            w.Write(name);
            void Take(string slot, TrinityMotion motion, string mark)
            {
                text.Append(name).Append('\t').Append(slot).Append('\t').Append(mark);
                foreach (var part in motion.Sections())
                {
                    double turns = 0, places = 0, sizes = 0;
                    int tracks = 0;
                    var v = new float[4];
                    foreach (var bone in part.Bones)
                        for (int j = 0; j < 3; j++)
                        {
                            var track = bone.Value[j];
                            if (track == null) continue;
                            tracks++;
                            double sum = 0;
                            foreach (float f in track.values) sum += f;
                            sum /= track.values.Length;
                            if (j == 0) sizes += sum; else if (j == 1) turns += sum; else places += sum;
                            if (Poses == null) continue;
                            for (int i = 0; i < 3; i++)
                            {
                                track.Sample((part.Frames - 1) * i / 2f, v);
                                for (int k = 0; k < (j == 1 ? 4 : 3); k++) w.Write(v[k]);
                            }
                        }
                    text.Append(string.Format(CultureInfo.InvariantCulture, "\t{0}f{1} {2} {3:F5} {4:F5} {5:F5}", part.Frames, part.Fps, tracks, sizes, turns, places));
                }
                text.Append('\n');
            }
            if (last == null) text.Append(name).Append("\tno takes\n");
            else
            {
                text.Append(name).Append("\tleft out\t").Append(string.Join(",", last.Rested)).Append('\n');
                foreach (var group in last.Groups)
                    for (int i = 0; i < group.Value.Count; i++) Take(group.Key + " " + i, group.Value[i], last.Away.Contains(group.Value[i]) ? "away" : "here");
            }
            if (lively != null)
                foreach (var (set, clip) in lively.Entries.Keys)
                {
                    var on = rig(lively.Rigs[lively.Entries[(set, clip)].Rig]);
                    var motion = on == null ? null : lively.Load(set, clip, on, unit, stands != null, stands);
                    if (motion == null) text.Append(name).Append('\t').Append(set).Append('.').Append(clip).Append("\tdoes not fit\n");
                    else Take(set + "." + clip, motion, "lively");
                }
            if (Poses != null) lock (Poses) { w.Flush(); var head = new BinaryWriter(Poses); head.Write((int)poses.Length); poses.WriteTo(Poses); }
            return text.ToString();
        }
    }
}
#endif
