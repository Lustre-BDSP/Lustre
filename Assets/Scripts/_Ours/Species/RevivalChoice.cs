#if !SWITCH
// National Dex mod: Revival Blessing's choice. Our own (2026-12-22), written from Violet's behaviour: the move only
// files a request (its handler on UNCATEGORIZE_WAZA); once the action is over the player picks a fainted party member, and only then
// it comes back with half its HP (event 0xF0), "was revived and is ready to fight again!", and - a fainted partner in a double
// that still has its place - returns to the field.
// BDSP has the same stop for U-turn: the host asks for a Pokemon (SELECT_CHANGE_POKE), every client answers from its party screen or
// its AI, the answers go back to both players' battles, and the turn goes on. The choice rides on that stop:
//  - the host marks the positions that ask for a revival in the request's fifth position byte, which a request of one to four positions
//    never uses, so a U-turn in the same turn has its own stop and never takes the mark;
//  - the client lists fainted members instead of living ones, on the same party screen (so mouse, touch and controller work as there);
//  - the host checks the answer (a fainted member of the user's own party, no Egg) and otherwise, or with no answer, revives the first
//    fainted one; nothing of the switch itself runs.
// The hooks are m213's. Battle recordings: BDSP has the record format but nothing in the game plays one; in play mode the move keeps its
// old rule (the first fainted member, at once), so a recording never meets a stop it does not contain.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Dpr.UI;
using Pml;
using Pml.WazaData;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;

namespace NatDex
{
    public static class RevivalChoice
    {
        const int MARKS = 4;            // ServerSendData.POKECHANGE_REQUEST.requestPos: the byte that carries the marked positions
        internal const byte NOBODY = 0xFF;

        static void Probe(string name) => PcPlatform.PcTest.Probe("revival_" + name);

        internal static bool CanRevive(BTL_POKEPARAM poke) =>
            poke != null && Missing.HasNoHp(poke) && !poke.GetSrcDataConst().IsEgg(Pml.PokePara.EggCheckType.BOTH_EGG);

        internal static byte FirstFainted(BTL_PARTY party)
        {
            for (byte i = 0; i < party.GetMemberCount(); i++)
                if (CanRevive(party.GetMemberData(i)))
                    return i;
            return NOBODY;
        }

        // ---- the host ----

        sealed class Asked { public int Positions; }        // a bit for each BtlPokePos
        static readonly ConditionalWeakTable<PokeChangeRequest, Asked> s_asked = new ConditionalWeakTable<PokeChangeRequest, Asked>();

        /// <summary>The move: stop after this action and ask. False when the stop cannot be had (the battle is being decided, another stop
        /// outranks it, a recording plays): the caller revives the first fainted member at once.</summary>
        internal static bool Request(in EventHandlerArgs args, byte pokeID)
        {
            var section = args.pSectionContainer.GetSection_FromEvent_MemberChange();
            var interrupt = section.GetSharedData().GetInterruptAccessor();
            var pos = Common.PokeIDtoPokePos(args, pokeID);
            if (pos == BtlPokePos.POS_NULL || args.pMainModule.IsRecordPlayMode() || Common.CheckShowDown(args)
                || interrupt.GetRequest() != InterruptCode.NONE)
                return false;
            var requests = section.GetPokeChangeRequest();
            requests.Request(pos);
            s_asked.GetOrCreateValue(requests).Positions |= 1 << (int)pos;
            interrupt.Request(InterruptCode.POKE_CHANGE);
            Probe("asked");
            return true;
        }

        /// <summary>ServerRequestGenerator.GenerateSendData (m213, exit): which of the positions asked about are revivals.</summary>
        internal static unsafe void Mark(ServerRequestGenerator self, ServerRequest request)
        {
            var data = self.m_sendData_PokeChangeRequest;
            if (request is not (ServerRequest.SELECT_CHANGE_POKE or ServerRequest.SELECT_COVER_POKE) || data->requestPosNum > MARKS)
                return;
            data->requestPos[MARKS] = request == ServerRequest.SELECT_CHANGE_POKE && s_asked.TryGetValue(self.m_pPokeChangeRequest, out var asked)
                ? (byte)asked.Positions : (byte)0;
        }

