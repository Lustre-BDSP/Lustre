// Clean-room implementation of Pml.PokePara.Accessor.GetBankUniqueID() and Accessor.SetBankUniqueID(ulong), written only from
// the clean-room batch 9 spec and its interface. Needs AllowUnsafeBlocks.

namespace Pml.PokePara
{
    public partial class Accessor
    {
        /// <summary>Reads the 8-byte bank (HOME) unique ID of block D as one little-endian, unaligned ulong.</summary>
        public unsafe ulong GetBankUniqueID()
        {
            // Pinned for the whole access; a null or empty array gives a null address (not special-cased).
            fixed (byte* coreData = m_pCoreData)
            {
                DecodeAndCheckIllegalWrite();
                global::Pml.PokePara.CoreDataBlockD* block = GetCoreDataBlockD(coreData, false);
                ulong value = *(ulong*)block->bankUniqueID; // offset 0x3D: unaligned 8-byte read (wanted)
                UpdateChecksumAndEncode();
                return value;
            }
        }

        /// <summary>Writes the 8-byte bank (HOME) unique ID of block D as one little-endian, unaligned ulong, then re-encodes.</summary>
        public unsafe void SetBankUniqueID(ulong value)
        {
            fixed (byte* coreData = m_pCoreData)
            {
                DecodeAndCheckIllegalWrite();
                global::Pml.PokePara.CoreDataBlockD* block = GetCoreDataBlockD(coreData, true);
                *(ulong*)block->bankUniqueID = value; // offset 0x3D: unaligned 8-byte write (wanted)
                UpdateChecksumAndEncode();
            }
        }
    }
}
