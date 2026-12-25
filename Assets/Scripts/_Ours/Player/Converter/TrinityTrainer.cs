// PC platform layer: source the local trainer gesture, hand rig and accessory.
using System;
using System.IO;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class TrinityTrainer
    {
        internal const string ShortMotion="01050_mg_transform01.tranm";
        static readonly string[] Actions = {
            "01053_mg_transform02_start", "01054_mg_transform02_loop", "01055_mg_transform02_end"
        };
        static readonly string[] Parts = { "trmsh", "trmbf", "trmtr" };
        public readonly TrinityModel Hands, Bracelet;
        public readonly TrinityTexture Albedo;
        public readonly TrinityMotion[] Motion;

        internal sealed class CameraClip
        {
            public readonly TrinityMotion.Track Rotation, Position;
            public readonly int Frames, Fps;
            public readonly float Fov;

            public CameraClip(byte[] data)
            {
                var root = new TrinityTable(data);
                var header = root.Table(0);
                var camera = root.Table(1);
                var pose = camera.Table(2);
                Frames = header.Int(1);
                Fps = header.Int(2);
                Fov = BitConverter.Int32BitsToSingle(camera.Table(1).Table(5).Int(0));
                if (pose.U8(0) != 2 || pose.U8(2) != 2 || Frames < 1 || Fps < 1 ||
                    !(Fov > .01f && Fov < 3) || pose.Table(1).Count(0,6) != Frames ||
                    pose.Table(3).Count(0,12) != Frames)
                    throw new InvalidDataException("Invalid trainer camera track");
                Rotation = new TrinityMotion.Track(pose.Table(1).Elements(0,6), null, true);
                Position = new TrinityMotion.Track(pose.Table(3).Elements(0,12), null, false);
            }
        }

        public static void Prepare(TrinityArchive source, string directory)
        {
            const string actor = "ik_chara/model_pc_base/model/p0_base.trskl";
            const string hands = "ik_chara/model_pc/p0_glv0000_00_barehands/p0_glv0000_00.";
            const string bracelet = "ik_chara/model_ob/ob0001_00_bangle/ob0001_00.";
            const string albedo = "ik_chara/share/bangle/sh_bangle_00_alb/sh_bangle_00_alb.bntx";
            const string motion = "ik_chara/motion_pc/base/p0_00_";
            if (!source.Has(actor) || !source.Has(albedo)) return;
            foreach (string part in Parts)
                if (!source.Has(hands + part) || !source.Has(bracelet + part)) return;
            foreach (string action in Actions)
                if (!source.Has(motion + action + ".tranm")) return;
            if (!source.Has(bracelet + "trskl")) return;
            void Save(string file, string path) => File.WriteAllBytes(Path.Combine(directory, file), source.Read(path));
            // Bare hands are a clothing part. Their joint indices refer to the
            // player's base rig, whereas the bracelet has its own skeleton.
            const string camera = "ik_demo/ee/m_shinka_pc/m_shinka_pc_p0_00_01053_mg_transform02_start.trcma";
            if (source.Has(camera)) Save("trainer.trcma", camera);
            if (source.Has(motion+ShortMotion)) Save(ShortMotion,motion+ShortMotion);
            Save("hands.trskl", actor);
            Save("bracelet.trskl", bracelet + "trskl");
            foreach (string part in Parts)
            {
                Save("hands." + part, hands + part);
                Save("bracelet." + part, bracelet + part);
            }
            Save("bracelet.bntx", albedo);
            foreach (string action in Actions) Save(action + ".tranm", motion + action + ".tranm");
        }

        public TrinityTrainer(Func<string,byte[]> read)
        {
            Hands = TrinityModel.Load(ext => read("hands." + ext));
            Bracelet = TrinityModel.Load(ext => read("bracelet." + ext));
            Albedo = new TrinityTexture(read("bracelet.bntx"));
            Motion = Array.ConvertAll(Actions, action => new TrinityMotion(read(action + ".tranm")));
        }
    }
}