        /// <summary>Section_Root_InterruptPokeChange.processInterruptPokeChangeAction (m213, entry; true = nothing else to do): the answers
        /// to marked positions revive; what is left is the game's own switch.</summary>
        internal static bool Answer(Section_Root_InterruptPokeChange self, PokeActionContainer actions)
        {
            if (!s_asked.TryGetValue(self.GetPokeChangeRequest(), out var asked) || asked.Positions == 0)
                return false;
            int open = asked.Positions;
            asked.Positions = 0;
            bool switches = false;
            for (byte i = 0; i < actions.GetCount(); i++)
            {
                var action = actions.Get(i);
                if (action.actionCategory != PokeActionCategory.PokeChange || action.bpp == null)
                    continue;
                int bit = 1 << (int)self.GetPokePos(action.bpp);
                if ((open & bit) == 0)
                {
                    switches |= !action.actionParam_PokeChange.depleteFlag;
                    continue;
                }
                open &= ~bit;
                action.fDone = true;
                Revive(self, action.bpp.GetID(), action.actionParam_PokeChange.depleteFlag ? NOBODY : action.actionParam_PokeChange.memberIdx);
            }
            for (int pos = 0; open != 0; pos++, open >>= 1)
                if ((open & 1) != 0)
                    Revive(self, self.GetPokeID((BtlPokePos)pos), NOBODY);
            if (switches)
                return false;
            if (self.GetSectionContainer().GetSection_ProcessInterruptPokeChangeAction().checkExpGet())
                self.GetSharedData().GetInterruptAccessor().Request(InterruptCode.LEVELUP);
            return true;
        }

        static void Revive(Section self, byte userID, byte member)
        {
            var party = userID != PokeID.INVALID ? self.GetPokeParty(MainModule.PokeIDtoClientID(userID)) : null;
            if (party == null)
                return;
            if (member >= party.GetMemberCount() || !CanRevive(party.GetMemberData(member)))
            {
                Probe("fallback");
                member = FirstFainted(party);
                if (member == NOBODY)
                    return;
            }
            self.GetSectionContainer().GetSection_Relive().Execute(new Section_Relive.Result(), Description(party.GetMemberData(member)));
            Probe("chosen_" + member);
        }

