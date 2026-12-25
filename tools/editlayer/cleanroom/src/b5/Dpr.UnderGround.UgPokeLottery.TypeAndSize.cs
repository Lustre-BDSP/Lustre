// Clean-room implementation of Dpr.UnderGround.UgPokeLottery.TypeAndSize.Equals(object), written only from
// the clean-room batch 5 spec and
// its interface.

namespace Dpr.UnderGround
{
    public partial class UgPokeLottery
    {
        public partial struct TypeAndSize
        {
            /// <summary>Equal only to a boxed TypeAndSize with the same combined <c>value</c> (size / type not compared on their own).</summary>
            public override bool Equals(object obj)
            {
                if (obj == null)
                {
                    return false;
                }

                if (GetType() != obj.GetType())
                {
                    return false;
                }

                return ((TypeAndSize)obj).value == value;
            }
        }
    }
}
