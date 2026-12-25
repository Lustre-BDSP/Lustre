// Clean-room implementation of Dpr.UI.UIBattleMatchingTeamSelect.CheckIllegal (iterator with one inline lambda), written only from
// the clean-room batch 10 spec and
// its interface.

namespace Dpr.UI
{
    public partial class UIBattleMatchingTeamSelect
    {
        /// <summary>Builds _illegalList (team index -> six "not allowed" flags), asking the validation server when online, then calls onFinish.</summary>
        private global::System.Collections.IEnumerator CheckIllegal(global::System.Action onFinish)
        {
            _isServerError = false;

            if (!global::Dpr.BattleMatching.BattleMatchingWork.isBanIllegal)
            {
                if (onFinish != null)
                {
                    onFinish();
                }
                yield break;
            }

            if (_illegalList == null)
            {
                _illegalList = new global::System.Collections.Generic.Dictionary<int, bool[]>();
            }
            else
            {
                _illegalList.Clear();
            }

            bool isGlobal = global::Dpr.NetworkUtils.NetworkManager.IsInternetMode
                            && global::Dpr.BattleMatching.BattleMatchingWork.networkType == global::INL1.IlcaNetSessionNetworkType.Internet;
            bool processing = false;

            // -1 = the player's party, 0..5 = the battle teams. The loop index is shared by all passes (captured by the callback).
            for (int teamIndex = -1; teamIndex < 6; teamIndex++)
            {
                _illegalList.Add(teamIndex, new bool[6]);

                if (_closed)
                {
                    yield break; // shipped: onFinish is not called
                }

                global::Pml.PokePara.PokemonParam[] pokemonParams = GetPokemonParams(teamIndex);

                if (isGlobal)
                {
                    processing = true;
                    global::Dpr.NetworkUtils.NetworkManager.Instance.RequestValidateBattle(
                        pokemonParams,
                        (global::Dpr.NetworkUtils.ValidateCheckPluralResult result) =>
                        {
                            if (_closed)
                            {
                                processing = false;
                                return;
                            }

                            if (!result.bIsSuccess && isGlobal
                                && (result.validateResult == global::Dpr.NetworkUtils.ValidateResultID.SignatureError
                                    || result.validateResult == global::Dpr.NetworkUtils.ValidateResultID.ProcessError))
                            {
                                processing = false;
                                _isServerError = true;
                                return;
                            }

                            for (int i = 0; i < pokemonParams.Length; i++)
                            {
                                if (pokemonParams[i] != null && isGlobal && result.illegalList[i])
                                {
                                    _illegalList[teamIndex][i] = true;
                                }
                            }
                            processing = false;
                        });

                    while (processing)
                    {
                        yield return null;
                    }

                    if (_closed)
                    {
                        yield break; // shipped: onFinish is not called
                    }
                    if (_isServerError)
                    {
                        if (onFinish != null)
                        {
                            onFinish();
                        }
                        Back();
                        yield break;
                    }
                }
            }

            if (onFinish != null)
            {
                onFinish();
            }
        }
    }
}
