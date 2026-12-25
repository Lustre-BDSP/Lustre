// Clean-room implementation (pilot 2). Written from specs/Dpr.NX.SaveSystem.SaveAsync.spec.md and
// interface/Dpr.NX.SaveSystem.interface.md only.
namespace Dpr.NX
{
    public partial class SaveSystem
    {
        public static void SaveAsync(byte[] data, bool writeMain, bool writeBackup)
        {
            SaveSystem instance = _Instance;
            if (data.Length != instance._buffer.Length)
                return;
            // Ours: a save asked for while one is being written follows it (the game dropped it, and its caller took it for saved).
            if (IsBusy())
            {
                global::PcPlatform.PcSaveNotice.Queue(data, writeMain, writeBackup);
                return;
            }

            instance._isBusy = true;
            global::PcPlatform.PcExitGuard.Enter();
            // Ours: a copy, since the caller serialises its next save into the same array while the thread may still be writing.
            data = (byte[])data.Clone();
            instance._saveDataPtr = data;
            // Ours: side files built here on the calling thread, Pokedex first; those of a save that waited were built with it.
            if (!global::PcPlatform.PcSaveNotice.SideFiles(out instance._dexExPtr, out instance._nuzPtr))
            {
                instance._dexExPtr = global::ZukanWorkEx.BuildSaveFile(data);
                instance._nuzPtr = global::Nuzlocke.NzRun.BuildSaveFile(data);
            }
            instance._writeMain = writeMain;
            instance._writeBackup = writeBackup;
            // Make every write above visible before the thread can see the request.
            System.Threading.Thread.MemoryBarrier();
            instance._saveRequest = true;
            instance.StartThread();
        }
    }
}
