// The sounds an Alpha Pokemon makes when it appears and when it notices the player, from the player's own dump: Legends: Z-A, else Legends:
// Arceus. Written to NatDex/Alpha/<name>.wav for PcAlphaSound; a game that lacks one leaves it to the next.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    static class AlphaSounds
    {
        internal const string Folder="Alpha";
        internal static readonly string[] Files={"roar","found"};

        // The games' own event names (Z-A: the effect and icon scenes name them; Arceus has the same roar event).
        static readonly (string file,string name)[] Events={
            ("roar","PLAY_PM_FX_OYABUN_ROAR"),("found","PLAY_BA_SYS_FOUND_OYABUN")
        };

        internal static int Write(string za,string la,string dir,Action<string> say)
        {
            var from=new List<(string game,string folder,string[] banks,string[] packs)>();
            if (za!=null) from.Add(("Legends Z-A",Path.Combine(za,"romfs","audio","wwise","bin","Switch"),
                new[]{"PM.bnk","BATTLE_SYSTEM.bnk"},new[]{"Stream.pck","Stream_dlc.pck"}));
            if (la!=null) from.Add(("Legends Arceus",Path.Combine(la,"romfs","bin","sound","NX64","wwise","bank"),
                new[]{"PM_NORMAL.bnk","BATTLE_SYSTEM.bnk"},new[]{"Default.pck"}));
            string folder=Path.Combine(dir,Folder);
            int written=0;
            foreach (var (file,name) in Events)
                foreach (var game in from)
                {
                    try
                    {
                        if (!One(game.folder,game.banks,game.packs,name,folder,file,say)) continue;
                        written++;
                        say($"Alpha Pokémon sound {file} from {game.game}");
                        break;
                    }
                    catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or ArgumentException or KeyNotFoundException
                        or OverflowException))
                    {
                        if (SourceFiles.IsFile(e)) SourceFiles.Left(say,$"the sound of Alpha Pokémon {name}",e);
                        else say($"Alpha Pokémon sound {file} from {game.game}: {SourceFiles.Why(e)}");
                    }
                }
            return written;
        }

        static bool One(string source,string[] banks,string[] packs,string name,string folder,string file,Action<string> say)
        {
            uint id=NatDexVoice.Hash(name);
            foreach (string bankName in banks)
            {
                string path=Path.Combine(source,bankName);
                if (!File.Exists(path)) continue;
                var bank=new NatDexVoice.Bank(path);
                if (!bank.Nodes.ContainsKey(id)) continue;
                foreach (string pack in packs)
                    // (Stream_dlc: only with the expansion)
                    if (File.Exists(Path.Combine(source,pack)) || !pack.Contains("dlc"))
                        bank.Package(Path.Combine(source,pack),say,"sounds of Alpha Pokémon");
                // The event can also start a controller rumble, a much shorter sound object: the heard one is the longest.
                var media=bank.SkillParts(name).Select(p=>p.media).Where(m=>m!=null).OrderByDescending(m=>m.Length).FirstOrDefault();
                if (media==null) continue;
                Directory.CreateDirectory(folder);
                var pcm=Stereo(NatDexMoveMedia.DecodeWave(media,path));
                NatDexMoveMedia.WaveLayout(pcm);
                File.WriteAllBytes(Path.Combine(folder,file+".wav"),pcm);
                return true;
            }
            return false;
        }

        /// <summary>Z-A's roar has four channels (front and rear pairs): the rear ones go quieter into the front ones. One or two
        /// channels stay as they are. PCM16 with a plain header (NatDexMoveMedia.DecodeWave).</summary>
        internal static byte[] Stereo(byte[] wave)
        {
            if (wave.Length<44) throw new InvalidDataException("Expected PCM16 audio");
            int channels=BitConverter.ToUInt16(wave,22);
            if (channels!=4 || BitConverter.ToUInt16(wave,34)!=16) return wave;
            int frames=(wave.Length-44)/8;
            var output=new byte[44+frames*4];
            Buffer.BlockCopy(wave,0,output,0,44);
            void Put(int at,int value,int size) { for (int i=0;i<size;i++) output[at+i]=(byte)(value>>(8*i)); }
            Put(4,output.Length-8,4);
            Put(22,2,2);
            Put(28,BitConverter.ToInt32(wave,24)*4,4);
            Put(32,4,2);
            Put(40,frames*4,4);
            for (int i=0;i<frames;i++)
                for (int side=0;side<2;side++)
                {
                    int front=BitConverter.ToInt16(wave,44+i*8+side*2),rear=BitConverter.ToInt16(wave,48+i*8+side*2);
                    Put(44+i*4+side*2,Math.Clamp((front*10+rear*7)/14,short.MinValue,short.MaxValue),2);
                }
            return output;
        }
    }
}
#endif
