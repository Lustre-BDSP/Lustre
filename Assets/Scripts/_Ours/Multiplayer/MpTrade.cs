#if !SWITCH
// Multiplayer stage 4: a trade between two players in the overworld - this player's side (MpDeal carries it, the host decides).
// docs/MULTIPLAYER_SECURITY.md "Stage 4 design".
//
// The game's own trade box drives it (BoxWindow in its network-trade mode, as the Union Room's TradeSelectPokeModel opens it):
// pick a Pokemon -> it is offered (its 328-byte core data); the other's offer (checked by the host AND here, MpPeerData) is shown
// in the box -> "Trade" agrees to that pair (both hashes), "choose again" sends both back to picking -> both agreed: the box's
// last OK -> this player journals the pair (below) and confirms -> both confirmed: the host commits -> the received Pokemon
// takes the given one's place as the Union Room's TradeStateModel.ReplacePoke does it (new owner info, Pokedex, ball capsule
// off, trade evolution), the game saves, and the game's trade demo plays (Demo_Trade - it closes the box).
// Network events only set flags; the box is moved from Update (the host's own messages arrive inside its own calls).
// Journal (rule 5; saves/Multiplayer/trade.journal, MpTradeJournal - fixed names, nothing from the network names it): written
// before confirming (state Confirmed) and again on the commit (state Committed), deleted once the save is written. On load:
// Committed is applied if the given Pokemon is still in its place (a crash before the save); Confirmed is asked about when this
// player is in the same session again (MpDeal.Ask) and applied only if the host says it was committed - otherwise dropped
// (this player keeps their own Pokemon). It belongs to one save (trainer id + name) and is ignored by any other. One that cannot be read or
// is a newer Lustre's counts as neither done nor cancelled: it is kept, and the player is told.
using System;
using System.Collections.Generic;
using System.IO;
using Dpr.UI;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTrade
    {
        public enum Step { None, Box, Committed, Demo }

        static Step step;
        static MpDeal.Deal deal;
        static BoxWindow box;
        static string otherName = "";

        // this player's pick
        static int myTray, myPos;
        static byte[] myCore, myHash;
        // the other's offer
        static byte[] theirCore, theirHash;
        static uint theirTrainer;
        static bool shown;            // put into the box
        static bool agreedIn, committedIn, cancelledIn, reselectIn, confirmedSent;
        static MpDeal.Reason cancelReason;
        static bool saving;
        static float savingSince;

        public static Step Now => step;
        public static string LastResult { get; private set; } = "";
        public static BoxWindow Box => box;

        static void Log(string s) { UnityEngine.Debug.Log("[MpTrade] " + s); }

        /// <summary>(MpSession) Hooks the deal events once.</summary>
        internal static void Install()
        {
            MpDeal.Started -= OnStarted; MpDeal.Started += OnStarted;
            MpDeal.Offered -= OnOffered; MpDeal.Offered += OnOffered;
            MpDeal.Reselected -= OnReselected; MpDeal.Reselected += OnReselected;
            MpDeal.OfferLacks -= OnOfferLacks; MpDeal.OfferLacks += OnOfferLacks;
            MpDeal.SumsReceived -= OnSums; MpDeal.SumsReceived += OnSums;
            MpDeal.Agreed -= OnAgreed; MpDeal.Agreed += OnAgreed;
            MpDeal.Committed -= OnCommitted; MpDeal.Committed += OnCommitted;
            MpDeal.Cancelled -= OnCancelled; MpDeal.Cancelled += OnCancelled;
            MpDeal.Outcome -= OnOutcome; MpDeal.Outcome += OnOutcome;
            SmartPoint.AssetAssistant.Sequencer.update -= Update;
            SmartPoint.AssetAssistant.Sequencer.update += Update;
            journalChecked = false;
        }

        // ------------------------------------------------------------------ deal events (flags only)

        static void OnStarted(MpDeal.Deal d)
        {
            if (d.Kind != MpDeal.Kind.Trade || step != Step.None) return;
            deal = d;
            otherName = MpWorld.NameOf(d.Other) ?? "?";
            ClearPicks();
            cancelledIn = false;
            step = Step.Box;
            LastResult = LastNotice = "";
            PlayerWork.isPlayerInputActive = false;
            UnionWork.SetBoxState(UnionWork.BoxState.NONE);
            box = UIManager.Instance.CreateUIWindow<BoxWindow>(UIWindowID.BOX);
            box.onClosed = w => OnBoxClosed(w as BoxWindow);
            // (the name is shown by the box through the game's own name check, as the Union Room's partner name)
            box.Open(MpText.Plain(otherName), PlayerWork.msgLangID, OnSelected, OnDecide, OnConfirm, OnComplete, OnCancelSelect, true, UIWindow.WINDOWID_FIELD);
            Log("trading with #" + d.Other + " (deal " + d.Id + ")");
        }

        static void OnOffered(MpDeal.Deal d, uint trainer, byte[] core)
        {
            if (d != deal || step != Step.Box) return;
            bool sound = MpPeerData.Traded(core, out var why, out var lack, out _);
            if (sound && lack != MpLack.None)
            {
                // (a Pokemon of a game this player did not import: both choose again)
                Log("the other's offer is not in this game: " + why);
                Notice("Your game does not have {0}'s Pokémon, or something it has. Choose again.", MpText.Plain(otherName));
                MpDeal.Lacks(lack);
                MpDeal.Reselect();
                ClearPicks();
                reselectIn = true;
                return;
            }
            if (!sound)
            {
                Log("the other's offer refused here: " + why);
                MpDeal.Cancel();
                cancelReason = MpDeal.Reason.Invalid; cancelledIn = true;
                return;
            }
            theirCore = core; theirHash = MpDeal.Hash(core); theirTrainer = trainer;
            shown = false; agreedIn = false;
            CompareValues();
        }

        static void OnOfferLacks(MpDeal.Deal d, MpLack what)
        {
            if (d != deal || step != Step.Box || myCore == null) return;
            var mine = MpPeerData.Pokemon(myCore, out _);
            if (mine != null) Notice("{0}'s game does not have {1}. Choose another Pokémon.", MpText.Plain(otherName), MpTeamCheck.Described(mine, what));
        }

        // Both offers are in: each game tells the other its sums for the pair. Values that differ do not stop a trade - each game works the
        // Pokemon out by its own tables - but the players read it before they confirm.
        static uint myPair, theirPair;
        static MpPokeSums mySumsOfMine, mySumsOfTheirs, theirSumsOfMine, theirSumsOfTheirs;

        static uint PairOf(byte[] a, byte[] b)      // (the same number on both sides)
        {
            uint x = BitConverter.ToUInt32(a, 0), y = BitConverter.ToUInt32(b, 0);
            return x ^ y ^ 0x5055u;
        }

        static void CompareValues()
        {
            if (myCore == null || theirCore == null) return;
            var mine = MpPeerData.Pokemon(myCore, out _); var theirs = MpPeerData.Pokemon(theirCore, out _);
            if (mine == null || theirs == null) return;
            myPair = PairOf(myHash, theirHash);
            mySumsOfMine = MpRuleRecords.Of(mine); mySumsOfTheirs = MpRuleRecords.Of(theirs);
            MpDeal.Sums(myPair, mySumsOfMine, mySumsOfTheirs);
            TellValues();
        }

        static void OnSums(MpDeal.Deal d, uint pair, MpPokeSums ofMine, MpPokeSums ofTheirs)
        {
            if (d != deal || step != Step.Box) return;
            theirPair = pair; theirSumsOfMine = ofMine; theirSumsOfTheirs = ofTheirs;
            TellValues();
        }

        static void TellValues()
        {
            if (myPair == 0 || myPair != theirPair || myCore == null || theirCore == null) return;
            // (what Mega Evolution makes of it is a matter for a battle, not for its new trainer)
            const MpRulePart Told = MpRulePart.Values | MpRulePart.Moves | MpRulePart.Item;
            foreach (var (core, part) in new[] { (myCore, mySumsOfMine.Compare(theirSumsOfMine) & Told), (theirCore, mySumsOfTheirs.Compare(theirSumsOfTheirs) & Told) })
            {
                if (part == MpRulePart.None) continue;
                var p = MpPeerData.Pokemon(core, out _);
                if (p == null) continue;
                Log("the games differ about an offer (" + part + ")");
                LastNotice = MpTeamCheck.Different(p, part) + " " + PcPlatform.PcStartMenuWords.W("You can still trade it.");
                MpChat.Notice(LastNotice);
            }
            theirPair = 0;                      // (once per pair)
        }

        /// <summary>(tests) The last line this trade showed.</summary>
        public static string LastNotice { get; private set; } = "";
        static void Notice(string text, params object[] args) { LastNotice = PcPlatform.PcStartMenuWords.W(text, args); MpChat.Notice(LastNotice); }

        static void OnReselected(MpDeal.Deal d)
        {
            if (d != deal || step != Step.Box || confirmedSent) return;
            ClearPicks();                    // (now: an offer of the new round may follow in the same frame)
            reselectIn = true;
        }
        static void OnAgreed(MpDeal.Deal d) { if (d == deal && step == Step.Box) agreedIn = true; }
        static void OnCommitted(MpDeal.Deal d) { if (d == deal && step == Step.Box) committedIn = true; }
        static void OnCancelled(MpDeal.Deal d, MpDeal.Reason r)
        {
            if (d != deal || step != Step.Box) return;
            cancelReason = r; cancelledIn = true;
        }

        static void ClearPicks()
        {
            myTray = int.MinValue; myPos = -1; myCore = myHash = null;
            theirCore = theirHash = null; theirTrainer = 0; myPair = theirPair = 0;
            shown = agreedIn = committedIn = reselectIn = confirmedSent = false;
        }

        // ------------------------------------------------------------------ the box's callbacks

        static void OnSelected(BoxWindow w, BoxWindow.SelectedPokemon[] picks)
        {
            if (step != Step.Box || picks == null || picks.Length < 1) return;
            var sel = picks[0];
            var p = sel.TrayIndex >= 0 ? Dpr.Box.BoxPokemonWork.GetPokemon(sel.TrayIndex, sel.IndexInTray)
                : PlayerWork.playerParty.GetMemberPointerConst((uint)sel.IndexInTray);
            PokeDupeChecker.UpdateIllegalFlagAll();
            if (p == null || p.GetDprIllegalFlag()) { UnionWork.SetBoxState(UnionWork.BoxState.INVALID_DATA); return; }
            myTray = sel.TrayIndex; myPos = sel.IndexInTray;
            myCore = (byte[])p.GetCoreData().Clone();
            myHash = MpDeal.Hash(myCore);
            agreedIn = false;
            MpDeal.Offer(PlayerWork.playerStatus.id, myCore);
            CompareValues();
            Log("offered " + (myTray < 0 ? "party " + myPos : "box " + myTray + "/" + myPos));
        }

        static void OnDecide(BoxWindow w)
        {
            if (step != Step.Box || myHash == null || theirHash == null) return;
            MpDeal.Agree(myHash, theirHash);
        }

        static void OnConfirm(BoxWindow w)
        {
            if (step != Step.Box || myHash == null || theirCore == null || confirmedSent) return;
            // (the host commits for both once both confirmed: whatever could make this side refuse then has to stop the trade now)
            string not = !IsOffered(At(myTray, myPos), myHash) ? "the offered Pokemon is no longer in its place"
                : MpPeerData.Traded(theirCore, out string why) == null ? why
                : WriteJournal(1) ? null : "journal not written";
            if (not != null) { Log("not confirming: " + not); MpDeal.Cancel(); cancelReason = MpDeal.Reason.Cancelled; cancelledIn = true; return; }
            confirmedSent = true;
            MpDeal.Confirm();
        }

        static void OnComplete(BoxWindow w) { }      // (the commit, not the box, ends it)

        static void OnCancelSelect(BoxWindow w)
        {
            if (step != Step.Box || confirmedSent) return;
            if (w != null && w.TradePhase < BoxWindow.NetTradePhase.WaitTrading) w.ToNextPhase(BoxWindow.NetTradePhase.PlayerSelecting);
            ClearPicks();
            MpDeal.Reselect();
        }

        static void OnBoxClosed(BoxWindow w)
        {
            if (step != Step.Box) return;        // (the demo closes it after the commit)
            box = null;
            if (confirmedSent && !cancelledIn) { Log("the box closed while waiting for the commit"); return; }
            if (!cancelledIn) MpDeal.Cancel();
            End(cancelledIn ? "cancelled: " + cancelReason : "cancelled");
        }

        // ------------------------------------------------------------------ every frame

        static void Update(float dt)
        {
            try { Step1(); }
            catch (Exception e) { Log("update: " + e.GetType().Name + " " + e.Message); }
        }

        static void Step1()
        {
            if (saving && !PlayerWork.IsSaveSystemBusy() && Time.realtimeSinceStartup - savingSince > 0.5f)
            {
                saving = false;
                if (PcPlatform.PcSaveWriter.Lost) Tell(NotSaved);        // (the journal stays: the files hold the time before the trade)
                else
                {
                    DeleteJournal(savingFor);
                    Log("saved");
                }
            }
            if (step != Step.Box) return;
            if (cancelledIn)
            {
                // (a cancel the host sent proves it did not commit; Gone - the host's "a member left", or this side's own session
                // ending (MpDeal.Reset) - does not tell this player whether the host committed before the link dropped: the
                // Confirmed journal stays, and CheckJournal asks the host once this player is in the same session again)
                if (confirmedSent && !committedIn)
                {
                    if (cancelReason != MpDeal.Reason.Gone) DeleteJournal(current);
                    else journalChecked = false;
                }
                if (box != null && !box.IsClosed)
                {
                    if (box.TradePhase != BoxWindow.NetTradePhase.CancelOther && box.TradePhase != BoxWindow.NetTradePhase.Error
                        && UnionWork.GetBoxState() != UnionWork.BoxState.CANCEL)
                    {
                        // (the box says so and closes - OnBoxClosed ends it; a menu or status window over it would hold its
                        // update back: closed first, as TradeSelectPokeModel.ReciveCancel does)
                        UnionWork.SetBoxState(UnionWork.BoxState.CANCEL);
                        BoxWindow.CloseOverUIWindows();
                    }
                    return;
                }
                End("cancelled: " + cancelReason);
                return;
            }
            if (committedIn) { Commit(); return; }       // (before the box check: a box closed while waiting for the commit must not block it)
            if (box == null) return;
            var phase = box.TradePhase;
            if (reselectIn)
            {
                reselectIn = false;
                UnionWork.SetBoxState(UnionWork.BoxState.CANCEL_SELECT);     // (the box goes back to picking, with the game's message)
                if (phase >= BoxWindow.NetTradePhase.WaitSend) BoxWindow.CloseOverUIWindows();   // (as ReciveReturnSelectPoke)
                return;
            }
            if (!shown && theirCore != null && myCore != null && phase == BoxWindow.NetTradePhase.WaitSend)
            {
                shown = true;
                var p = new PokemonParam(MpPeerData.Traded(theirCore, out _));
                box.SetOtherPokeParam(p, PlayerWork.cassetVersion);
                box.ToNextPhase();                                            // -> OtherPokeConfirm
                return;
            }
            if (agreedIn && phase == BoxWindow.NetTradePhase.WaitOtherDecide)
            {
                agreedIn = false;
                box.ToNextPhase();                                            // -> LastConfirm (its OK closes by itself after 7 s)
            }
        }

        // ------------------------------------------------------------------ the commit

        static string NotSaved => MpTalkWords.W("The trade is done, but the game could not be saved. Please save the game yourself.");

        static void Commit()
        {
            committedIn = false;
            step = Step.Committed;
            if (!WriteJournal(2)) Log("journal (committed) not written - applying anyway");
            if (!Apply(myTray, myPos, myHash, theirCore, out var mineCopy, out var received, out var evolved, out bool newMons, out bool newEvolved))
            {
                // (OnConfirm checked all of it, and nothing can be moved after that. Should it happen all the same: the other side has
                // its Pokemon, so the record stays and the trade is tried again from the save when the game starts)
                Log("nothing applied: the record stays");
                refusedDeal = deal != null ? deal.Id : 0;
                if (box != null && !box.IsClosed) box.Close(null, UIWindow.WINDOWID_FIELD);
                Tell(MpTalkWords.W("The trade with {0} could not be finished here. It is tried again when the game starts.", MpText.Plain(otherName)));
                End("failed");
                return;
            }
            if (!Save()) Tell(NotSaved);
            step = Step.Demo;
            LastResult = "traded";
            try
            {
                var demo = new Dpr.Demo.Demo_Trade();
                demo.UsePreGetCheck = true;
                demo.IsGetMonsNo = newMons;
                demo.IsGetEvolvedMonsNo = newEvolved;
                demo.MyPokeParam_Copy = mineCopy;
                demo.FriendPokeParam_Copy = received;
                demo.FriendPokeParam = evolved;
                demo.SetParam((int)PlayerWork.playerStatus.id, (int)theirTrainer, MpText.Plain(otherName), false, PlayerWork.msgLangID);
                demo.OnEndDemo = () => End("traded");
                FieldCanvas.PlayDemo(demo, true);
            }
            catch (Exception e)
            {
                Log("demo: " + e.GetType().Name);
                if (box != null && !box.IsClosed) box.Close(null, UIWindow.WINDOWID_FIELD);
                End("traded");
            }
        }

        const uint LinkTradePlace = 30001;

        /// <summary>
        /// Exchanges the Pokemon in this player's data; the scene that follows only shows the results.
        /// <paramref name="tray"/> below 0 is the party. False: nothing was changed.
        /// </summary>
        static bool Apply(int tray, int pos, byte[] givenHash, byte[] receivedCore, out PokemonParam mineCopy, out PokemonParam receivedCopy,
            out UnionTradeManager.BoxPokeData evolved, out bool newMons, out bool newEvolved)
        {
            mineCopy = null;
            receivedCopy = null;
            evolved = default;
            newMons = false;
            newEvolved = false;

            PokemonParam mine = At(tray, pos);
            if (mine == null || mine.IsNull())
                return Refuse("the place is empty");
            if (!IsOffered(mine, givenHash))
                return Refuse("the offered Pokemon is no longer in its place");
            if (receivedCore == null)
                return Refuse("nothing was received");
            PokemonParam received = MpPeerData.Traded(receivedCore, out string why);
            if (received == null)
                return Refuse(why);

            // Nothing has been changed up to here. The scene's copies and all questions about the time before come first:
            // placing the received Pokemon may overwrite the object of the given one.
            if (received.GetMonsNo() == MonsNo.SHEIMI && received.GetFormNo() != 0)
                received.ChangeFormNo(0, null);
            mineCopy = new PokemonParam(mine);
            receivedCopy = new PokemonParam(received);
            bool givenWasMarked = Nuzlocke.NzRun.Active && Nuzlocke.NzMark.IsMarked(mine);
            bool egg = received.IsEgg(EggCheckType.BOTH_EGG);
            newMons = !egg && !ZukanWork.IsGet((uint)received.GetMonsNo());

            received.UpdateOwnerInfo(new OwnerInfo(PlayerWork.playerStatus));
            if (egg)
                SetEggTradePlace(received);
            Put(tray, pos, received);
            Dpr.BallDeco.BallDecoWork.RemoveAttachCapsule(tray, pos);

            // From here on only the Pokemon that really lies in the place counts.
            PokemonParam placed = At(tray, pos);
            if (!egg)
            {
                ZukanWork.SetPoke(placed, DPData.GET_STATUS.GET);
                if (EvolveByTrade(placed, mineCopy, out newEvolved))
                    evolved = new UnionTradeManager.BoxPokeData { pokeParam = placed, isTeam = tray < 0, teamIndex = tray, teamPos = pos };
            }
            Nuzlocke.NzField.OnTrade(placed, givenWasMarked);
            if (tray >= 0)
                Put(tray, pos, placed);     // a box only hands out copies

            CountTrade();
            Log($"gave {mineCopy.GetMonsNo()}, got {receivedCopy.GetMonsNo()}{(egg ? " (Egg)" : "")}"
                + $"{(evolved.pokeParam != null ? $", now {placed.GetMonsNo()}" : "")}, tray {tray}, place {pos}");
            return true;
        }

        /// <summary>
        /// Is this the Pokemon that was offered, unchanged? After the last OK the trade box itself turns a Shaymin of the party back to its
        /// Land Forme (BoxWindow, phase Complete), often before the commit is here: that one is compared as the Sky Forme it was.
        /// </summary>
        static bool IsOffered(PokemonParam pokemon, byte[] offeredHash)
        {
            if (pokemon == null || pokemon.IsNull() || offeredHash == null) return false;
            if (MpProtocol.FixedTimeEquals(MpDeal.Hash(pokemon.GetCoreData()), offeredHash)) return true;
            if (pokemon.GetMonsNo() != MonsNo.SHEIMI || pokemon.GetFormNo() != 0) return false;
            var sky = new PokemonParam(pokemon);
            sky.ChangeFormNo(1, null);
            return MpProtocol.FixedTimeEquals(MpDeal.Hash(sky.GetCoreData()), offeredHash);
        }

        static bool Refuse(string why)
        {
            Log("not traded: " + why);
            return false;
        }

        static void Put(int tray, int pos, PokemonParam pokemon)
        {
            if (tray < 0)
                PlayerWork.playerParty.ReplaceMember((uint)pos, pokemon);
            else
                Dpr.Box.BoxPokemonWork.UpdatePokemon(pokemon, tray, pos);
        }

        static void SetEggTradePlace(PokemonParam egg)
        {
            poketool.poke_memo.poketool_poke_memo.SetPlaceTime(egg, LinkTradePlace, poketool.poke_memo.DataType.DATA_TYPE_FIRST_CONTACT);
        }

        // partner: what was given for it. It makes this a trade, and some species look at who it was.
        static bool EvolveByTrade(PokemonParam pokemon, PokemonParam partner, out bool isNew)
        {
            isNew = false;
            var situation = new EvolveSituation();
            poketool.poketool_evolution_util.SetupEvolveSituation(situation, false, PlayerWork.FieldWeather);
            if (!EvolveDemoTools.CanEvolve(out var next, out var root, PlayerWork.playerParty, pokemon, situation, partner, ItemNo.DUMMY_DATA))
                return false;

            isNew = !ZukanWork.IsGet((uint)next);
            pokemon.Evolve(next, root);
            ZukanWork.SetPoke(pokemon, DPData.GET_STATUS.GET);
            return true;
        }

        static void CountTrade()
        {
            try
            {
                PlayerWork.playReportDataRef.trade++;
            }
            catch (Exception e)
            {
                Log("trade not counted: " + e.Message);
            }
        }

        static PokemonParam At(int tray, int pos)
        {
            if (tray == int.MinValue || pos < 0) return null;
            if (tray < 0) return pos < PlayerWork.playerParty.GetMemberCount() ? PlayerWork.playerParty.GetMemberPointer((uint)pos) : null;
            var p = Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
            return p != null && p.GetMonsNo() != MonsNo.NULL ? p : null;
        }

        /// <summary>Asks for the trade's save. False when it could not be requested (the journal then stays until a save is written).</summary>
        static bool Save()
        {
            try
            {
                if (PlayerWork.IsSaveSystemBusy()) Log("a save is running: the trade's save follows it");
                PlayerWork.SaveAsync(true, true);
                saving = true; savingSince = Time.realtimeSinceStartup; savingFor = current;
                return true;
            }
            catch (Exception e) { Log("save: " + e.GetType().Name); return false; }
        }

        static void End(string result)
        {
            if (step == Step.None) return;
            Log("ended: " + result);
            if (step >= Step.Committed) MpDeal.Done();
            else if (MpDeal.Current == deal) MpDeal.Cancel();
            step = Step.None;
            deal = null;
            box = null;
            ClearPicks();
            cancelledIn = false;
            LastResult = result;
            PlayerWork.isPlayerInputActive = true;
            if (result.StartsWith("cancelled: ") && cancelReason != MpDeal.Reason.Cancelled)
                MpTalk.Tell(MpDeal.ReasonText(cancelReason, MpText.Plain(otherName)));
        }

        // ------------------------------------------------------------------ journal

        static bool journalChecked, journalTold;
        static float journalAgain;                         // not before this time
        static MpTradeJournal current, savingFor;          // the record of the trade in hand; the one the running save belongs to
        static uint journalAskedId;
        static uint refusedDeal;                           // its record waits for the next start of the game

        static string JournalPath => Path.Combine(PcPlatform.PcPaths.Multiplayer, "trade.journal");

        static bool WriteJournal(byte state)
        {
            try
            {
                var key = MpSession.Current?.SessionKey;
                if (key == null || key.Length != 32 || deal == null) return false;
                var j = new MpTradeJournal
                {
                    State = state, Deal = deal.Id, Session = key, Trainer = PlayerWork.playerStatus.id, Name = PlayerWork.userName ?? "",
                    Tray = myTray < 0 ? -1 : myTray, Pos = myPos, MyHash = myHash, TheirTrainer = theirTrainer, Other = otherName ?? "", TheirCore = theirCore,
                };
                using var _ = PcPlatform.PcClosing.Writing();
                j.Write(JournalPath);
                current = j;
                return true;
            }
            catch (Exception e) { Log("journal: " + e.GetType().Name); return false; }
        }

        // closed: a record could not be opened now
        static List<MpTradeJournal> ReadJournals(out bool closed)
        {
            try
            {
                var all = MpTradeJournal.Read(JournalPath, MpDeal.CoreBytes, out var unused);
                if (unused.Damaged != null)
                {
                    Log("journal unreadable: kept as " + Path.GetFileName(unused.Damaged));
                    Tell(MpTalkWords.W("The record of a trade that did not finish cannot be read, so it is not known whether the trade was done. It is kept in saves/Multiplayer as {0}.",
                        Path.GetFileName(unused.Damaged)));
                }
                if (unused.Newer && !journalTold)
                {
                    journalTold = true;
                    Log("journal of a newer Lustre: left alone");
                    Tell(MpTalkWords.W("A trade did not finish in a newer version of Lustre. Please update Lustre to finish it. Nothing was changed."));
                }
                closed = unused.Closed;
                return all;
            }
            catch (Exception e) { Log("journal read: " + e.GetType().Name); closed = true; return new List<MpTradeJournal>(); }
        }

        // The record that is looked for may be the one that could not be opened (a virus scanner has it): once more in a while. Meanwhile the player
        // plays on, and a Pokemon that is moved or trained can no longer be handed over.
        static void AskAgain()
        {
            if (journalAgain == 0) Log("a record of a trade cannot be opened now: asked again every 5 seconds");
            journalChecked = false;
            journalAgain = Time.realtimeSinceStartup + 5;
        }

        static void DeleteJournal(MpTradeJournal j)
        {
            try { j?.Delete(JournalPath); } catch (Exception e) { Log("journal delete: " + e.GetType().Name); }
        }

        static bool OwnSave(MpTradeJournal j) => j.Trainer == PlayerWork.playerStatus.id && j.Name == (PlayerWork.userName ?? "");

        /// <summary>FieldManager, the field idle: a journal left by a trade that did not finish is settled (once per game run, and
        /// again when a session starts).</summary>
        public static void CheckJournal()
        {
            if (journalChecked || step != Step.None || saving || Time.realtimeSinceStartup < journalAgain) return;   // (saving: that trade's record is still there)
            journalChecked = true;
            SmartPoint.AssetAssistant.Sequencer.update -= Update;            // (no session yet: the save's end is still watched)
            SmartPoint.AssetAssistant.Sequencer.update += Update;
            var j = ReadJournals(out bool closed).Find(x => OwnSave(x) && (refusedDeal == 0 || x.Deal != refusedDeal));   // (another save's are left alone)
            if (j == null) { if (closed) AskAgain(); return; }
            if (j.State == 2) { Settle(j, "committed before the game stopped"); return; }
            var key = MpSession.Current?.SessionKey;
            // (a session that is still joining has no key yet: the journal waits, it is not another session's)
            if (MpSession.Current != null && key == null) { journalChecked = false; return; }
            if (key != null && MpProtocol.FixedTimeEquals(key, j.Session))
            {
                // (a client asks only once it has joined: before that the host cannot be reached and a lost Ask is never repeated)
                var cur = MpSession.Current;
                if (!cur.IsHost && cur.State != MpSession.Phase.Joined) { journalChecked = false; return; }
                journalAskedId = j.Deal;                    // (set first: the host's own Ask is answered inside the call)
                if (!MpDeal.Ask(j.Deal)) { journalAskedId = 0; journalChecked = false; return; }      // (not sent: asked again next frame)
                Log("asking the host about deal " + j.Deal);
                return;
            }
            if (MpSession.Current != null)
            {
                Log("journal of another session: dropped (this player keeps their Pokemon)");
                DeleteJournal(j);
            }
            else journalChecked = false;                                          // (asked again when a session starts)
        }

        static void OnOutcome(uint id, bool yes)
        {
            if (id == 0 || id != journalAskedId) return;
            journalAskedId = 0;
            var j = ReadJournals(out bool closed).Find(x => x.Deal == id && OwnSave(x));
            if (j == null) { if (closed) AskAgain(); return; }
            if (yes) Settle(j, "the host says it was committed");
            else { Log("deal " + id + " was not committed: journal dropped"); DeleteJournal(j); }
        }

        static void Settle(MpTradeJournal j, string why)
        {
            otherName = j.Other; theirTrainer = j.TheirTrainer; current = j;
            if (Apply(j.Tray, j.Pos, j.MyHash, j.TheirCore, out _, out _, out _, out _, out _))
            {
                Log("journaled trade applied (" + why + ")");
                if (Save()) Tell(MpTalkWords.W("The trade with {0} was finished.", MpText.Plain(j.Other)));
                else Tell(MpTalkWords.W("The trade with {0} was finished, but the game could not be saved. Please save the game yourself.", MpText.Plain(j.Other)));
            }
            else
            {
                Log("journaled trade already in place or not applicable (" + why + "): dropped");
                DeleteJournal(j);
            }
        }

        static void Tell(string s) => MpTalk.Tell(s);

        /// <summary>(MpSession) A session started: a Confirmed journal can be asked about.</summary>
        internal static void SessionStarted() { if (step == Step.None) journalChecked = false; }

        // ------------------------------------------------------------------ PcTest

        public static string Describe()
        {
            return "step " + step + (box != null ? " box " + box.TradePhase : "") + (myCore != null ? " picked" : "") + (theirCore != null ? " offered" : "")
                + (confirmedSent ? " confirmed" : "") + " last " + LastResult + (File.Exists(JournalPath) ? " journal" : "");
        }
    }
}
#endif