        internal static Section_Relive.Description Description(BTL_POKEPARAM target)
        {
            var d = new Section_Relive.Description();
            d.pokeID = target.GetID();
            d.recoverHP = (ushort)Math.Max(1u, calc.QuotMaxHP(target, 2, true));
            d.reliveMessage.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)BattleText.Revived);
            d.reliveMessage.AddArg(target.GetID());
            return d;
        }

        // ---- the client ----

        sealed class Choice { public bool Open; }
        static readonly ConditionalWeakTable<BTL_CLIENT, Choice> s_choices = new ConditionalWeakTable<BTL_CLIENT, Choice>();
        sealed class Screen { public bool Told; }
        static readonly ConditionalWeakTable<PokeSelParam, Screen> s_screens = new ConditionalWeakTable<PokeSelParam, Screen>();

        static bool Choosing(BTL_CLIENT self) => s_choices.TryGetValue(self, out var c) && c.Open;
        internal static bool IsRevival(PokeSelParam param) => param != null && s_screens.TryGetValue(param, out _);

        /// <summary>The client's step for a request, before its first turn (m213): does the request ask this client for a revival? A client asked
        /// for both at once answers the switch, and the host revives by its own rule.</summary>
        internal static unsafe void Begin(BTL_CLIENT self, bool change)
        {
            End(self);
            var choice = s_choices.GetOrCreateValue(self);
            if (!change)
                return;
            byte* data = null;
            self.m_adapter.GetRecvData((void**)&data);
            if (data == null || data[0] == 0 || data[0] > MARKS)
                return;
            int marks = data[1 + MARKS], count = data[0], kept = 0;
            bool revival = false, other = false;
            for (int i = 0; i < count; i++)
                if (self.m_mainModule.BtlPosToClientID((BtlPokePos)data[1 + i]) == self.m_myID)
                {
                    if ((marks >> data[1 + i] & 1) != 0) revival = true;
                    else other = true;
                }
            if (revival && other)
            {
                for (int i = 0; i < count; i++)
                {
                    byte pos = data[1 + i];
                    if (self.m_mainModule.BtlPosToClientID((BtlPokePos)pos) != self.m_myID || (marks >> pos & 1) == 0)
                        data[1 + kept++] = pos;
                }
                data[0] = (byte)kept;
                return;
            }
            choice.Open = revival;
        }

        internal static void End(BTL_CLIENT self)
        {
            if (s_choices.TryGetValue(self, out var choice))
                choice.Open = false;
            if (self.m_pokeSelParam != null)        // (the same object serves the ordinary party screen)
                s_screens.Remove(self.m_pokeSelParam);
        }

        /// <summary>BTL_CLIENT.countPuttablePokemons_sub (m213, exit): the members to choose from.</summary>
        internal static byte Candidates(BTL_CLIENT self, byte[] list, byte count)
        {
            if (!Choosing(self))
                return count;
            byte n = 0;
            for (byte i = 0; i < self.m_myParty.GetMemberCount(); i++)
                if (CanRevive(self.m_myParty.GetMemberDataConst(i)))
                {
                    if (list != null) list[n] = i;
                    n++;
                }
            return n;
        }

        /// <summary>BTL_CLIENT.selectPokemonUI_Core (m213, exit): the party screen it has just opened is a revival's.</summary>
        internal static void ScreenOpened(BTL_CLIENT self)
        {
            if (!Choosing(self) || IsRevival(self.m_pokeSelParam))
                return;
            s_screens.Add(self.m_pokeSelParam, new Screen());
            Probe("screen");
        }

        /// <summary>BTL_CLIENT.storePokeSelResult_ForceQuit (m213, entry): the time ran out - the first fainted member.</summary>
        internal static bool TimeOut(BTL_CLIENT self)
        {
            if (!Choosing(self))
                return false;
            byte member = FirstFainted(self.m_myParty);
            self.m_mainModule.BtlPosToClientID_and_PosIdx(self.m_myChangePokePos[0], out _, out byte posIdx);
            if (member == NOBODY) BTL_ACTION.SetChangeDepleteParam(ref self.m_actionParam[0]);
            else BTL_ACTION.SetChangeParam(ref self.m_actionParam[0], posIdx, member);
            self.storeActionSelectSendData(self.m_actionParam, 1);
            Probe("timeout");
            return true;
        }

        const int AssumedPower = 60;        // for moves whose power is only known when they are used

        /// <summary>
        /// The computer's Revival Blessing: puts the fainted Pokemon that would hurt <paramref name="target"/> most first.
        /// False for an ordinary switch, which the game sorts itself.
        /// </summary>
        internal static unsafe bool Rank(BTL_CLIENT self, byte* list, byte count, BTL_POKEPARAM target)
        {
            if (!Choosing(self))
                return false;
            Probe("ai_ranked");

            // Insertion from the front moves a Pokemon only past strictly worse ones, so equal ones keep their order.
            long* worth = stackalloc long[count + 1];
            for (int next = 0; next < count; next++)
            {
                byte place = list[next];
                long value = Worth(self, self.m_myParty.GetMemberDataConst(place), target);
                int at = next;
                for (; at > 0 && worth[at - 1] < value; at--)
                {
                    worth[at] = worth[at - 1];
                    list[at] = list[at - 1];
                }
                worth[at] = value;
                list[at] = place;
            }
            return true;
        }

        // The strongest hit it has against the target; below zero for one that is kept for a special moment.
        static long Worth(BTL_CLIENT self, BTL_POKEPARAM poke, BTL_POKEPARAM target)
        {
            if (poke == null)
                return 0;
            if (self.changeAI_IsSpecialMons(poke))
                return -1;
            if (target == null)
                return 0;

            long best = 0;
            for (byte i = 0; i < poke.WAZA_GetCount(); i++)
            {
                var move = poke.WAZA_GetID(i);
                if (poke.WAZA_GetPP(i) > 0 && WAZADATA.IsDamage(move))
                    best = Math.Max(best, ExpectedHit(poke, move, target));
            }
            return best;
        }

        // Not the real damage, only a number to compare: power, attack against defence, own type, effectiveness.
        static long ExpectedHit(BTL_POKEPARAM poke, WazaNo move, BTL_POKEPARAM target)
        {
            var type = WAZADATA.GetType(move);
            bool physical = WAZADATA.GetDamageType(move) == WazaDamageType.PHYSIC;
            long attack = poke.GetValue(physical ? BTL_POKEPARAM.ValueID.BPP_ATTACK : BTL_POKEPARAM.ValueID.BPP_SP_ATTACK);
            long defence = target.GetValue(physical ? BTL_POKEPARAM.ValueID.BPP_DEFENCE : BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE);

            long power = WAZADATA.GetPower(move);
            if (power <= 1)
                power = AssumedPower;
            long hit = power * 10 * Math.Max(attack, 1) / Math.Max(defence, 1);
            if (poke.IsMatchType(type))
                hit += hit / 2;
            return calc.AffDamage((uint)hit, calc.TypeAffPair(type, target.GetPokeType()));
        }

        // ---- the party screen ----

        const string TextFile = "ss_btl_pokelist", TextStyle = "msg_ui_btl_pokelist_error_03";

        internal static void Say(PokemonBattleWindow window, string text)
        {
            var file = Dpr.Message.MessageManager.Instance.GetMsgFile(TextFile);
            if (window._messageWindow != null) window._messageWindow.CloseWindow();     // (as the screen's own OpenMessageWindow)
            window._messageWindow = Dpr.MsgWindow.MsgWindowManager.OpenMsg(new Dpr.MsgWindow.MsgWindowParam {
                useMsgFile = file, textDataModel = Nuzlocke.NzText.Model(file, TextStyle, text),
                inputEnabled = true, inputCloseEnabled = true, onFinishedShowAllMessage = () => { } });
            if (window._messageWindowRoot != null) window._messageWindow.transform.position = window._messageWindowRoot.position;
        }

        /// <summary>PokemonBattleWindow.OnUpdate (m213, entry): the screen has opened; it says once what the choice is for.</summary>
        internal static void Tell(PokemonBattleWindow window)
        {
            if (window._selParam == null || !s_screens.TryGetValue(window._selParam, out var screen) || screen.Told
                || UIManager.Instance.GetCurrentUIWindow<UIWindow>() != window)
                return;
            screen.Told = true;
            Say(window, Text(0));
            Probe("prompt");
        }

        /// <summary>PokemonBattleWindow.PokemonSwap (m213, entry; true = handled): a fainted Pokemon is the answer, any other is refused.</summary>
        internal static bool Pick(PokemonBattleWindow window, BTL_POKEPARAM poke, PokemonBattleWindow.PositionType place)
        {
            if (!IsRevival(window._selParam) || poke.GetSrcData().IsEgg(Pml.PokePara.EggCheckType.BOTH_EGG))
                return false;       // (an Egg: the screen's own refusal)
            if (!CanRevive(poke))
            {
                Say(window, string.Format(Text(2), poke.GetSrcData().GetNickName()));
                Probe("refused");
                return true;
            }
            window.SetSelectPokemonParam(poke, place);
            window.onPokemonSwap?.Invoke(new List<BTL_POKEPARAM> { poke }, place);
            UIManager.Instance.CloseXMenu(closed => window.Close(closed, window._prevWindowId));
            Probe("picked");
            return true;
        }

        /// <summary>PokemonBattleWindow.GetContextMenuItems (m213, exit): "Revive" in place of "Swap Pokemon".</summary>
        internal static void Menu(PokemonBattleWindow window, List<ContextMenuItem.Param> items)
        {
            if (!IsRevival(window._selParam) || items == null)
                return;
            foreach (var item in items)
                if (item.menuId == ContextMenuID.BTL_CHANGE)
                    item.text = Text(1);
        }

        static string Text(int i) => (s_texts.TryGetValue(PcPlatform.PcDisplayOptions.LangCode(), out var t) ? t : s_texts["en"])[i];

        // the question, the menu entry, the refusal ({0} a Pokemon)
        static readonly Dictionary<string, string[]> s_texts = new Dictionary<string, string[]>
        {
            { "en", new[] { "Choose a Pokémon to revive.", "Revive", "{0} hasn’t fainted." } },
            { "jp_kanji", new[] { "復活させる　ポケモンを　選んでください。", "復活させる", "{0}は　ひんしではありません。" } },
            { "jp_kana", new[] { "ふっかつさせる　ポケモンを　えらんでください。", "ふっかつさせる", "{0}は　ひんしではありません。" } },
            { "fr", new[] { "Choisissez un Pokémon à ranimer.", "Ranimer", "{0} n’est pas K.O." } },
            { "it", new[] { "Scegli un Pokémon da rianimare.", "Rianima", "{0} non è esausto." } },
            { "de", new[] { "Wähle ein Pokémon, das wiederbelebt werden soll.", "Wiederbeleben", "{0} ist nicht kampfunfähig." } },
            { "es", new[] { "Elige un Pokémon para revivirlo.", "Revivir", "{0} no está debilitado." } },
            { "ko", new[] { "되살릴 포켓몬을 선택해 주세요.", "되살리기", "{0}: 기절한 상태가 아닙니다." } },
            { "sch", new[] { "请选择要复活的宝可梦。", "复活", "{0}没有陷入濒死状态。" } },
            { "tch", new[] { "請選擇要復活的寶可夢。", "復活", "{0}沒有陷入瀕死狀態。" } },
        };
    }
}
#endif
