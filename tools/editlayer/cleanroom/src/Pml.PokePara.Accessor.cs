// Clean-room implementation (pilot 2). Written from specs/Pml.PokePara.Accessor.Initialize.spec.md and
// interface/Pml.PokePara.Accessor.interface.md only.
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Pml.PokePara
{
    public partial class Accessor
    {
        public static unsafe void Initialize()
        {
            // Layout facts from the interface.
            const int headerSize = 8;       // CoreDataHeader SIZE
            const int blockSize = 80;       // CoreData.CORE_DATA_BLOCK_SIZE
            const int blockCLangIdOffset = 0x3A;
            const int calcMaxHpOffset = 2;
            const int alignment = 16;

            IllegalCoreData = (byte*)UnsafeUtility.Malloc(CORE_DATA_SIZE, alignment, Allocator.Persistent);
            DummyWriteCoreData = (byte*)UnsafeUtility.Malloc(CORE_DATA_SIZE, alignment, Allocator.Persistent);
            IllegalCalcData = (byte*)UnsafeUtility.Malloc(CALC_DATA_SIZE, alignment, Allocator.Persistent);
            DummyWriteCalcData = (byte*)UnsafeUtility.Malloc(CALC_DATA_SIZE, alignment, Allocator.Persistent);

            UnsafeUtility.MemClear(IllegalCoreData, CORE_DATA_SIZE);
            UnsafeUtility.MemClear(DummyWriteCoreData, CORE_DATA_SIZE);
            UnsafeUtility.MemClear(IllegalCalcData, CALC_DATA_SIZE);
            UnsafeUtility.MemClear(DummyWriteCalcData, CALC_DATA_SIZE);

            // Illegal calc template: 1 max HP.
            *(ushort*)(IllegalCalcData + calcMaxHpOffset) = 1;

            // Illegal core template (plain, not encoded): an egg in the game's language.
            uint personalRnd = GetCoreDataHeader(IllegalCoreData)->personalRnd;
            byte posA = GetCoreDataBlockPos(personalRnd, CoreDataBlockId.A);
            byte posC = GetCoreDataBlockPos(personalRnd, CoreDataBlockId.C);
            byte* blockA = IllegalCoreData + headerSize + posA * blockSize;
            byte* blockC = IllegalCoreData + headerSize + posC * blockSize;
            *(ushort*)blockA = (ushort)global::Pml.MonsLimit.Tamago; // ours: the game wrote 494
            blockC[blockCLangIdOffset] = (byte)global::Pml.PmlUse.Instance.LangId;
        }
    }
}
