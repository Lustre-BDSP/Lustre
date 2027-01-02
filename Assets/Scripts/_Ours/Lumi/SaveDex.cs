#if !SWITCH
// Luminescent Platinum support: Luminescent's save layout (packed Pokedex up to 3944 entries, packed trainer win/searcher bits for
// 5656 trainers, the import of vanilla and older Luminescent saves), shiny rolls, form/shiny-egg unique ids.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/save_de.cpp, save_ser.cpp, drnd.cpp, uncap_trainers.cpp, validity_checks.cpp, shiny.cpp, shiny_eggs.cpp + patches/save_serde, drnd, uncap_trainer, validity_checks, shiny, shiny_eggs .slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.SaveDex of its player: ShinyRolls, LoadShinyRolls,
// Shiny_InitialSpec_ctor, MakeUniqueID, DataManager_GetUniqueID1, DataManager_GetUniqueID2
// DataManager_GetUniqueID3, CoreParam_GetRareType, DataManager_GetPokemonCatalog,
// EvDataManager_EvCmdCallWazaOshieUi_b__0, EvDataManager_EvCmdCallWazaOmoidashiUi_b__1539_0, CopyBytesTo*
// / Copy*ToBytes, importTrainerSaveData, importZukanSaveData, CustomLoadAsyncOperation
// PlayerWork_CustomLoadOperation, PlayerWork_CustomLoadAsyncOperation, LoadBytes,
// PlayerWork_CustomSaveAsyncOperation_NewHook, Trainer*, TrainerWork_*,
// get_DexIndexLimit, get_DexSpeciesLimit, Get/SetZukanStatus, Get/SetZukanFlag
// SelectSexFlags, ZukanWork_*, DescText_SetupMessage,
// GetCatalogs, .cctor; the stubs Allow_Release_Egg, GetDprIllegalFlag, IsDuplicatedPokemonParam
// (return false), SetDprIllegalFlag, set_fuseiTamagoFlag, EvDataManager_EvCmdCallWazaOmoidashiUi_b__1539_0Orig,
// TrainerWork_Reset (empty), VerifySaveData, PlayerWork_CustomSaveAsyncOperation_Reroute (return true)),
// a port of Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
//
// The save: one file, the game's own SaveData.bin (and Backup.bin), 979108 bytes, the vanilla SaveData byte layout. A Luminescent
// save has the version word 0xFFFF0134 and keeps, at fixed offsets inside the vanilla arrays, the packed data the vanilla layout
// has no room for: the Pokedex status as 4-bit nibbles (8 per GET_STATUS entry, 3944 slots) at 0x7A328, the four sex/color flag
// arrays as bits (8 per bool byte) at 0x7AADC/0x7ACC9/0x7AEB6/0x7B0A3, and the trainer win/searcher flags as 2 bits a trainer (4
// per byte of the TR_BATTLE_DATA array, 5656 trainers) at 0x7D3E0. The in-memory arrays hold the same packed data. Saves of the
// vanilla game (version 0x34) and Luminescent saves without the national-dex bit (0x100) are converted on load. No .dexex side
// file: ZukanWorkEx is off in this mode (as in the pack player). A Switch Luminescent 2.x SaveData.bin loads as is.
//
// The pack player reads and writes the TR_BATTLE_DATA array's memory as raw bytes. Managed C# cannot store a packed byte in a
// bool, so here those bytes live in a byte[] bound to the array object (TrainerRaw): built from the array's bools whenever the
// game installs a new array (new game, load), every write also sets the bool (byte != 0), so the array reads as it would in place.
using System;
using System.Collections.Generic;
using System.IO;
using DPData;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace Lumi
{
	public static class SaveDex
	{
		public const int LUMI_SAVE_SIZE = 979108;
		public const int OFS_ZUKAN_GET_STATUS = 500520;
		public const int OFS_ZUKAN_MALE_COLOR = 502492;
		public const int OFS_ZUKAN_FEMALE_COLOR = 502985;
		public const int OFS_ZUKAN_MALE = 503478;
		public const int OFS_ZUKAN_FEMALE = 503971;
		public const int OFS_TR_BATTLE_DATA = 512992;
		public const int ZUKAN_STATUS_BYTES = 1972;
		public const int ZUKAN_FLAG_BYTES = 493;
		public const int TR_BYTES = 1414;
		public const int DEX_SLOTS = 3944;

		private static byte shinyRolls = 8;
		private static byte shinyRollsCharm = 10;
		private static bool shinyRollsLoaded;
		public static PokemonParam WazaTargetPokemonParam;
		// National-dex species past 493 that Luminescent's "caught them all" check also needs.
		public static int[] ZenkokuCompGetExtraNos = new int[] { 607, 608, 609, 700, 862, 863, 864, 865, 866, 899, 900, 901, 903, 904, 957, 958, 959 };

		// ---- shiny rolls -------------------------------------------------------------------------------------------------------

		public static byte ShinyRolls()
		{
			LoadShinyRolls();
			return HasShinyCharm ? shinyRollsCharm : shinyRolls;
		}

		public static bool HasShinyCharm => ItemWork.GetItemInfo(632) is { count: > 0 };

		// StreamingAssets/Lumi/shiny_rolls.txt: "rolls = n" and "rolls_charm = n" (0..255), '#' starts a comment. Read once.
		public static void LoadShinyRolls()
		{
			if (shinyRollsLoaded)
				return;
			shinyRollsLoaded = true;
			string path = Path.Combine(Application.streamingAssetsPath, "Lumi/shiny_rolls.txt");
			if (!File.Exists(path))
				return;
			string[] lines;
			try
			{
				lines = File.ReadAllLines(path);
			}
			catch (Exception e)
			{
				// (Lustre's own file: the source's rolls stay, and a later call tries again)
				shinyRollsLoaded = false;
				UnityEngine.Debug.LogWarning("[Lumi] shiny_rolls.txt: not read: " + e.Message);
				return;
			}
			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i];
				string text = line.Split(new char[] { '#' })[0].Trim();
				if (text.Length == 0)
					continue;
				string[] parts = text.Split(new char[] { '=' });
				int value;
				if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out value) || (uint)value > 0xff)
				{
					UnityEngine.Debug.LogWarning("[Lumi] shiny_rolls.txt: ignored line '" + line + "'");
					continue;
				}
				string key = parts[0].Trim();
				if (string.Equals(key, "rolls"))
					shinyRolls = (byte)value;
				else if (string.Equals(key, "rolls_charm"))
					shinyRollsCharm = (byte)value;
				else
					UnityEngine.Debug.LogWarning("[Lumi] shiny_rolls.txt: unknown key '" + parts[0].Trim() + "'");
			}
			UnityEngine.Debug.Log(string.Format("[Lumi] shiny rolls {0}, with the Shiny Charm {1} ({2})", shinyRolls, shinyRollsCharm, path));
		}

		// The InitialSpec constructor's defaults, with rareTryCount = the shiny rolls (Shiny Charm item 632 in the bag: the charm
		// value). monsno is 494 (MonsNo.TAMAGO) as read, not MonsLimit.TamagoNo.
		public static void Shiny_InitialSpec_ctor(InitialSpec spec)
		{
			spec.tokuseiIndex = 0xff;
			spec.rareRnd = InitialSpec.INIT_SPEC_RARE_RANDOM;
			spec.id = InitialSpec.INIT_SPEC_ID_RANDOM;
			spec.personalRnd = InitialSpec.INIT_SPEC_PERSONALRND_RANDOM;
			spec.monsno = MonsNo.TAMAGO;
			spec.formno = 0;
			spec.level = 1;
			spec.sex = 0xff;
			spec.seikaku = 0xffff;
			spec.rareTryCount = ShinyOdds.Rolls();      // (ShinyRolls, unless the option "Shiny odds" says another number)
			spec.randomSeed = 0;
			spec.isRandomSeedEnable = false;
			spec.friendship = 0xffff;
			spec.talentVNum = 0;
			spec.weight = 0x100;
			spec.height = 0x100;
			ushort[] talentPower = new ushort[6];
			for (int i = 0; i < 6; i++)
				talentPower[i] = 0xffff;
			spec.talentPower = talentPower;
		}

		// ---- unique ids / catalogs ---------------------------------------------------------------------------------------------

		// The vanilla id, but an egg id also carries the shiny bit (20/21, Manaphy egg 120/121).
		public static int MakeUniqueID(int monsNo, int formNo, byte sex, bool isRare, bool isEgg)
		{
			int rare = isRare ? 1 : 0;
			if (!isEgg)
				return ((monsNo * 100 + formNo) * 10 + sex) * 10 + rare;
			return (monsNo == (int)MonsNo.MANAFI ? 120 : 20) + rare;
		}

		public static int DataManager_GetUniqueID1(int monsNo, int formNo, byte sex, bool isRare, bool isEgg)
		{
			return MakeUniqueID(monsNo, formNo, sex, isRare, isEgg);
		}

		// As read: no form number in this id (monsNo * 10000 + sex * 10 + rare). Not called by the pack player.
		public static int DataManager_GetUniqueID2(CoreParam param)
		{
			if (param == null)
				return 0;
			int monsNo = (int)param.GetMonsNo();
			global::Pml.PokeParty party = PlayerWork.playerParty;
			byte sex = (byte)param.GetSex();
			RareType rareType = param.GetRareType();
			int rare = rareType != RareType.NOT_RARE ? 1 : 0;
			if (!param.IsEgg(EggCheckType.BOTH_EGG))
				return (monsNo * 1000 + sex) * 10 + rare;
			return (monsNo == (int)MonsNo.MANAFI ? 120 : 20) + rare;
		}

		public static int DataManager_GetUniqueID3(int monsNo, int formNo, byte sex, byte rareType, bool isEgg)
		{
			return MakeUniqueID(monsNo, formNo, sex, rareType != 0, isEgg);
		}

		public static bool Allow_Release_Egg()
		{
			return false;
		}

		public static byte CoreParam_GetRareType(CoreParam param)
		{
			return (byte)param.GetRareType();
		}

		public static global::XLSXContent.PokemonInfo.SheetCatalog DataManager_GetPokemonCatalog(int monsNo, int formNo, byte sex, bool isRare)
		{
			return GameData.DataManager.GetPokemonCatalog((MonsNo)monsNo, formNo, (Sex)sex, isRare, false);
		}

		public static bool GetDprIllegalFlag(Accessor accessor)
		{
			return false;
		}

		public static bool IsDuplicatedPokemonParam(PokemonParam pp0, List<PokemonParam> checkedParams)
		{
			return false;
		}

		public static void SetDprIllegalFlag(Accessor accessor, bool flag)
		{
		}

		public static void set_fuseiTamagoFlag(CoreDataHeader header, bool flag)
		{
		}

		// ---- move reminder / tutor closures (not called by the pack player) ---------------------------------------------------

		public static void EvDataManager_EvCmdCallWazaOmoidashiUi_b__1539_0Orig(global::Dpr.EvScript.EvDataManager evDataManager, int learnWazaNo, int forgetWazaNo)
		{
		}

		public static void EvDataManager_EvCmdCallWazaOshieUi_b__0(PokemonParam closureParam, int learnWazaNo, int forgetWazaNo)
		{
			if (learnWazaNo == 0 || forgetWazaNo == 0)
				return;
			closureParam.SetWaza(closureParam.GetWazaIndex((WazaNo)forgetWazaNo), (WazaNo)learnWazaNo);
		}

		// Learns the move into an empty slot of WazaTargetPokemonParam, else opens the move screen (Learn) to replace one.
		public static void EvDataManager_EvCmdCallWazaOmoidashiUi_b__1539_0(global::Dpr.EvScript.EvDataManager evDataManager, int learnWazaNo, int forgetWazaNo)
		{
			DisplayClass20_0 closure = new DisplayClass20_0();
			if (learnWazaNo == 0)
				return;
			if (WazaTargetPokemonParam.AddWazaIfEmptyExist((WazaNo)learnWazaNo) == WazaLearningResult.SUCCEEDED)
				return;
			closure.closureParam = WazaTargetPokemonParam;
			global::Dpr.UI.UIWazaManage.Param param = new global::Dpr.UI.UIWazaManage.Param();
			param.BootType = global::Dpr.UI.UIWazaManage.BootType.Learn;
			param.IsOpenFromFieldScript = true;
			param.PokemonParam = WazaTargetPokemonParam;
			param.LearnWazaNo = (WazaNo)learnWazaNo;
			param.ResultCallback = closure.Callback;
			SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.UI.UIManager>.Instance
				.CreateUIWindow<global::Dpr.UI.UIWazaManage>(UIWindowID.WAZA_MANAGE).Open(param);
		}

		private sealed class DisplayClass20_0
		{
			public PokemonParam closureParam;

			public void Callback(WazaNo learnWazaNo, WazaNo forgetWazaNo)
			{
				EvDataManager_EvCmdCallWazaOshieUi_b__0(closureParam, (int)learnWazaNo, (int)forgetWazaNo);
			}
		}

		// ---- byte copies between the save buffer and the packed arrays --------------------------------------------------------

		public static void CopyBytesToStatus(byte[] src, int offset, GET_STATUS[] dst)
		{
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
			{
				dst[i] = (GET_STATUS)BitConverter.ToInt32(src, offset);
				offset += 4;
			}
		}

		public static void CopyStatusToBytes(GET_STATUS[] src, byte[] dst, int offset)
		{
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
			{
				int v = (int)src[i];
				dst[offset + i * 4] = (byte)v;
				dst[offset + i * 4 + 1] = (byte)(v >> 8);
				dst[offset + i * 4 + 2] = (byte)(v >> 16);
				dst[offset + i * 4 + 3] = (byte)(v >> 24);
			}
		}

		public static void CopyBytesToFlags(byte[] src, int offset, bool[] dst)
		{
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				Buffer.SetByte(dst, i, src[offset + i]);
		}

		public static void CopyFlagsToBytes(bool[] src, byte[] dst, int offset)
		{
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				dst[offset + i] = Buffer.GetByte(src, i);
		}

		public static void CopyBytesToTrainer(byte[] src, long offset, TR_BATTLE_DATA[] dst)
		{
			for (int i = 0; i < TR_BYTES; i++)
				TrainerByteSet(dst, i, src[offset + i]);
		}

		public static void CopyTrainerToBytes(TR_BATTLE_DATA[] src, byte[] dst, int offset)
		{
			for (int i = 0; i < TR_BYTES; i++)
				dst[offset + i] = TrainerByteGet(src, i);
		}

		// ---- import of saves in the older layouts -----------------------------------------------------------------------------

		// Vanilla trainer data (one IsWin / IsBattleSearcher byte pair per trainer, 707) packed to 2 bits a trainer; trainers
		// 707..5655 cleared.
		public static void importTrainerSaveData(PlayerWork.SaveData saveData, byte[] bytes)
		{
			TR_BATTLE_DATA[] tr = saveData.tr_battleData;
			byte[] src = new byte[TR_BYTES];
			for (int i = 0; i < src.Length; i++)
				src[i] = TrainerByteGet(tr, i);
			int id = 0;
			for (int i = 0; i <= 0x585; i += 2)
			{
				int shift = (id & 3) * 2;
				int pos = id >> 2;
				TrainerByteSet(tr, pos, (byte)(((src[i + 1] & 1) << (shift + 1)) | (TrainerByteGet(tr, pos) & ~(3 << shift)) | ((src[i] & 1) << shift)));
				id++;
			}
			for (; id < 0x1618; id++)
			{
				int pos = id >> 2;
				TrainerByteSet(tr, pos, (byte)(TrainerByteGet(tr, pos) & ~(3 << ((id & 3) * 2))));
			}
		}

		// Vanilla Pokedex (one GET_STATUS / one bool per species, 493) packed to nibbles / bits; slots 493..3943 cleared.
		public static void importZukanSaveData(PlayerWork.SaveData saveData, byte[] bytes)
		{
			ZUKAN_WORK zukan = saveData.zukanData;
			GET_STATUS[] status = new GET_STATUS[ZUKAN_FLAG_BYTES];
			for (int i = 0; i < status.Length; i++)
				status[i] = zukan.get_status[i];
			byte[] maleColor = new byte[ZUKAN_FLAG_BYTES];
			byte[] femaleColor = new byte[ZUKAN_FLAG_BYTES];
			byte[] male = new byte[ZUKAN_FLAG_BYTES];
			byte[] female = new byte[ZUKAN_FLAG_BYTES];
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				maleColor[i] = Buffer.GetByte(zukan.male_color_flag, i);
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				femaleColor[i] = Buffer.GetByte(zukan.female_color_flag, i);
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				male[i] = Buffer.GetByte(zukan.male_flag, i);
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
				female[i] = Buffer.GetByte(zukan.female_flag, i);
			uint index = 0;
			for (; index < ZUKAN_FLAG_BYTES; index++)
			{
				SetZukanStatus(zukan, index, (int)status[index] & 0xf);
				SetZukanFlag(zukan.male_color_flag, index, (maleColor[index] & 1) != 0);
				SetZukanFlag(zukan.female_color_flag, index, (femaleColor[index] & 1) != 0);
				SetZukanFlag(zukan.male_flag, index, (male[index] & 1) != 0);
				SetZukanFlag(zukan.female_flag, index, (female[index] & 1) != 0);
			}
			for (; index < DEX_SLOTS; index++)
			{
				SetZukanStatus(zukan, index, 0);
				int pos = (int)(index >> 3);
				int mask = ~(1 << (int)(index & 7));
				Buffer.SetByte(zukan.male_color_flag, pos, (byte)(Buffer.GetByte(zukan.male_color_flag, pos) & mask));
				Buffer.SetByte(zukan.female_color_flag, pos, (byte)(Buffer.GetByte(zukan.female_color_flag, pos) & mask));
				Buffer.SetByte(zukan.male_flag, pos, (byte)(Buffer.GetByte(zukan.male_flag, pos) & mask));
				Buffer.SetByte(zukan.female_flag, pos, (byte)(Buffer.GetByte(zukan.female_flag, pos) & mask));
			}
		}

		public static bool VerifySaveData(byte[] byteArray)
		{
			return true;
		}

		// ---- load / save ------------------------------------------------------------------------------------------------------

		// PlayerWork.CustomLoadOperation in this mode. No hash check (a Luminescent save has none); no save: an all-zero SaveData
		// and SUCCESS, as read. Version 0x34 = a vanilla save; 0xFFFFxxxx = packed trainer bits; bit 0x100 = packed Pokedex.
		public static bool CustomLoadAsyncOperation(PlayerWork playerWork)
		{
			bool loaded = global::Dpr.NX.SaveSystem.Load(playerWork.Lumi_isBackupSave);
			byte[] nuzlocke = loaded ? global::Dpr.NX.SaveSystem.GetLoadedNuzlocke() : null;
			global::Nuzlocke.NzRun.ApplyLoaded(nuzlocke, global::Dpr.NX.SaveSystem.GetLoadedCrc(), global::Dpr.NX.SaveSystem.GetLoadedLength());
			if (!loaded)
			{
				global::Dpr.NX.SaveSystem.SaveDataExists();
				playerWork.Lumi_LoadBytes(new byte[LUMI_SAVE_SIZE]);
			}
			else
			{
				byte[] data = global::Dpr.NX.SaveSystem.GetLoadedData();
				uint version = BitConverter.ToUInt32(data, 0);
				bool importZukan = true;
				if (version == 0x34)
				{
					playerWork.Lumi_LoadBytes(data);
					importTrainerSaveData(playerWork.Lumi_saveData, data);
				}
				else
				{
					data[0] = 0x34;
					data[1] = 0;
					data[2] = 0;
					data[3] = 0;
					playerWork.Lumi_LoadBytes(data);
					PlayerWork.SaveData saveData = playerWork.Lumi_saveData;
					if ((version & 0xffff0000) == 0xffff0000)
						CopyBytesToTrainer(data, OFS_TR_BATTLE_DATA, saveData.tr_battleData);
					else
						importTrainerSaveData(saveData, data);
					if ((version & 0x100) != 0)
					{
						ZUKAN_WORK zukan = saveData.zukanData;
						CopyBytesToStatus(data, OFS_ZUKAN_GET_STATUS, zukan.get_status);
						CopyBytesToFlags(data, OFS_ZUKAN_MALE_COLOR, zukan.male_color_flag);
						CopyBytesToFlags(data, OFS_ZUKAN_FEMALE_COLOR, zukan.female_color_flag);
						CopyBytesToFlags(data, OFS_ZUKAN_MALE, zukan.male_flag);
						CopyBytesToFlags(data, OFS_ZUKAN_FEMALE, zukan.female_flag);
						importZukan = false;
					}
				}
				if (importZukan)
					importZukanSaveData(playerWork.Lumi_saveData, data);
			}
			// the save's ".dexex" side file (the National Dex mod's per-form Pokedex flags and Gen 9 step counts, ZukanFormEx): the
			// save writes it in this mode too, but this load never read it back - the vanilla load applies it in
			// PlayerWork.CustomLoadOperation / OnPostLoadAsync (found 2026-11-28; a restart lost the form flags). Paired by the save's
			// hash, taken before the version bytes above were rewritten; no save: ApplyLoaded only resets.
			global::ZukanWorkEx.ApplyLoaded(loaded ? global::Dpr.NX.SaveSystem.GetLoadedDexEx() : null, global::Dpr.NX.SaveSystem.GetLoadedSaveHash());
			if (loaded) global::NatDex.AbilityRepair.SaveLoaded();
			if (loaded) global::NatDex.Fusion.Loaded();
			if (loaded) global::Mega.GimmickBag.Begin();
			playerWork.Lumi_loadResult = PlayerWork.LoadResult.SUCCESS;
			playerWork.Lumi_isBackupSave = false;
			return true;
		}

		public static bool PlayerWork_CustomLoadOperation(PlayerWork playerWork)
		{
			return CustomLoadAsyncOperation(playerWork);
		}

		public static bool PlayerWork_CustomLoadAsyncOperation(PlayerWork playerWork)
		{
			return CustomLoadAsyncOperation(playerWork);
		}

		// Not called by the pack player. Departs from the pack: its Luminescent branch read at 0x7D3E0 * 0x10020 (the Switch
		// source's &buffer[0x7D3E0] on the array object type), which is past any save and threw; it reads the trainer block at
		// OFS_TR_BATTLE_DATA, as the loader does.
		public static void LoadBytes(PlayerWork playerWork, byte[] bytes, PlayerWork.SaveData saveData)
		{
			uint version = BitConverter.ToUInt32(bytes, 0);
			bytes[0] = 0x34;
			bytes[1] = 0;
			bytes[2] = 0;
			bytes[3] = 0;
			if (version < 0x10000)
			{
				playerWork.Lumi_LoadBytes(bytes);
				importTrainerSaveData(playerWork.Lumi_saveData, bytes);
				return;
			}
			playerWork.Lumi_LoadBytes(bytes);
			CopyBytesToTrainer(bytes, OFS_TR_BATTLE_DATA, playerWork.Lumi_saveData.tr_battleData);
		}

		public static bool PlayerWork_CustomSaveAsyncOperation_Reroute(PlayerWork playerWork)
		{
			return true;
		}

		// PlayerWork.CustomSaveAsyncOperation, after ToBytes (no save hash in this mode): version 0xFFFF0134 and the packed arrays.
		public static void PlayerWork_CustomSaveAsyncOperation_NewHook(PlayerWork playerWork, ref byte[] buffer)
		{
			ZUKAN_WORK zukan = PlayerWork.zukan;
			byte[] b = buffer;
			TR_BATTLE_DATA[] tr = PlayerWork.tr_battleData;
			b[0] = 0x34;
			b[1] = 0x01;
			b[2] = 0xff;
			b[3] = 0xff;
			CopyTrainerToBytes(tr, b, OFS_TR_BATTLE_DATA);
			CopyStatusToBytes(zukan.get_status, b, OFS_ZUKAN_GET_STATUS);
			CopyFlagsToBytes(zukan.male_color_flag, b, OFS_ZUKAN_MALE_COLOR);
			CopyFlagsToBytes(zukan.female_color_flag, b, OFS_ZUKAN_FEMALE_COLOR);
			CopyFlagsToBytes(zukan.male_flag, b, OFS_ZUKAN_MALE);
			CopyFlagsToBytes(zukan.female_flag, b, OFS_ZUKAN_FEMALE);
		}

		// ---- trainer bits: trainer n = bits (n % 4) * 2 (win) and + 1 (searcher) of byte n / 4 ---------------------------------

		private static TR_BATTLE_DATA[] _trOwner;
		private static byte[] _trRaw;

		// The array's bytes as the pack player addresses them in place (IsWin, IsBattleSearcher per entry).
		private static byte[] TrainerRaw(TR_BATTLE_DATA[] data)
		{
			if (!ReferenceEquals(data, _trOwner))
			{
				byte[] raw = new byte[data.Length * 2];
				for (int i = 0; i < data.Length; i++)
				{
					raw[i * 2] = (byte)(data[i].IsWin ? 1 : 0);
					raw[i * 2 + 1] = (byte)(data[i].IsBattleSearcher ? 1 : 0);
				}
				_trRaw = raw;
				_trOwner = data;
			}
			return _trRaw;
		}

		public static void TrainerBitPos(int index, ref int bytePos, ref int slot)
		{
			slot = index % 4;
			bytePos = index / 4;
		}

		public static bool TrainerIndexValid(int index)
		{
			if (index == 0)
				return false;
			return index < 0x1618;
		}

		public static byte TrainerByteGet(TR_BATTLE_DATA[] data, int pos)
		{
			return TrainerRaw(data)[pos];
		}

		public static void TrainerByteSet(TR_BATTLE_DATA[] data, int pos, byte value)
		{
			TrainerRaw(data)[pos] = value;
			TR_BATTLE_DATA entry = data[pos >> 1];
			if ((pos & 1) == 0)
				entry.IsWin = value != 0;
			else
				entry.IsBattleSearcher = value != 0;
			data[pos >> 1] = entry;
		}

		public static void TrainerWriteBit(int index, bool searcher, bool set)
		{
			if (!TrainerIndexValid(index))
				return;
			TR_BATTLE_DATA[] data = PlayerWork.tr_battleData;
			int bytePos = 0;
			int slot = 0;
			TrainerBitPos(index, ref bytePos, ref slot);
			if (slot < 0)
				return;
			int bit = 1 << (slot * 2 + (searcher ? 1 : 0));
			byte b = TrainerByteGet(data, bytePos);
			TrainerByteSet(data, bytePos, (byte)(set ? (b | bit) : (b & ~bit)));
		}

		public static bool TrainerReadBit(int index, bool searcher)
		{
			if (!TrainerIndexValid(index))
				return false;
			TR_BATTLE_DATA[] data = PlayerWork.tr_battleData;
			int bytePos = 0;
			int slot = 0;
			TrainerBitPos(index, ref bytePos, ref slot);
			if (slot < 0)
				return false;
			return ((TrainerByteGet(data, bytePos) >> (slot * 2 + (searcher ? 1 : 0))) & 1) != 0;
		}

		public static void TrainerWork_ReSetBattleSaercher(int index)
		{
			TrainerWriteBit(index, true, false);
		}

		public static void TrainerWork_ResetWinFlag(int index)
		{
			TrainerWriteBit(index, false, false);
		}

		public static bool TrainerWork_GetWinFlag(int index)
		{
			return TrainerReadBit(index, false);
		}

		// As read: TrainerWork.Reset does nothing in this mode.
		public static void TrainerWork_Reset()
		{
		}

		public static void TrainerWork_AllResetBattleSaercher()
		{
			TR_BATTLE_DATA[] data = PlayerWork.tr_battleData;
			for (int pos = 0; pos < TR_BYTES; pos++)
				TrainerByteSet(data, pos, (byte)(TrainerByteGet(data, pos) & 0x55));
		}

		public static bool TrainerWork_GetBattleSearcher(int index)
		{
			return TrainerReadBit(index, true);
		}

		public static void TrainerWork_SetWinFlag(int index)
		{
			TrainerWriteBit(index, false, true);
		}

		public static void TrainerWork_SetBattleSaercher(int index)
		{
			TrainerWriteBit(index, true, true);
		}

		// ---- Pokedex: slot = monsno - 1; status nibble (slot % 8) of get_status[slot / 8], flag bit (slot % 8) of byte slot / 8 --

		public static uint DexIndexLimit { get { return (uint)Math.Min(MonsLimit.Tamago, DEX_SLOTS); } }

		public static int DexSpeciesLimit { get { return Math.Min(MonsLimit.End, DEX_SLOTS); } }

		public static int GetZukanStatus(ZUKAN_WORK zukan, uint index)
		{
			return ((int)zukan.get_status[index >> 3] << (int)(28 - (index & 7) * 4)) >> 28;
		}

		public static void SetZukanStatus(ZUKAN_WORK zukan, uint index, int value)
		{
			int shift = (int)(index & 7) * 4;
			uint pos = index >> 3;
			zukan.get_status[pos] = (GET_STATUS)(((int)zukan.get_status[pos] & ~(0xf << shift)) | ((value & 0xf) << shift));
		}

		public static bool GetZukanFlag(bool[] flags, uint index)
		{
			return ((Buffer.GetByte(flags, (int)(index >> 3)) >> (int)(index & 7)) & 1) != 0;
		}

		public static void SetZukanFlag(bool[] flags, uint index, bool value)
		{
			int pos = (int)(index >> 3);
			int bit = (int)(index & 7);
			byte b = Buffer.GetByte(flags, pos);
			Buffer.SetByte(flags, pos, (byte)(((value ? 1 : 0) << bit) | (b & ~(1 << bit))));
		}

		// sex 1 (female): the female arrays, any other sex: the male ones.
		// National Dex mod (ZukanFormEx): seen as either sex in that colour, from the packed arrays
		public static bool ZukanWork_IsGetSexFlags(uint monsno, bool color)
		{
			if (monsno == 0 || DexIndexLimit <= monsno - 1)
				return false;
			ZUKAN_WORK zukan = PlayerWork.zukan;
			return GetZukanFlag(SelectSexFlags(zukan, 0, color), monsno - 1) || GetZukanFlag(SelectSexFlags(zukan, 1, color), monsno - 1);
		}

		public static bool ZukanWork_IsGetSexFlag(uint monsno, byte sex, bool color)
		{
			return monsno != 0 && monsno <= DexIndexLimit && GetZukanFlag(SelectSexFlags(PlayerWork.zukan, sex, color), monsno - 1);
		}

		public static bool[] SelectSexFlags(ZUKAN_WORK zukan, byte sex, bool color)
		{
			if (sex == 1)
				return color ? zukan.female_color_flag : zukan.female_flag;
			return color ? zukan.male_color_flag : zukan.male_flag;
		}

		public static bool ZukanWork_IsGet1(uint monsno)
		{
			if (DexIndexLimit <= monsno - 1)
				return false;
			return GetZukanStatus(PlayerWork.zukan, monsno - 1) == (int)GET_STATUS.GET;
		}

		public static bool ZukanWork_IsGet2(uint monsno, byte sex, int form, bool color)
		{
			bool[] formFlags = ZukanWork.FormFlagsFor(monsno, (Sex)sex, color, form);   // (National Dex: forms past a built-in array)
			if (formFlags == null)
			{
				bool[] flags = SelectSexFlags(PlayerWork.zukan, sex, color);
				if (flags == null)
					return false;
				return GetZukanFlag(flags, monsno - 1);
			}
			if ((uint)form < (uint)formFlags.Length)
				return formFlags[form] && global::ZukanFormEx.SexSeen(monsno, sex, form, color);
			return false;
		}

		public static int ZukanWork_GetStatus(uint monsno)
		{
			if (DexIndexLimit <= monsno - 1)
				return 0;
			return GetZukanStatus(PlayerWork.zukan, monsno - 1);
		}

		public static bool ZukanWork_IsSee(uint monsno)
		{
			if (DexIndexLimit <= monsno - 1)
				return false;
			return GetZukanStatus(PlayerWork.zukan, monsno - 1) == (int)GET_STATUS.SEE;
		}

		public static bool ZukanWork_IsUwasa(uint monsno)
		{
			if (DexIndexLimit <= monsno - 1)
				return false;
			return GetZukanStatus(PlayerWork.zukan, monsno - 1) == (int)GET_STATUS.UWASA;
		}

		// Departs from the pack, which did not refuse monsno 0 (its slot index wrapped and threw); sex UNKNOWN sets the male flag only.
		public static void ZukanWork_SetPoke(uint monsno, int get, byte sex, int form, bool color)
		{
			if (monsno == 0 || monsno >= DexIndexLimit)
				return;
			bool[] formFlags = ZukanWork.FormFlagsFor(monsno, (Sex)sex, color, form);   // (National Dex: forms past a built-in array)
			if (formFlags != null && (uint)form < (uint)formFlags.Length)
			{
				global::ZukanFormEx.SeeSex(monsno, sex, form, color, formFlags[form]);
				formFlags[form] = true;
			}
			ZUKAN_WORK zukan = PlayerWork.zukan;
			uint index = monsno - 1;
			int status = GetZukanStatus(zukan, index);
			if (status < get)
				status = get;
			SetZukanStatus(zukan, index, status);
			bool[] flags = SelectSexFlags(zukan, sex, color);
			if (flags != null)
				SetZukanFlag(flags, index, true);
		}

		public static int ZukanWork_SeeCount(bool isRating)
		{
			int count = 0;
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return 0;
			for (int i = 0; i < DexSpeciesLimit; i++)
			{
				if (isRating && Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, i + 1) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)i) > (int)GET_STATUS.UWASA)
					count++;
			}
			return count;
		}

		public static int ZukanWork_SeeSinouCount(bool isRating)
		{
			int count = 0;
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return 0;
			int[] nos = ZukanWork.ShinouZukanNos;
			for (int i = 0; i < nos.Length; i++)
			{
				int no = nos[i];
				if (isRating && Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, no) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)(no - 1)) > (int)GET_STATUS.UWASA)
					count++;
			}
			return count;
		}

		public static int ZukanWork_GetCount(bool isRating)
		{
			int count = 0;
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return 0;
			for (int i = 0; i < DexSpeciesLimit; i++)
			{
				if (isRating && Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, i + 1) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)i) == (int)GET_STATUS.GET)
					count++;
			}
			return count;
		}

		public static int ZukanWork_GetSinouCount(bool isRating)
		{
			int count = 0;
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return 0;
			int[] nos = ZukanWork.ShinouZukanNos;
			for (int i = 0; i < nos.Length; i++)
			{
				int no = nos[i];
				if (isRating && Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, no) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)(no - 1)) == (int)GET_STATUS.GET)
					count++;
			}
			return count;
		}

		// Departs from the pack, which tested the rating exclusions with no + 1 and read the status of slot no: ShinouZukanNos holds
		// species numbers (the Sinnoh counters above test no and read slot no - 1), so it checked the next species. Seen or caught.
		public static bool ZukanWork_CheckShinouZukanCompSee()
		{
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return false;
			int[] nos = ZukanWork.ShinouZukanNos;
			for (int i = 0; i < nos.Length; i++)
			{
				int no = nos[i];
				if (Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, no) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)(no - 1)) < (int)GET_STATUS.SEE)
					return false;
			}
			return true;
		}

		// Species 1..493 and ZenkokuCompGetExtraNos caught, less the rating exclusions; the national-dex flag is not tested.
		public static bool ZukanWork_CheckZenkokuZukanCompGet()
		{
			ZUKAN_WORK zukan = PlayerWork.zukan;
			if (!zukan.zukan_get)
				return false;
			for (int i = 0; i < ZUKAN_FLAG_BYTES; i++)
			{
				if (Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, i + 1) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)i) != (int)GET_STATUS.GET)
					return false;
			}
			for (int i = 0; i < ZenkokuCompGetExtraNos.Length; i++)
			{
				int no = ZenkokuCompGetExtraNos[i];
				if (Array.IndexOf(ZukanWork.Lumi_ZukanRatingExcludeNos, no) >= 0)
					continue;
				if (GetZukanStatus(zukan, (uint)(no - 1)) != (int)GET_STATUS.GET)
					return false;
			}
			return true;
		}

		// ---- Pokedex screen -----------------------------------------------------------------------------------------------------

		/// <summary>A line of the Pokedex's tables (dp_pokedex_*, ss_zkn_*) for a species and form by its name, e.g. ZKN_FORM_215_001;
		/// null without a text. Luminescent counts to it by the form's row in the personal table, where its two tables agree. A
		/// National Dex import moves those rows, and every form showed another's.</summary>
		public static string DexLabel(string messageFile, int monsNo, int formNo)
		{
			string stem = messageFile.StartsWith("ss_", StringComparison.Ordinal) ? messageFile.Substring(3).ToUpperInvariant() : "DP_" + messageFile.Substring(3);
			string label = stem + "_" + monsNo.ToString("D3") + "_" + formNo.ToString("D3");
			return string.IsNullOrEmpty(global::Dpr.Message.MessageManager.Instance.GetSimpleMessage(messageFile, label)) ? null : label;
		}

		// The description of the shown form, else the species' own.
		public static void DescText_SetupMessage(global::Dpr.UI.UIText text, string messageFile, int index, global::Dpr.UI.ZukanInfo zukanInfo)
		{
			string label = index == 0 ? null : DexLabel(messageFile, index, zukanInfo.Lumi_CurrentModelFormNo) ?? DexLabel(messageFile, index, 0);
			if (label != null) text.SetupMessage(messageFile, label);
			else text.SetupMessage(messageFile, index);
		}

		public static global::XLSXContent.PokemonInfo.SheetCatalog[] GetCatalogs(global::Dpr.UI.ZukanInfo zukanInfo, int monsNo, int formMax, bool isUnknownSex)
		{
			return zukanInfo.Lumi_GetCatalogs((MonsNo)monsNo, formMax, isUnknownSex);
		}
	}
}
#endif
