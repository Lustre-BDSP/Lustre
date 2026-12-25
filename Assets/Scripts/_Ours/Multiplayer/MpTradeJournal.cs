#if !SWITCH
// Multiplayer: the record of a trade on its way, as a file (MpTrade has the rules for it). No game types: the checks in
// tools/tests/UpdateChecks.cs run it outside the game.
//
// A trade that stopped half way is settled from this file at the next chance, so nothing here loses one. One trade, one file:
// trade.journal, and trade.journal.2, .3 ... when a new trade begins while an older record still waits (it belongs to another save, or a newer
// Lustre wrote it). A record that is damaged gets a name of its own (trade.journal.unread-<date>), and the player is told.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Udpr.Multiplayer
{
    public sealed class MpTradeJournal
    {
        const byte Version = 1;
        const int Max = 1024;
        static readonly byte[] Magic = { (byte)'U', (byte)'D', (byte)'T', (byte)'J' };

        public byte State;            // 1 confirmed, 2 committed
        public uint Deal, Trainer, TheirTrainer;
        public string Name, Other;
        public byte[] Session;        // 32
        public int Tray, Pos;         // tray -1: the party
        public byte[] MyHash;         // 32
        public byte[] TheirCore;

        /// <summary>Records that wait but cannot be used: a newer Lustre's stay where they are, a damaged one is put aside under this name, and
        /// one that cannot be opened now (Closed) has to be asked for again.</summary>
        public struct Unused { public bool Newer; public string Damaged; public bool Closed; }

        bool Same(MpTradeJournal o) => o != null && Deal == o.Deal && Trainer == o.Trainer && Session.AsSpan().SequenceEqual(o.Session);

        byte[] ToBytes() => new MpWriter(Max).Raw(Magic).U8(Version).U8(State).U32(Deal).Raw(Session).U32(Trainer).Utf8(Name, 64)
            .U16(Tray < 0 ? 0xFFFF : Tray).U16(Pos).Raw(MyHash).U32(TheirTrainer).Utf8(Other, 64).Bytes16(TheirCore).ToArray();

        static MpTradeJournal Parse(byte[] bytes, int coreBytes, out bool newer)
        {
            var r = new MpReader(bytes);
            newer = r.Expect(Magic) && r.U8(out var version) && version > Version;
            if (newer) return null;
            r = new MpReader(bytes);
            var j = new MpTradeJournal();
            if (!r.Expect(Magic) || !r.U8(out _) || !r.U8(out j.State) || !r.U32(out j.Deal) || !r.Bytes(32, 32, out j.Session)
                || !r.U32(out j.Trainer) || !r.Utf8(64, out j.Name) || !r.U16(out var tray) || !r.U16(out var pos) || !r.Bytes(32, 32, out j.MyHash)
                || !r.U32(out j.TheirTrainer) || !r.Utf8(64, out j.Other) || !r.Bytes16(coreBytes, out j.TheirCore) || !r.End()
                || (j.State != 1 && j.State != 2) || j.TheirCore.Length != coreBytes) return null;
            j.Tray = tray == 0xFFFF ? -1 : tray;
            j.Pos = pos;
            return j;
        }

        // trade.journal and the numbered ones beside it
        static List<string> Files(string path)
        {
            var found = new List<string>();
            string folder = Path.GetDirectoryName(path), name = Path.GetFileName(path);
            if (!Directory.Exists(folder)) return found;
            foreach (var f in Directory.GetFiles(folder, name + "*"))
            {
                string end = Path.GetFileName(f).Substring(name.Length);
                if (end.Length == 0 || end[0] == '.' && int.TryParse(end.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out _)) found.Add(f);
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        static string Free(string path)
        {
            for (int i = 2; ; i++)
                if (!File.Exists(path + "." + i.ToString(CultureInfo.InvariantCulture))) return path + "." + i.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The records that can be used, trades that are done before those that may not be.</summary>
        public static List<MpTradeJournal> Read(string path, int coreBytes, out Unused unused)
        {
            unused = default;
            var all = new List<MpTradeJournal>();
            foreach (var f in Files(path))
                try
                {
                    byte[] bytes;
                    using (var o = File.OpenRead(f))
                    {
                        bytes = new byte[o.Length <= 64 * 1024 ? o.Length : Magic.Length + 1];      // (of one that is too long for this version the version)
                        o.ReadExactly(bytes);
                    }
                    var j = Parse(bytes, coreBytes, out bool newer);
                    if (j != null) { all.Add(j); continue; }
                    if (newer) { unused.Newer = true; continue; }
                    string aside = path + ".unread-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                    File.Move(f, aside);
                    unused.Damaged = aside;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { unused.Closed = true; }
            return all.OrderByDescending(j => j.State).ToList();
        }

        /// <summary>Writes this trade's record over its own earlier one. Any other record there keeps its content under the next free number.</summary>
        public void Write(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string part = path + ".tmp";
            using (var f = new FileStream(part, FileMode.Create, FileAccess.Write))
            {
                f.Write(ToBytes());
                f.Flush(true);
            }
            if (File.Exists(path) && !Same(Parse(File.ReadAllBytes(path), TheirCore.Length, out _))) File.Move(path, Free(path));
            File.Move(part, path, true);
        }

        /// <summary>This trade is over: its record goes, and no other one.</summary>
        public void Delete(string path)
        {
            foreach (var f in Files(path))
                if (Same(Parse(File.ReadAllBytes(f), TheirCore.Length, out _))) File.Delete(f);
        }
    }
}
#endif
