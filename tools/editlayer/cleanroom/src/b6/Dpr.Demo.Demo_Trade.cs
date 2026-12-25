// Clean-room implementation of the coroutine Dpr.Demo.Demo_Trade.Main(), written only from
// the clean-room batch 6 spec and its interface.
// A C# iterator method; replaces the compiler state machine <Main>d__19 and its two lambdas <Main>b__19_0 (the OnCheckEnd
// handler) and <>c.<Main>b__19_1 (the DemoStock.Find predicate), which are ordinary lambdas here.

namespace Dpr.Demo
{
    public partial class Demo_Trade
    {
        /// <summary>Main phase of the trade cut-scene: timeline + messages, Pokedex entry, trade evolution, hand-off.</summary>
        public override System.Collections.IEnumerator Main()
        {
            // Plain assignment (replaces any existing handler).
            receiver.OnCheckEnd = (int _, float __) => { isTimelineComplete = true; };

            yield return new UnityEngine.WaitForSeconds(0.25f);

            DrawMessage(0);

            // Completion flag tested only after the open-window check.
            while (true)
            {
                if (global::Dpr.MsgWindow.MsgWindowManager.IsOpen)
                {
                    yield return new UnityEngine.WaitForSeconds(displayTime[nowMessageNo]);
                    CloseWindow();
                }

                if (isTimelineComplete)
                {
                    break;
                }

                yield return null;
            }

            global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Audio.AudioManager>.Instance.PlaySe(
                global::AK.EVENTS.M_FI011, (UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);

            // Index read after DrawNextMessage advanced it.
            DrawNextMessage();
            yield return new UnityEngine.WaitForSeconds(displayTime[nowMessageNo]);

            DrawNextMessage();
            yield return new UnityEngine.WaitForSeconds(displayTime[nowMessageNo]);

            yield return new UnityEngine.WaitForSeconds(0.25f);

            CloseWindow();
            yield return global::Dpr.SubContents.Utils.ZukanTouroku(FriendPokeParam_Copy, manager, IsGetMonsNo);

            // Trade evolution check (no yield from here on).
            global::Pml.PokeParty party = global::PlayerWork.playerParty;
            global::Pml.PokePara.EvolveSituation situation = new global::Pml.PokePara.EvolveSituation();
            global::poketool.poketool_evolution_util.SetupEvolveSituation(situation, false, global::PlayerWork.FieldWeather);

            global::EvolveDemoTools.Param param = default;
            param.party = party;
            param.pp = FriendPokeParam_Copy;
            param.criticalCount = 0;
            param.situation = situation;

            global::Pml.MonsNo nextMonsNo;
            uint evolutionRoot;
            if (global::EvolveDemoTools.CanEvolve(out nextMonsNo, out evolutionRoot, party, FriendPokeParam_Copy, situation,
                    MyPokeParam_Copy, global::Pml.ItemNo.DUMMY_DATA))
            {
                global::EvolveDemoTools.DoEvolve(param, null, MyPokeParam_Copy, global::Pml.ItemNo.DUMMY_DATA, OnEndDemo, true);
            }

            // Exact runtime type match (not "is").
            DemoBase found = manager.DemoStock.Find(x => x.GetType() == typeof(Demo_Evolve));
            if (found is not null)
            {
                Demo_Evolve evolve = (Demo_Evolve)found;
                evolve.IsTradeAffter = true;
                evolve.TradeAfter_RealPokeParam = FriendPokeParam;
                evolve.IsGetEvolveMonsNo = IsGetEvolvedMonsNo;
            }
            else
            {
                global::PlayerWork.isPlayerInputActive = true;
            }

        }
    }
}
