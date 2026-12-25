#if !SWITCH
using System;
using Dpr.Message;
using Dpr.UI;
using Pml;
using Pml.PokePara;

namespace PcPlatform
{
    /// <summary>Asks the player for a Pokemon's nickname. What happens with the answer is up to the caller.</summary>
    internal static class NicknameKeyboard
    {
        /// <summary>
        /// Opens the keyboard with an empty field. True: it is open, and <paramref name="answered"/> comes exactly once,
        /// with false for a cancelled or empty entry. False: there is no keyboard (an Egg, or another text is being
        /// entered) and <paramref name="answered"/> never comes.
        /// </summary>
        public static bool Ask(PokemonParam pokemon, Action<bool, string> answered)
        {
            if (pokemon == null || pokemon.IsEgg(EggCheckType.BOTH_EGG))
                return false;

            bool open = false;
            bool cancelledAtOnce = false;
            open = SoftwareKeyboard.Open(Texts(pokemon), SoftwareKeyboard.InputCheck, (success, text) =>
            {
                bool named = success && !string.IsNullOrEmpty(text);
                // A "no" from inside Open is either a refusal or a very quick cancel; only Open's result tells which.
                if (!named && !open)
                    cancelledAtOnce = true;
                else
                    answered?.Invoke(named, text);
            });

            if (open && cancelledAtOnce)
                answered?.Invoke(false, null);
            return open;
        }

        static SoftwareKeyboard.Param Texts(PokemonParam pokemon)
        {
            string header;
            switch (pokemon.GetSex())
            {
                case Sex.MALE: header = "SS_strinput_006"; break;
                case Sex.FEMALE: header = "SS_strinput_007"; break;
                default: header = "SS_strinput_005"; break;
            }

            // The header names the Pokemon, and other windows use the same word.
            MessageWordSetHelper.SetPokemonNickNameWord(0, pokemon, true);
            return new SoftwareKeyboard.Param
            {
                headerText = SoftwareKeyboard.GetMessageText(header),
                text = string.Empty,
                textMinLength = 1,
                textMaxLength = SoftwareKeyboard.LanguageMaxLength(6),
                invalidCharFlag = SoftwareKeyboard.InvalidChar.AtMark,
            };
        }
    }
}
#endif
