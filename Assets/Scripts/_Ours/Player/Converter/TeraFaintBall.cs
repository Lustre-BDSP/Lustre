// PC platform layer: import the original hand-held ball models for Violet recall.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class TeraFaintBall
    {
        // Pml.BallId and Violet's ob02NN agree through Beast Ball. BDSP's
        // Park Ball occupies the same slot as a different object in Violet.
        static readonly string[] names={
            "master","ultra","great","monster","safari","net","dive","nest","repeat","timer","luxury","premier",
            "dusk","heal","quick","cherish","fast","level","lure","heavy","love","friend","moon","sport","dream","parallel"
        };
        const string Standard="system_resource/gfx2/shader/NX64/env_titan/material/standard";
        internal static string Stem(int ball)
        {
            if (ball<1 || ball>names.Length) return null;
            string id="ob02"+ball.ToString("D2",CultureInfo.InvariantCulture);
            return "chara/model_ob/"+id+"_"+names[ball-1]+"ball/"+id+"_00";
        }

        internal readonly TrinityModel Model;
        internal readonly int Program;
        internal readonly string DirectoryName;

        internal TeraFaintBall(string stem,Func<string,byte[]> read)
        {
            DirectoryName=stem.Substring(0,stem.LastIndexOf('/')+1);
            Model=TrinityModel.Load(ext=>read(stem+"."+ext),tangents:true);
            if (Model.Parts.Count==0 || Model.Parts.Any(p=>p.Tangent==null) ||
                Model.Surfaces.Count!=1 || !Model.Bones.Any(b=>b.Name=="loc_attach"))
                throw new InvalidDataException("Unexpected recall ball model");
            var material=new TrinityTable(read(stem+".trmtr")).Children(1).Only();
            var pass=material.Children(1).Only();
            if (pass.Text(0)!="Standard" || !Model.Surfaces.ContainsKey(material.Text(0)))
                throw new InvalidDataException("Unexpected recall ball material");
            Program=TeraScene.Trainer.Program(new TrinityTable(read(Standard+".trsha")),pass,read(Standard+".bnsh"));
        }

        // Run after WriteTrainer. The Tera orb and ordinary balls share
        // Standard.bnsh, but their static switches select different programs.
        internal static int Write(TrinityArchive archive,string folder,Func<bool> cancelled)
        {
            string manifest=Path.Combine(folder,Path.ChangeExtension(TeraMedia.FileName(Standard+".bnsh"),"orb"));
            if (!File.Exists(manifest)) return 0;
            var programs=new SortedSet<int>();
            using (var reader=new BinaryReader(File.OpenRead(manifest)))
            {
                if (reader.ReadString()!="standard") throw new InvalidDataException("Missing Standard ball bindings");
                int count=reader.ReadInt32();
                if (count is <1 or >5 || reader.BaseStream.Length-reader.BaseStream.Position!=4*count)
                    throw new InvalidDataException("Unexpected Standard binding count");
                for (int i=0;i<count;i++) programs.Add(reader.ReadInt32());
            }
            var shared=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            int written=0;
            for (int id=1;id<=names.Length;id++)
            {
                string stem=Stem(id);
                if (!archive.Has(stem+".trmdl")) continue;
                var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
                byte[] Read(string path)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    var cache=path==Standard+".bnsh" || path==Standard+".trsha" ? shared : files;
                    if (!cache.TryGetValue(path,out var bytes)) cache.Add(path,bytes=archive.Read(path));
                    return bytes;
                }
                Read(stem+".trmdl");
                var ball=new TeraFaintBall(stem,Read);
                foreach (var surface in ball.Model.Surfaces.Values)
                    foreach (var map in surface.Maps.Values)
                        Read(ball.DirectoryName+map.File);
                programs.Add(ball.Program);
                foreach (var file in files) File.WriteAllBytes(Path.Combine(folder,TeraMedia.FileName(file.Key)),file.Value);
                written+=files.Count;
            }
            if (programs.Count>5) throw new InvalidDataException("Unexpected recall ball program count");
            if (written>0)
            {
                using var writer=new BinaryWriter(File.Create(manifest));
                writer.Write("standard");
                writer.Write(programs.Count);
                foreach (int program in programs) writer.Write(program);
            }
            return written;
        }
    }
}
