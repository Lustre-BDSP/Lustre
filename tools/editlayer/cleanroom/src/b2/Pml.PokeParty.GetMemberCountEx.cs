namespace Pml
{
    public sealed partial class PokeParty
    {
        /// <summary>
        /// Counts the party's Pokemon of a kind. Bit n of <paramref name="pass_idx_bit"/> leaves out slot n;
        /// slots past the eighth have no bit and always count.
        /// </summary>
        public uint GetMemberCountEx(global::Pml.PokeParty.CountType type, byte pass_idx_bit)
        {
            const int maskedSlots = 8;

            uint count = 0;
            for (int slot = 0; slot < m_memberCount; slot++)
            {
                bool leftOut = slot < maskedSlots && (pass_idx_bit & (1 << slot)) != 0;
                if (!leftOut && IsMemberOfKind(m_member[slot], type)
                    // Ours, National Dex: one the import lacks is no battler beside others (NatDex.Missing)
                    && !(type == global::Pml.PokeParty.CountType.BATTLE_ENABLE && global::NatDex.Missing.SitsOut(m_member[slot], this)))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsMemberOfKind(
            global::Pml.PokePara.PokemonParam member,
            global::Pml.PokeParty.CountType type)
        {
            if (member == null || member.IsNull())
            {
                return false;
            }

            switch (type)
            {
                case global::Pml.PokeParty.CountType.ALL:
                    return true;
                case global::Pml.PokeParty.CountType.NOT_EGG:
                    return !member.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                case global::Pml.PokeParty.CountType.BATTLE_ENABLE:
                    return !member.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) && !member.IsHpZero();
                case global::Pml.PokeParty.CountType.BOTH_EGG:
                    return member.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                case global::Pml.PokeParty.CountType.ONLY_LEGAL_EGG:
                    return member.IsEgg(global::Pml.PokePara.EggCheckType.ONLY_LEGAL_EGG);
                case global::Pml.PokeParty.CountType.ONLY_ILLEGAL_EGG:
                    return member.IsEgg(global::Pml.PokePara.EggCheckType.ONLY_ILLEGAL_EGG);
                default:
                    return false;
            }
        }
    }
}
