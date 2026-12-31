#if !SWITCH
// National Dex: fused Pokemon (Kyurem with Reshiram or Zekrom, Necrozma with Solgaleo or Lunala, Calyrex with Glastrier or
// Spectrier). The rules follow Pokemon Shield and, for the moves, Pokemon Violet: which item takes which Pokemon, one partner per item, the item
// turning into its "separate" twin while a fusion exists, and the moves that come and go. The Bag's part is FormItems.
//
// WHERE THE PARTNER LIVES. In the save itself (SaveData.bin), in PlayerWork.SaveData.tvDataOld: 2,956 bytes at offset 630,032
// that held the TV data of the game's first versions. No method of the game or of Lustre reads or writes that field; the game
// loads it and writes it back as it is, so the partner is in the same file and the same write as the party and the boxes:
// quitting at any moment leaves both or neither, and a backup, an exported or an imported save has it.
// THIS FIELD IS TAKEN. Nothing else may use it.
//   header, 16 bytes: "LFUS", u16 layout version (1), u16 slots (4), u32 0, u32 CRC-32 of the 12 bytes before
//   slot, 364 bytes:  "FUSE" (all zero = empty), u16 the fused Pokemon's species, u16 the partner's species,
//                     u32 + u32 the fused Pokemon's id and personal value, 344 bytes the partner as the save stores a party
//                     member, u32 CRC-32 of the 360 bytes before
// A save holds leftovers there (old TV data, whatever memory held): without the marks above that is "no fusion", and nothing is
// written before the first fusion. A damaged record is never cleared or written over: it is logged, and fusing and separating
// are refused with a message.
using System;
using Pml;
using Pml.PokePara;

namespace NatDex
{
    public static class Fusion
    {
        public const int BlockSize = 2956;
        const int Layout = 1, Slots = 4, HeaderSize = 16, SlotSize = 364, DataSize = PokemonParam.DATASIZE;
        static readonly byte[] BlockMark = { (byte)'L', (byte)'F', (byte)'U', (byte)'S' };
        static readonly byte[] SlotMark = { (byte)'F', (byte)'U', (byte)'S', (byte)'E' };

        /// <summary>One fusion: the item that makes it, its twin that undoes it, the partner's slot, the two Pokemon, the form, and
        /// the move the fused Pokemon learns (0: its moves change with the form, FormMoves).</summary>
        public readonly struct Rule
        {
            public readonly int Fuse, Split, Slot, Host, Partner, Form, Move;
            public Rule(int fuse, int split, int slot, int host, int partner, int form, int move)
            { Fuse = fuse; Split = split; Slot = slot; Host = host; Partner = partner; Form = form; Move = move; }
        }

        public static readonly Rule[] Rules =
        {
            new Rule(628, 629, 0, 646, 643, 1, 0),        // DNA Splicers: Kyurem + Reshiram
            new Rule(628, 629, 0, 646, 644, 2, 0),        //               Kyurem + Zekrom
            new Rule(943, 945, 1, 800, 791, 1, 713),      // N-Solarizer: Necrozma + Solgaleo, Sunsteel Strike
            new Rule(944, 946, 2, 800, 792, 2, 714),      // N-Lunarizer: Necrozma + Lunala, Moongeist Beam
            new Rule(1590, 1591, 3, 898, 896, 1, 824),    // Reins of Unity: Calyrex + Glastrier, Glacial Lance
            new Rule(1590, 1591, 3, 898, 897, 2, 825),    //                 Calyrex + Spectrier, Astral Barrage
        };

        // Moves that change with Kyurem's form: base, White, Black.
        static readonly int[][] KyuremMoves = { new[] { 184, 558, 559 }, new[] { 549, 554, 553 } };

        /// <summary>The fusion this Pokemon is in, or null.</summary>
        public static Rule? Of(CoreParam pp)
        {
            if (pp == null || pp.IsNull()) return null;
            int species = (int)pp.GetMonsNo(), form = pp.GetFormNo();
            foreach (var r in Rules)
                if (r.Host == species && r.Form == form) return r;
            return null;
        }

        public static bool IsFused(CoreParam pp) => Of(pp) != null;

        // ---------------------------------------------------------------- the record in the save

        public enum State { Empty, Stored, Damaged }

        static byte[] Block
        {
            get => PlayerWork.instance?._saveData.tvDataOld;
            set => PlayerWork.instance._saveData.tvDataOld = value;
        }

        static bool Marked(byte[] b, int at, byte[] mark)
        {
            for (int i = 0; i < mark.Length; i++)
                if (b[at + i] != mark[i]) return false;
            return true;
        }

