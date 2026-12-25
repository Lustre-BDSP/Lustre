namespace Lustre.Compat
{
    /// <summary>
    /// The string hash the game's code relies on. It stores and compares these numbers, so they must be the same in every
    /// run; today's string.GetHashCode() is seeded anew each time the program starts.
    /// </summary>
    public static class Il2CppStringHash
    {
        /// <summary>
        /// The number .NET Framework's String.GetHashCode() gives in a 64-bit process without randomised hashing
        /// (algorithm: Microsoft's .NET Framework reference source, mscorlib/system/string.cs, MIT licence).
        /// The text ends at its first NUL character. Null throws a NullReferenceException.
        /// </summary>
        public static int GetHashCode(string s)
        {
            unchecked
            {
                // Two interleaved hashes: characters at even places go into one, those at odd places into the other.
                int even = 5381;
                int odd = 5381;

                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (c == '\0')
                        break;

                    if ((i & 1) == 0)
                        even = (even * 33) ^ c;
                    else
                        odd = (odd * 33) ^ c;
                }

                return even + odd * 1566083941;
            }
        }
    }
}
