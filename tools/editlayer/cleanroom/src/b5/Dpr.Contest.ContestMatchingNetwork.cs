namespace Dpr.Contest
{
    public partial class ContestMatchingNetwork
    {
        /// <summary>Packs this machine's contest entry (trainer, Pokemon, ball seals) and broadcasts it to all stations.</summary>
        public void SendEntryPlayerDataToAll(int userEntryNumber, float wazaSeqMaxTime, global::Dpr.BallDeco.AffixSealData[] sealDataArray)
        {
            // Only on creation; an existing object keeps its array.
            if (entryPlayerData == null)
            {
                entryPlayerData = new global::Dpr.Contest.ContestEntryPlayerNetData();
                entryPlayerData.data.sealDataArray = new global::Dpr.NetworkUtils.SealParam[20];
            }

            global::Dpr.Contest.EntryPlayerData entry = global::Dpr.Contest.ContestWork.entryPlayerDatas[userEntryNumber];

            // Copy (shares the sealDataArray object).
            global::Dpr.Contest.ContestEntryPlayerData d = entryPlayerData.data;
            d.playerSex = (byte)entry.playerSex;
            d.userLangId = (byte)global::Dpr.Message.MessageManager.Instance.UserLanguageID;
            d.fasion = entry.fashion;
            d.colorID = unchecked((byte)entry.colorID);
            // The ENTRY's field is passed by ref (it may be rewritten); the return value is sent.
            d.pokeNickName = global::Dpr.SubContents.Utils.CheckNGPokeName(ref entry.pokemonNickName, entry.monsNo, entry.monsLangID);
            d.monsNo = (ushort)entry.monsNo;
            d.monsFormNo = unchecked((byte)entry.formNo);
            d.monsSex = (byte)entry.monsSex;
            d.isRare = entry.isRare;
            d.rareType = (byte)entry.rareType;
            d.style = entry.style;
            d.beautiful = entry.beautiful;
            d.cute = entry.cute;
            d.clever = entry.clever;
            d.strong = entry.strong;
            d.fur = entry.fur;
            d.monsLangId = (byte)entry.monsLangID;
            d.wazaNo = (ushort)entry.wazaNo;
            d.wazaSeqTime = wazaSeqMaxTime;
            d.itemNo = entry.itemNo;
            d.ballID = (byte)entry.ballInfo.ballId;

            // Same array object, not a copy.
            entry.ballInfo.affixSealDatas = sealDataArray;
            entry.ballInfo.sealCnt = 0;

            // Shipped quirk: counts non-zero 16-bit SealIds while only the low byte is sent.
            for (int i = 0; i < sealDataArray.Length; i++)
            {
                // Destination slot bound-checked before the count changes (QUESTIONS 4).
                ref global::Dpr.NetworkUtils.SealParam destination = ref d.sealDataArray[i];
                if (sealDataArray[i].SealId != 0)
                {
                    entry.ballInfo.sealCnt++;
                }

                destination = new global::Dpr.NetworkUtils.SealParam
                {
                    sealID = unchecked((byte)sealDataArray[i].SealId),
                    sealPosX = sealDataArray[i].PositionX,
                    sealPosY = sealDataArray[i].PositionY,
                    sealPosZ = sealDataArray[i].PositionZ,
                };
            }

            entryPlayerData.data = d;
            SendDataToAll(entryPlayerData);
        }

        /// <summary>Reads another player's contest entry and stores it at that player's place.</summary>
        public global::Dpr.Contest.ContestEntryPlayerNetData ReceiveEntryPlayerData(global::INL1.PacketReader pr)
        {
            if (entryPlayerData == null)
            {
                // The sending side uses the same packet and counts on this many seal places.
                const int sealPlaces = 20;

                entryPlayerData = new global::Dpr.Contest.ContestEntryPlayerNetData();
                entryPlayerData.data.sealDataArray = new global::Dpr.NetworkUtils.SealParam[sealPlaces];
            }

            entryPlayerData.ReceivePacket(pr);

            var entry = global::Dpr.Contest.ContestWork.entryPlayerDatas[entryPlayerData.FromStationIndex];
            StoreEntryTrainer(entry, in entryPlayerData.data);
            StoreEntryPokemon(entry, in entryPlayerData.data);
            StoreEntryBall(entry, in entryPlayerData.data);

            return entryPlayerData;
        }

        /// <summary>Stores how the trainer looks and which language they play in.</summary>
        private static void StoreEntryTrainer(global::Dpr.Contest.EntryPlayerData entry, in global::Dpr.Contest.ContestEntryPlayerData received)
        {
            entry.playerSex = (global::Pml.Sex)received.playerSex;
            entry.colorID = received.colorID;
            entry.fashion = received.fasion;
            entry.userLangID = (global::Dpr.Message.MessageEnumData.MsgLangId)received.userLangId;
        }

        /// <summary>Stores the Pokemon, its move and its contest condition.</summary>
        private static void StoreEntryPokemon(global::Dpr.Contest.EntryPlayerData entry, in global::Dpr.Contest.ContestEntryPlayerData received)
        {
            var species = (global::Pml.MonsNo)received.monsNo;
            var language = (global::Dpr.Message.MessageEnumData.MsgLangId)received.monsLangId;
            string nickName = received.pokeNickName;

            entry.monsNo = species;
            entry.monsLangID = language;
            entry.pokemonNickName = global::Dpr.SubContents.Utils.CheckNGPokeName(ref nickName, species, language);
            entry.formNo = received.monsFormNo;
            entry.monsSex = (global::Pml.Sex)received.monsSex;
            entry.isRare = received.isRare;
            entry.rareType = (global::Pml.PokePara.RareType)received.rareType;
            entry.itemNo = received.itemNo;

            entry.wazaNo = (global::Pml.WazaNo)received.wazaNo;
            entry.wazaSeqTime = received.wazaSeqTime;

            entry.style = received.style;
            entry.beautiful = received.beautiful;
            entry.cute = received.cute;
            entry.clever = received.clever;
            entry.strong = received.strong;
            entry.fur = received.fur;
        }

        /// <summary>Stores the ball and its seals.</summary>
        private static void StoreEntryBall(global::Dpr.Contest.EntryPlayerData entry, in global::Dpr.Contest.ContestEntryPlayerData received)
        {
            var receivedSeals = received.sealDataArray;

            // Always a new array: the one in the entry may be a capsule of the player's save.
            var seals = new global::Dpr.BallDeco.AffixSealData[receivedSeals.Length];
            byte usedPlaces = 0;

            for (int place = 0; place < seals.Length; place++)
            {
                var seal = receivedSeals[place];
                seals[place] = new global::Dpr.BallDeco.AffixSealData
                {
                    SealId = seal.sealID,
                    PositionX = seal.sealPosX,
                    PositionY = seal.sealPosY,
                    PositionZ = seal.sealPosZ,
                };

                if (seal.sealID != 0)
                {
                    usedPlaces++;
                }
            }

            entry.ballInfo.ballId = (global::Pml.BallId)received.ballID;
            entry.ballInfo.affixSealDatas = seals;
            entry.ballInfo.sealCnt = usedPlaces;
        }
    }
}