        static int At(int slot) => HeaderSize + slot * SlotSize;

        // Any of the marks makes the block ours, so a block with one damaged mark is still seen as damaged, not as leftovers.
        static bool Ours(byte[] b)
        {
            if (b == null || b.Length != BlockSize) return false;
            if (Marked(b, 0, BlockMark)) return true;
            for (int s = 0; s < Slots; s++)
                if (Marked(b, At(s), SlotMark)) return true;
            return false;
        }

        static bool HeaderGood(byte[] b) => Marked(b, 0, BlockMark) && BitConverter.ToUInt16(b, 4) == Layout &&
            BitConverter.ToUInt16(b, 6) == Slots && BitConverter.ToUInt32(b, 12) == Crc(b, 0, 12);

        static uint Crc(byte[] b, int from, int count) => global::ZukanWorkEx.Crc32Of(b, from, count);

        public static State Look(int slot) => Look(Block, slot, out _);

        static State Look(byte[] b, int slot, out string why)
        {
            why = null;
            if (!Ours(b)) return State.Empty;
            if (!HeaderGood(b)) { why = "the header is damaged or from a newer Lustre"; return State.Damaged; }
            int o = At(slot);
            bool any = false;
            for (int i = 0; i < SlotSize && !any; i++) any = b[o + i] != 0;
            if (!any) return State.Empty;
            if (!Marked(b, o, SlotMark)) { why = "the slot's mark is damaged"; return State.Damaged; }
            if (BitConverter.ToUInt32(b, o + SlotSize - 4) != Crc(b, o, SlotSize - 4)) { why = "the slot's checksum does not fit"; return State.Damaged; }
            return State.Stored;
        }

        /// <summary>After a save is loaded: a damaged record is logged (once per load), nothing is changed.</summary>
        public static void Loaded()
        {
            try
            {
                var b = Block;
                if (!Ours(b)) return;
                for (int s = 0; s < Slots; s++)
                    if (Look(b, s, out string why) == State.Damaged)
                        Log("the save's fusion record, slot " + s + ": " + why + ". Its bytes are kept as they are.");
            }
            catch (Exception e) { Log("record not read: " + e.GetType().Name); }
        }

        /// <summary>A new game: a record of the save that was loaded before does not carry over.</summary>
        public static void NewGame()
        {
            if (Ours(Block)) Block = new byte[BlockSize];
        }

        static void Log(string s) => UnityEngine.Debug.LogWarning("[Fusion] " + s);

        static void Put(byte[] b, int o, uint v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
        }

        // The block with this slot filled (data) or emptied (null); the live one is replaced only when the result reads back.
        static bool Write(int slot, Rule rule, PokemonParam host, byte[] data)
        {
            var old = Block;
            var b = Ours(old) ? (byte[])old.Clone() : new byte[BlockSize];
            Buffer.BlockCopy(BlockMark, 0, b, 0, 4);
            Put(b, 4, Layout | Slots << 16);
            Put(b, 8, 0);
            Put(b, 12, Crc(b, 0, 12));
            int o = At(slot);
            Array.Clear(b, o, SlotSize);
            if (data != null)
            {
                Buffer.BlockCopy(SlotMark, 0, b, o, 4);
                Put(b, o + 4, (uint)rule.Host | (uint)rule.Partner << 16);
                Put(b, o + 8, host.GetID());
                Put(b, o + 12, host.GetPersonalRnd());
                Buffer.BlockCopy(data, 0, b, o + 16, DataSize);
                Put(b, o + SlotSize - 4, Crc(b, o, SlotSize - 4));
            }
            if (Look(b, slot, out _) != (data != null ? State.Stored : State.Empty)) return false;
            Block = b;
            return true;
        }

        /// <summary>The stored partner of this fused Pokemon, or null with the reason.</summary>
        public static PokemonParam Partner(PokemonParam host, Rule rule, out string why)
        {
            var b = Block;
            var state = Look(b, rule.Slot, out why);
            if (state == State.Empty) { why = "no record"; return null; }
            if (state == State.Damaged) return null;
            int o = At(rule.Slot);
            if (BitConverter.ToUInt16(b, o + 4) != rule.Host || BitConverter.ToUInt16(b, o + 6) != rule.Partner ||
                BitConverter.ToUInt32(b, o + 8) != host.GetID() || BitConverter.ToUInt32(b, o + 12) != host.GetPersonalRnd())
            { why = "the record belongs to another fused Pokemon"; return null; }
            var data = new byte[DataSize];
            Buffer.BlockCopy(b, o + 16, data, 0, DataSize);
            var p = new PokemonParam();
            p.Deserialize_Full(data);
            if (p.IsNull() || (int)p.GetMonsNo() != rule.Partner || p.IsEgg(EggCheckType.BOTH_EGG)) { why = "the stored Pokemon cannot be read"; return null; }
            why = null;
            return p;
        }

