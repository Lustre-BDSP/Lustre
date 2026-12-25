// Clean-room implementation of AddRecvData, GetRecvDatas, DebugOneDayHistory, ResetOneDayReceivedDatas, SetOnceReceiveFlag,
// SetOneDayReceiveFlag and ConvertData<T>, written only from the clean-room batch 9 spec and its interface.

public static partial class MysteryGiftWork
{
    /// <summary>Records one received gift at the top of the saved history, shifting the older entries down (the last one drops out).</summary>
    public static void AddRecvData(global::DPData.MysteryGift.RecvData recvData)
    {
        global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;
        global::DPData.MysteryGift.RecvData[] recvDatas = save.recvDatas; // shared with the saved block

        for (int i = recvDatas.Length - 1; i > 0; i--)
        {
            recvDatas[i] = recvDatas[i - 1];
        }

        recvDatas[0] = recvData; // empty array: IndexOutOfRangeException, nothing written back (shipped)
        m_mysteryGiftData = save;
    }

    /// <summary>The live received-gift history array of the save (not a copy).</summary>
    public static global::DPData.MysteryGift.RecvData[] GetRecvDatas()
    {
        return m_mysteryGiftData.recvDatas;
    }

    /// <summary>Counts a wrong serial code. Returns whether entering codes is locked now.</summary>
    public static bool IncNgCount()
    {
        // A wrong code only counts when the server's time is known, as the lock is measured by it.
        if (GetGameServerTime(out long now))
        {
            global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;
            save.serialLockTimestamp = now;
            save.ngCounter = (byte)global::System.Math.Min(save.ngCounter + 1, InputNgCount);
            save.ngFlag = save.ngCounter == InputNgCount;
            m_mysteryGiftData = save;
        }

        return m_mysteryGiftData.ngFlag;
    }

    /// <summary>Makes the entry of the "received gifts" list for a gift. The caller adds the time.</summary>
    public static global::DPData.MysteryGift.RecvData CreateRecvData(global::DPData.MysteryGiftData data)
    {
        var entry = default(global::DPData.MysteryGift.RecvData);
        entry.Clear();
        entry.dataType = data.commonData.dataType;
        entry.deliveryId = (ushort)(data.commonData.deliveryID & 0xFFFF);
        entry.textId = data.commonData.cardMessageID;

        // A gift holds one kind of thing and the rest of it is empty,
        // so whatever is there can be taken without asking for the kind.
        entry.moneyData = data.moneyData;
        entry.itemDatas = data.itemData.itemInfos ?? data.underGroundItemData.itemInfos ?? entry.itemDatas;
        entry.dressIds = (global::PlayerWork.playerSex ? data.dressUpData.maleDressIds : data.dressUpData.femaleDressIds) ?? entry.dressIds;

        // An empty Pokemon cannot be converted.
        if (entry.dataType == (byte)global::DPData.MysteryGift.DataType.Monster)
        {
            ConvertRecvPokemonData(data.pokemonData, out entry.monsData);
        }

        return entry;
    }

    /// <summary>Decodes one downloaded gift record, provided it arrived undamaged.</summary>
    public static global::DPData.MysteryGift.ConvertResult ConvertMysteryGiftData(byte[] dataBytes, out global::DPData.MysteryGiftData mysteryGiftData)
    {
        const int headerSize = 32;

        mysteryGiftData = default;
        if (dataBytes.Length != global::DPData.MysteryGiftData.DataSize)
        {
            return global::DPData.MysteryGift.ConvertResult.INVALID_ARGUMENT;
        }

        // Has to be read before the check, which wipes it from the array.
        mysteryGiftData.crc = ConvertData<ushort>(dataBytes, global::DPData.MysteryGiftData.CrcIndex);
        if (!CheckCrc(dataBytes, mysteryGiftData.crc))
        {
            return global::DPData.MysteryGift.ConvertResult.CRC_ERROR;
        }

        mysteryGiftData.commonData = ConvertData<global::DPData.MysteryGiftCommonData>(dataBytes, 0);
        switch ((global::DPData.MysteryGift.DataType)mysteryGiftData.commonData.dataType)
        {
            case global::DPData.MysteryGift.DataType.Monster:
                mysteryGiftData.pokemonData = ConvertData<global::DPData.MysteryGiftPokemonData>(dataBytes, headerSize);
                break;
            case global::DPData.MysteryGift.DataType.Items:
                mysteryGiftData.itemData = ConvertData<global::DPData.MysteryGiftItemData>(dataBytes, headerSize);
                break;
            case global::DPData.MysteryGift.DataType.DressUp:
                mysteryGiftData.dressUpData = ConvertData<global::DPData.MysteryGiftDressUpData>(dataBytes, headerSize);
                break;
            case global::DPData.MysteryGift.DataType.Money:
                mysteryGiftData.moneyData = ConvertData<uint>(dataBytes, headerSize);
                break;
            case global::DPData.MysteryGift.DataType.UnderGroundItem:
                mysteryGiftData.underGroundItemData = ConvertData<global::DPData.MysteryGiftUnderGroundItemData>(dataBytes, headerSize);
                break;
            default:
                return global::DPData.MysteryGift.ConvertResult.INVALID_ARGUMENT;
        }

        return global::DPData.MysteryGift.ConvertResult.SUCCESS;
    }

