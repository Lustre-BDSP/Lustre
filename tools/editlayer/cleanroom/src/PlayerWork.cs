// Clean-room implementation (pilot 2). Written from specs/PlayerWork.CustomSaveOperation.spec.md,
// specs/PlayerWork.CustomSaveAsyncOperation.spec.md, specs/PlayerWork.defaultPokeNo.spec.md (batch 3) and
// interface/PlayerWork.interface.md only.
public partial class PlayerWork
{
    protected override bool CustomSaveOperation()
    {
        // Ours: stamp the version being played (the shipped Brilliant Diamond wrote 0).
        _saveData.playerData.mystatus.rom_code = global::PcPlatform.PcConfig.RomCode;
        global::NatDex.RiftRoom.Saving();       // (as below)
        global::Mega.GimmickBag.Saving();
        try { ToBytes(_saveData, ref _writeSrcBuffer); }
        finally { global::Mega.GimmickBag.Saved(); global::NatDex.RiftRoom.Saved(); }
        makeSaveDataHash(ref _writeSrcBuffer);
        // Ours: a write that failed (another Lustre window has the save folder, a full disk) goes to the save thread, which tries
        // again and tells the player. Returning false would only make the base class put the data into the engine's settings.
        if (!global::Dpr.NX.SaveSystem.Save(_writeSrcBuffer, _isMainSave, _isBackupSave))
            global::Dpr.NX.SaveSystem.SaveAsync(_writeSrcBuffer, _isMainSave, _isBackupSave);
        _isMainSave = true;
        _isBackupSave = false;
        return true;
    }

    // Batch 3: specs/PlayerWork.CustomSaveAsyncOperation.spec.md
    protected override bool CustomSaveAsyncOperation()
    {
        OnPreSave();
        // Ours: stamp the version being played (the game always wrote 0).
        _saveData.playerData.mystatus.rom_code = global::PcPlatform.PcConfig.RomCode;
        // Ours, National Dex: a save made behind a distortion rift has the player in front of it.
        global::NatDex.RiftRoom.Saving();
        // ... and its own items lie where a game without it does not see them.
        global::Mega.GimmickBag.Saving();
        try { ToBytes(_saveData, ref _writeSrcBuffer); }
        finally { global::Mega.GimmickBag.Saved(); global::NatDex.RiftRoom.Saved(); }
        if (global::Lumi.LumiMode.On)
            global::Lumi.SaveDex.PlayerWork_CustomSaveAsyncOperation_NewHook(this, ref _writeSrcBuffer); // no hash in Luminescent's layout
        else
            makeSaveDataHash(ref _writeSrcBuffer);
        global::Dpr.NX.SaveSystem.SaveAsync(_writeSrcBuffer, _isMainSave, _isBackupSave);
        _isMainSave = true;
        _isBackupSave = false;
        return true;
    }

    // Batch 3: specs/PlayerWork.defaultPokeNo.spec.md
    public static global::Pml.MonsNo defaultPokeNo
    {
        get
        {
            DPData.DefaultPokeType type = defaultPokeType;
            global::Pml.MonsNo starter;
            if (type == DPData.DefaultPokeType.KUSA)
                starter = global::Pml.MonsNo.NAETORU;
            else if (type == DPData.DefaultPokeType.MIZU)
                starter = global::Pml.MonsNo.POTTYAMA;
            else
                starter = global::Pml.MonsNo.HIKOZARU;
            // Ours: the randomizer may replace the starter (returns its argument when its option is off).
            return (global::Pml.MonsNo)global::PcRandomizer.Starter((int)starter);
        }
    }
}