        /// <summary>A stored partner holds this item.</summary>
        internal static bool PartnerHolds(int item)
        {
            for (int s = 0; s < Slots; s++)
            {
                if (Look(s) != State.Stored) continue;
                var data = new byte[DataSize];
                Buffer.BlockCopy(Block, At(s) + 16, data, 0, DataSize);
                var p = new PokemonParam();
                p.Deserialize_Full(data);
                if (p.GetItem() == item) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- fusing and separating

        /// <summary>The fusion this item can start with this Pokemon (its partner still open).</summary>
        public static bool CanStart(PokemonParam pp, int item)
        {
            foreach (var r in Rules)
                if (r.Fuse == item && r.Host == (int)pp.GetMonsNo() && pp.GetFormNo() == 0) return !Missing.Is(r.Host, 0) && !Missing.Is(r.Host, r.Form);
            return false;
        }

        public static Rule? RuleFor(int item, int partner)
        {
            foreach (var r in Rules)
                if (r.Fuse == item && r.Partner == partner) return r;
            return null;
        }

        public static int SlotOf(int item) => Array.Find(Rules, r => r.Fuse == item || r.Split == item).Slot;
        public static bool IsFuseItem(int item) => Array.Exists(Rules, r => r.Fuse == item);
        public static bool IsSplitItem(int item) => Array.Exists(Rules, r => r.Split == item);

        /// <summary>Fuses two party members: the partner goes into the record, the item becomes its twin. All in one step, or
        /// nothing (false).</summary>
        public static bool Fuse(int hostIndex, int partnerIndex, Rule rule, out PokemonParam host)
        {
            var party = PlayerWork.playerParty;
            host = party.GetMemberPointer((uint)hostIndex);
            var partner = party.GetMemberPointer((uint)partnerIndex);
            if (hostIndex == partnerIndex || !CanStart(host, rule.Fuse) || (int)partner.GetMonsNo() != rule.Partner ||
                partner.IsEgg(EggCheckType.BOTH_EGG) || Missing.Keeps(partner) || ItemWork.GetItemInfo(rule.Fuse).count < 1) return false;
            if (Look(Block, rule.Slot, out string why) != State.Empty) { Log("not fused: the item's slot is in use" + (why != null ? " (" + why + ")" : "")); return false; }
            var data = new byte[DataSize];
            partner.Serialize_Full(data);
            if (!Write(rule.Slot, rule, host, data)) { Log("not fused: the record could not be written"); return false; }
            host.ChangeFormNo((ushort)rule.Form, null);
            party.RemoveMember((uint)partnerIndex);
            SwapItem(rule.Fuse, rule.Split);
            Changed(host);
            return true;
        }

        /// <summary>Separates a fused party member: the partner comes back as the party's last member. The moves of the fusion go
        /// (<paramref name="forgotten"/>); nothing changes when it returns false.</summary>
        public static bool Separate(int hostIndex, Rule rule, out PokemonParam host, out System.Collections.Generic.List<WazaNo> forgotten,
            out bool confusion, out string why)
        {
            forgotten = new System.Collections.Generic.List<WazaNo>();
            confusion = false;
            var party = PlayerWork.playerParty;
            host = party.GetMemberPointer((uint)hostIndex);
            var partner = Partner(host, rule, out why);
            // (a host the import lacks would stay fused, with its partner out of the record)
            if (partner != null && (Missing.Keeps(host) || Missing.Keeps(partner))) { partner = null; why = "one of the two is not in this import"; }
            if (partner == null) { Log("not separated: " + why); return false; }
            if (!party.AddMember(partner)) { why = "party"; return false; }
            var back = new byte[DataSize];
            var stored = new byte[DataSize];
            party.GetMemberPointer(party.GetMemberCount() - 1).Serialize_Full(back);
            Buffer.BlockCopy(Block, At(rule.Slot) + 16, stored, 0, DataSize);
            if (!back.AsSpan().SequenceEqual(stored) || !Write(rule.Slot, rule, host, null))
            {
                party.RemoveMember(party.GetMemberCount() - 1);
                why = "the partner did not come back unchanged";
                Log("not separated: " + why);
                return false;
            }
            host.ChangeFormNo(0, null);
            if (rule.Move != 0) Forget(host, (WazaNo)rule.Move, forgotten, ref confusion);
            SwapItem(rule.Split, rule.Fuse);
            Changed(host);
            ZukanWork.SetPoke(partner, DPData.GET_STATUS.GET);
            return true;
        }

        internal static void Changed(PokemonParam host)
        {
            ZukanWork.SetPoke(host, DPData.GET_STATUS.GET);
            FieldManager.fwMng?.CheckPartnerPokeChange(host, false);
        }

        // The last move left becomes Confusion instead of going.
        internal static void Forget(PokemonParam pp, WazaNo move, System.Collections.Generic.List<WazaNo> forgotten, ref bool confusion)
        {
            byte i = pp.GetWazaIndex(move);
            if (i >= 4) return;
            forgotten.Add(move);
            if (pp.GetWazaCount() == 1) { pp.SetWaza(i, (WazaNo)93); confusion = true; return; }
            pp.RemoveWaza(i);
            pp.CloseUpWazaPos();
        }

        /// <summary>Kyurem's moves follow its form (Scary Face / Fusion Flare / Fusion Bolt, Glaciate / Ice Burn / Freeze Shock),
        /// called as its form changes, before the new form is set.</summary>
        internal static void FormMoves(CoreParam pp, int nextForm)
        {
            if (pp.GetMonsNo() != (MonsNo)646 || nextForm > 2) return;
            foreach (var row in KyuremMoves)
                for (int form = 0; form < 3; form++)
                    if (form != nextForm) Replace(pp, (WazaNo)row[form], (WazaNo)row[nextForm]);
        }

        // The new move takes the old one's place: PP Ups stay, the PP left stay up to the new move's most.
        static void Replace(CoreParam pp, WazaNo old, WazaNo now)
        {
            byte i = pp.GetWazaIndex(old);
            if (i >= 4) return;
            uint left = pp.GetWazaPP(i), ups = pp.GetWazaPPUpCount(i);
            pp.SetWaza(i, now);
            pp.SetWazaPPUpCount(i, (byte)ups);
            pp.SetWazaPP(i, (byte)Math.Min(left, pp.GetWazaMaxPP(i)));
        }

        // The item keeps its place, marks and shortcut in the Bag when it turns into its twin.
        static void SwapItem(int from, int to)
        {
            var a = PlayerWork.GetItem(from);
            var b = PlayerWork.GetItem(to);
            if (a.Count == 1 && b.Count == 0)
            {
                PlayerWork.SetItem(to, a);
                PlayerWork.SetItem(from, b);
                var list = ItemWork._instance._categorizedItems[(int)ItemWork.GetItemInfo(from).Category];
                int i = list.IndexOf(ItemWork.GetItemInfo(from)), j = list.IndexOf(ItemWork.GetItemInfo(to));
                if (i >= 0 && j >= 0) (list[i], list[j]) = (list[j], list[i]);
            }
            else
            {
                ItemWork.SubItem(from, 1);
                ItemWork.AddItem(to, 1);
            }
            int key = PlayerWork.GetItemShortcutId((ushort)from);
            if (key >= 0) PlayerWork.SetItemShortcut(key, (ushort)to);
        }

        // ---------------------------------------------------------------- other players' Pokemon

        /// <summary>What a fused or once fused Pokemon cannot be: another ability than its form's, or a move only another of its
        /// forms has. Null = possible.</summary>
        public static string Impossible(CoreParam pp)
        {
            int species = (int)pp.GetMonsNo(), form = pp.GetFormNo();
            if (species != 646 && species != 800 && species != 898) return null;
            if (species == 800 && form == 3) return "a form that exists only in battle";
            if (form > 2) return null;
            bool own = false;
            for (int i = 0; i < 3; i++) own |= (int)CalcTool.GetTokuseiNo((MonsNo)species, (ushort)form, (byte)i) == (int)pp.GetTokuseiNo();
            if (!own && form != 0) return "ability " + (int)pp.GetTokuseiNo();
            for (byte i = 0; i < 4; i++)
            {
                int w = (int)pp.GetWazaNo(i);
                if (species == 646)
                {
                    foreach (var row in KyuremMoves)
                        for (int f = 1; f < 3; f++)
                            if (f != form && row[f] == w) return "move " + w;
                }
                else
                    foreach (var r in Rules)
                        if (r.Host == species && r.Move == w && r.Form != form) return "move " + w;
            }
            return null;
        }
    }
}
#endif