    /// <summary>Debug: fills every once-per-day slot with delivery 200 + slot, stamped today (+ addDay on the day-of-month).</summary>
    public static void DebugOneDayHistory(int addDay = 0)
    {
        global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;

        // addDay goes straight into the day field (out of range throws, nothing saved; shipped). Milliseconds are dropped.
        global::System.DateTime now = global::GameManager.nowTime;
        long fileTime = new global::System.DateTime(now.Year, now.Month, now.Day + addDay, now.Hour, now.Minute, now.Second).ToFileTime();

        global::DPData.MysteryGift.OneDayData[] oneDayDatas = save.oneDayDatas;
        for (int i = 0; i < oneDayDatas.Length; i++)
        {
            oneDayDatas[i].deliveryId = unchecked((ushort)(200 + i));
            oneDayDatas[i].timestamp = fileTime;
        }

        m_mysteryGiftData = save;
    }

    /// <summary>Clears the "received today" time of every once-per-day slot (delivery ids kept).</summary>
    public static void ResetOneDayReceivedDatas()
    {
        global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;
        global::DPData.MysteryGift.OneDayData[] oneDayDatas = save.oneDayDatas;
        for (int i = 0; i < oneDayDatas.Length; i++)
        {
            oneDayDatas[i].timestamp = 0;
        }

        m_mysteryGiftData = save;
    }

    /// <summary>Sets the received bit of a once-only delivery; the save copy is written back only when the helper reports true.</summary>
    private static void SetOnceReceiveFlag(ushort deliveryId)
    {
        global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;
        if (global::INL1.IlcaNetServerDelivery.OkurimonoIdFlagSet(deliveryId, ref save.receiveFlag))
        {
            m_mysteryGiftData = save;
        }
    }

    /// <summary>Records a once-per-day delivery: same id slot gets the new time, else the first slot from an earlier calendar day.</summary>
    private static void SetOneDayReceiveFlag(ushort deliveryId, long timestamp)
    {
        global::DPData.MysteryGiftSaveData save = m_mysteryGiftData;
        global::DPData.MysteryGift.OneDayData[] oneDayDatas = save.oneDayDatas;

        for (int i = 0; i < oneDayDatas.Length; i++)
        {
            if (oneDayDatas[i].deliveryId == deliveryId)
            {
                oneDayDatas[i].timestamp = timestamp;
                m_mysteryGiftData = save;
                return;
            }
        }

        // Calendar dates only (local midnight), shipped.
        global::System.DateTime received = global::System.DateTime.FromFileTime(timestamp);
        global::System.DateTime today = new global::System.DateTime(received.Year, received.Month, received.Day);

        for (int i = 0; i < oneDayDatas.Length; i++)
        {
            global::System.DateTime stored = global::System.DateTime.FromFileTime(oneDayDatas[i].timestamp);
            global::System.DateTime storedDate = new global::System.DateTime(stored.Year, stored.Month, stored.Day);
            if ((today - storedDate).TotalDays >= 1.0)
            {
                oneDayDatas[i].deliveryId = deliveryId;
                oneDayDatas[i].timestamp = timestamp;
                m_mysteryGiftData = save;
                return;
            }
        }

        // No free slot: nothing changed or saved.
    }

    /// <summary>Marshals sizeof(T) bytes of dataBytes from start into a T through an unmanaged block.</summary>
    private static T ConvertData<T>(byte[] dataBytes, int start)
    {
        int size = global::System.Runtime.InteropServices.Marshal.SizeOf<T>();
        global::System.IntPtr block = global::System.Runtime.InteropServices.Marshal.AllocHGlobal(size);

        // Shipped has no try/finally: a failing copy leaks the block and propagates.
        global::System.Runtime.InteropServices.Marshal.Copy(dataBytes, start, block, size);
        T result = global::System.Runtime.InteropServices.Marshal.PtrToStructure<T>(block);
        global::System.Runtime.InteropServices.Marshal.FreeHGlobal(block);
        return result;
    }

    // Picks the nickname and the trainer name of a gift Pokemon for the language the player plays in,
    // and the language the nickname is written in. A language gifts have no names for gives null, null
    // and 0; the callers replace empty names and a 0 language themselves.
    private static void GetPokemonNameAndLanguage(global::DPData.MysteryGiftPokemonData pokemonData, global::Dpr.Battle.Logic.MyStatus myStatus, out string nickName, out string parentName, out byte nickNameLang)
    {
        // Place of each language in the gift's name lists. Spelled out because the language
        // numbers have a gap between German and Spanish.
        int place = myStatus.lang switch
        {
            global::Dpr.Message.MessageEnumData.MsgLangId.JPN => 0,
            global::Dpr.Message.MessageEnumData.MsgLangId.USA => 1,
            global::Dpr.Message.MessageEnumData.MsgLangId.FRA => 2,
            global::Dpr.Message.MessageEnumData.MsgLangId.ITA => 3,
            global::Dpr.Message.MessageEnumData.MsgLangId.DEU => 4,
            global::Dpr.Message.MessageEnumData.MsgLangId.ESP => 5,
            global::Dpr.Message.MessageEnumData.MsgLangId.KOR => 6,
            global::Dpr.Message.MessageEnumData.MsgLangId.SCH => 7,
            global::Dpr.Message.MessageEnumData.MsgLangId.TCH => 8,
            _ => -1,
        };

        if (place < 0)
        {
            nickName = null;
            parentName = null;
            nickNameLang = 0;
            return;
        }

        nickName = pokemonData.nickNames[place].name;
        nickNameLang = pokemonData.nickNames[place].languageId;
        parentName = pokemonData.parentNames[place].name;
    }
}
