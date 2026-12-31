#if !SWITCH
// Multiplayer: checks of what another player's game sends before this game uses it (docs/MULTIPLAYER_SECURITY.md rules 3 + 5,
// "Stage 2 design").
//
// The room layer (MpRooms) already bounds a packet's size and sender; the game then turns the bytes into its own structs
// (memory-safe) - their VALUES are what is checked here, where they index tables or become this player's Pokemon:
// - a Pokemon (328-byte core data: a trade, a battle team): rebuilt by the game's own PokemonParam code, then refused when its
//   checksum fails (the game marks that a "bad egg"), its species / form does not exist (PersonalSystem), its level, moves,
//   item, ability, nature, EVs / IVs are out of range, or a name carries control / format characters;
// - a battle team entry: slot index, team size, ball stickers (count; the ids in use within the game's sticker table; the
//   unused slots cleared).
// What is refused cancels the exchange for both: this player leaves the room (the other game sees its partner go, as when a
// link drops) - nothing of it reaches the party, the boxes or a battle.
using System;
using Pml;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    public static class MpPeerData
    {
        public const int TeamSlots = 6;

        static void Log(string s) => UnityEngine.Debug.Log("[MpPeerData] " + s);

        // What no game has: a species, form or move past these is broken data. Below them, a game that was imported from other games
        // than this one can have what this one lacks (MpLack) - that is nobody's fault.
        const int AnySpecies = 4095, AnyForm = 127, AnyMove = 8191, AnyBall = 63;
        const uint MostExperience = 1640000;       // (level 100 of the slowest growth curve)

        /// <summary>The Pokemon in these core bytes, or null with the reason (never throws).</summary>
        public static PokemonParam Pokemon(byte[] core, out string why) => Pokemon(core, out why, out var lack, out var p) && lack == MpLack.None ? p : null;

        /// <summary>False: broken data. True with a lack: sound data of a Pokemon this game does not have all of - for a message, never for the
        /// party, the boxes or a battle.
        /// Values, moves and abilities are not checked against this game's own lists of what a species can have: what the other
        /// player's import allows, or allowed the player it was traded from, is no cheat here.</summary>
        public static bool Pokemon(byte[] core, out string why, out MpLack lack, out PokemonParam pokemon)
        {
            lack = MpLack.None;
            pokemon = Read(core, out why, ref lack);
            return pokemon != null;
        }

        static PokemonParam Read(byte[] core, out string why, ref MpLack lack)
        {
            why = null;
            void Lacks(MpLack what, string text, ref MpLack l, ref string w) { if (l == MpLack.None) { l = what; w = text; } }
            try
            {
                if (core == null || core.Length != CoreParam.DATASIZE) { why = "size " + (core?.Length ?? 0); return null; }
                var p = new PokemonParam();
                p.Deserialize_Core(core);
                if (p.IsEgg(EggCheckType.ONLY_ILLEGAL_EGG)) { why = "checksum (a bad egg)"; return null; }
                var mons = p.GetMonsNo();
                ushort form = p.GetFormNo();
                if (mons == MonsNo.NULL) { why = "no species"; return null; }
                if ((int)mons < 0 || (int)mons > AnySpecies || form > AnyForm) { why = "species " + (int)mons + " form " + form; return null; }
                if (!Pml.Personal.PersonalSystem.CheckPokeExist(mons, 0)) Lacks(MpLack.Species, "species " + (int)mons, ref lack, ref why);
                else if (!Pml.Personal.PersonalSystem.CheckPokeExist(mons, form) || NatDex.Missing.Is((int)mons, form)) Lacks(MpLack.Form, "species " + (int)mons + " form " + form, ref lack, ref why);
                // (of a species or form this game lacks there is no table: its level and what its form can be are not known here. All the rest
                // is checked all the same - another game may have the species and takes the data as it is passed on)
                bool known = lack == MpLack.None;
                if (p.GetExp() > MostExperience) { why = "experience " + p.GetExp(); return null; }
                if (known && (p.GetLevel() < 1 || p.GetLevel() > 100)) { why = "level " + p.GetLevel(); return null; }
                if ((int)p.GetSex() < 0 || (int)p.GetSex() >= (int)Sex.NUM) { why = "sex"; return null; }
                // (0: the game takes the player's own language)
                uint language = p.GetLangId();
                if (language >= (uint)Dpr.Message.MessageEnumData.MsgLangId.Num || language == 6) { why = "language " + language; return null; }
                int moves = 0;
                for (byte i = 0; i < 4; i++)
                {
                    var w = p.GetWazaNo(i);
                    if (w == WazaNo.NULL) continue;
                    var table = Pml.WazaData.WazaDataSystem.s_wazaTable?.Waza;
                    if ((int)w < 0 || (int)w > AnyMove) { why = "move " + (int)w; return null; }
                    if (table == null || (int)w >= table.Length || !Pml.WazaData.WazaDataSystem.IsValid(w)) Lacks(MpLack.Move, "move " + (int)w, ref lack, ref why);
                    if (p.GetWazaPPUpCount(i) > 3) { why = "PP ups"; return null; }
                    moves++;
                }
                if (moves == 0 && !p.IsEgg(EggCheckType.ONLY_LEGAL_EGG)) { why = "no moves"; return null; }
                ushort item = p.GetItem();
                if (item != 0 && ItemOf(item)?.no != item) Lacks(MpLack.Item, "item " + item, ref lack, ref why);
                uint ball = p.GetGetBall();
                if (ball > AnyBall) { why = "ball " + ball; return null; }
                int ability = (int)p.GetTokuseiNo();
                if (ability < 0 || ability >= (int)TokuseiNo.MAX + 64) { why = "ability " + ability; return null; }    // (mods may add abilities)
                if (!AbilityKnown(ability)) Lacks(MpLack.Ability, "ability " + ability, ref lack, ref why);
                // (last: a battle does without the ball, BattleTeamEntry, and must not miss another lack behind it)
                if (ball >= (uint)Pml.BallId.MAX) Lacks(MpLack.Ball, "ball " + ball, ref lack, ref why);
                // (its own nature and the one a Mint gave: both index the game's table)
                if ((int)p.GetSeikaku() < 0 || (int)p.GetSeikaku() >= 25 || p.GetAccessor().GetSeikakuHosei() >= 25) { why = "nature"; return null; }
                uint evSum = 0;
                for (int s = 0; s < 6; s++)
                {
                    uint ev = p.GetEffortPower((PowerID)s), iv = p.GetTalentPower((PowerID)s);
                    if (ev > 252 || iv > 31) { why = "EV / IV"; return null; }
                    evSum += ev;
                }
                if (evSum > 510) { why = "EV total " + evSum; return null; }
                string impossible = known ? NatDex.Fusion.Impossible(p) ?? NatDex.FormChanges.Impossible(p) : null;
                if (impossible != null) { why = impossible; return null; }
                return Names(p, ref why);
            }
            catch (Exception e)
            {
                why = "unreadable (" + e.GetType().Name + ")";
                return null;
            }
        }

        static PokemonParam Names(PokemonParam p, ref string why)
        {
            if (NameOk(p.GetNickName()) && NameOk(p.GetParentName())) return p;
            why = "name";
            return null;
        }

        static XLSXContent.ItemTable.SheetItem ItemOf(ushort no)
        {
            try { return ItemWork.GetItemData(no); }
            catch (IndexOutOfRangeException) { return null; }          // (past this game's table)
        }

        /// <summary>As Pokemon, for one that changes hands: a fused Pokemon cannot be traded (its partner stays in the save of the
        /// game that fused it).</summary>
        public static PokemonParam Traded(byte[] core, out string why) => Traded(core, out why, out var lack, out var p) && lack == MpLack.None ? p : null;

        // (an Ability of a game that was not imported has no texts here)
        static bool AbilityKnown(int ability)
        {
            var texts = Dpr.Message.MessageManager.Instance;
            return ability == 0 || texts == null || string.IsNullOrEmpty(texts.GetSimpleMessage("ss_tokusei", 1)) || NatDex.Missing.Named(texts.GetSimpleMessage("ss_tokusei", ability));
        }

        /// <summary>As Pokemon with the lack, for one that changes hands.</summary>
        public static bool Traded(byte[] core, out string why, out MpLack lack, out PokemonParam p)
        {
            if (!Pokemon(core, out why, out lack, out p)) return false;
            if (lack == MpLack.Species || lack == MpLack.Form || !NatDex.Fusion.IsFused(p)) return true;
            why = "a fused Pokemon";
            p = null;
            return false;
        }

        static bool NameOk(string s)
        {
            if (s == null) return true;
            if (s.Length > MpText.MaxName) return false;
            foreach (char c in s)
            {
                var cat = char.GetUnicodeCategory(c);
                if (cat == System.Globalization.UnicodeCategory.Control || cat == System.Globalization.UnicodeCategory.Format) return false;
            }
            return true;
        }

        /// <summary>A battle team entry (BattleMatchingManager.ReceiveSelectPokemonData), or false with the reason.</summary>
        public static bool BattleTeamEntry(Dpr.NetworkUtils.BattleMatchingPokeData d, out PokemonParam p, out string why) =>
            BattleTeamEntry(d, out p, out why, out var lack) && lack == MpLack.None;

        /// <summary>As above; true with a lack: a sound entry with a Pokemon this game does not have (MpTeamCheck.Lacking).</summary>
        public static bool BattleTeamEntry(Dpr.NetworkUtils.BattleMatchingPokeData d, out PokemonParam p, out string why, out MpLack lack)
        {
            p = null; lack = MpLack.None;
            if (d.index >= TeamSlots) { why = "slot " + d.index; return false; }
            if (d.num < 1 || d.num > TeamSlots) { why = "team size " + d.num; return false; }
            if (d.affixSealCount > Dpr.BallDeco.BallDecoWork.AffixSealMaxCount || d.sealData == null || d.sealData.Length < Dpr.BallDeco.BallDecoWork.AffixSealMaxCount)
            { why = "stickers " + d.affixSealCount; return false; }
            // the stickers in use: ids in the game's sticker table (SealID 0..96 unmodded; the live table's length - mods); the
            // slots past the count are not used by the sender and can hold leftover bytes: cleared, so nothing of them is kept
            int seals = global::GameData.DataManager.SealTableLength;
            for (int i = 0; i < Dpr.BallDeco.BallDecoWork.AffixSealMaxCount; i++)
            {
                if (i >= d.affixSealCount) { d.sealData[i] = default; continue; }
                if (d.sealData[i].sealID >= seals) { why = "sticker id " + d.sealData[i].sealID; return false; }
            }
            if (!Pokemon(d.pokeData, out why, out lack, out p)) return false;
            if (lack == MpLack.Ball) lack = MpLack.None;          // (the ball throw falls back to an ordinary one)
            return true;
        }

        /// <summary>Refused: logged, and this player leaves the room - the exchange ends for both.</summary>
        public static void Refuse(string what, string why)
        {
            Log("refused another player's " + what + ": " + why + " - leaving the room");
            MpRooms.Leave();
        }
    }
}
#endif
