#if !SWITCH
// National Dex: the Bag items that change a party member's form and that the game's own Bag does not know - fusing and
// separating (the data: Fusion). The game's texts are used (ss_bag: its fusion lines are in every language,
// unused); the picture is the form change effect the game plays for Giratina, then the Pokemon's cry and "... transformed!".
using System;
using System.Collections;
using System.Collections.Generic;
using Dpr.Item;
using Dpr.Message;
using Dpr.UI;
using Pml;
using Pml.Item;
using Pml.PokePara;
using UnityEngine;

namespace NatDex
{
    public static class FormItems
    {
        const UIMsgWindowController.MessageFileType BagText = UIMsgWindowController.MessageFileType.Bag;

        public static bool Active => global::ZukanFormEx.Active;

        static bool Handles(int item) => Active && (TeraShards.TypeOf(item) >= 0 || Fusion.IsFuseItem(item) || Fusion.IsSplitItem(item) || FormChanges.IsBagItem(item));

        /// <summary>(UIBag.ShowItemContextMenu) What using this item in the field does: these ask for a party member, as the
        /// Gracidea does.</summary>
        public static ItemData.FieldFunctionType FieldFunction(ItemInfo item)
        {
            return Handles(item.Id) ? ItemData.FieldFunctionType.ITEMUSE_FLD_FORM_CHANGE : item.GetFieldFunctionType();
        }

        /// <summary>(UIBag.OnPokemonPartyClickedToUseItem) Uses the item on this party member; false = not one of these.</summary>
        public static bool Use(UIBag bag, PokemonPartyItem row, int index)
        {
            var item = bag.bagItemPanel.SelectedItemButton.GetInfo();
            if (!Handles(item.Id)) return false;
            var pp = row.param.pokemonParam;
            if (bag.onlyViewPokemonParam != null || (int)PlayerWork.playerParty.GetMemberIndex(pp) != index) NoEffect(bag);
            else if (TeraShards.TypeOf(item.Id) >= 0) ChangeTeraType(bag, row, item.Id);
            else if (Fusion.IsFuseItem(item.Id)) StartFusion(bag, row, index, item.Id);
            else if (Fusion.IsSplitItem(item.Id)) StartSeparation(bag, row, index, item.Id);
            else if (FormChanges.IsZygardeCube(item.Id)) ZygardeMenu(bag, row);
            else ChangeForm(bag, row, FormChanges.ByItem(pp, item.Id), item.Id);
            return true;
        }

        // ---------------------------------------------------------------- fusing

        // The order of the refusals is Shield's: Egg, wrong Pokemon, fainted, nobody to fuse with.
        static void StartFusion(UIBag bag, PokemonPartyItem row, int index, int item)
        {
            var host = row.param.pokemonParam;
            if (host.IsEgg(EggCheckType.BOTH_EGG)) Say(bag, "SS_bag_144", bag.EndSelectPokemonParty);
            else if (!Fusion.CanStart(host, item) || Fusion.Look(Fusion.SlotOf(item)) != Fusion.State.Empty) NoEffect(bag);
            else if (host.IsHpZero()) Say(bag, "SS_bag_130", bag.EndSelectPokemonParty);
            else if (PlayerWork.playerParty.GetMemberCount() < 2) NoEffect(bag);
            else
            {
                bag.msgWindowController.OpenMsgWindow(BagText, "SS_bag_147", false, false, null, null);
                bag.StartSelectPokemonParty((other, at) => ChoosePartner(bag, row, index, item, other, at));
            }
        }

        static void ChoosePartner(UIBag bag, PokemonPartyItem row, int index, int item, PokemonPartyItem other, int at)
        {
            var partner = other.param.pokemonParam;
            if (partner.IsEgg(EggCheckType.BOTH_EGG)) { Say(bag, "SS_bag_144", bag.EndSelectPokemonParty); return; }
            var rule = at == index ? null : Fusion.RuleFor(item, (int)partner.GetMonsNo());
            if (rule == null) { Say(bag, "SS_bag_143", bag.EndSelectPokemonParty); return; }
            if (partner.IsHpZero()) { Say(bag, "SS_bag_142", bag.EndSelectPokemonParty); return; }
            bag.msgWindowController.CloseMsgWindow();
            if (!Fusion.Fuse(index, at, rule.Value, out var host)) { NoEffect(bag); return; }
            Scene(bag, row, host, () => other.SetEnable(false), () =>
            {
                Name(host);
                Say(bag, "SS_bag_146", () => { if (rule.Value.Move != 0) Learn(bag, host, (WazaNo)rule.Value.Move); });
            });
        }

        // ---------------------------------------------------------------- separating

        static void StartSeparation(UIBag bag, PokemonPartyItem row, int index, int item)
        {
            var host = row.param.pokemonParam;
            var rule = host.IsEgg(EggCheckType.BOTH_EGG) ? null : Fusion.Of(host);
            if (rule == null || rule.Value.Split != item) { NoEffect(bag); return; }
            if (PlayerWork.playerParty.IsFull()) { Say(bag, "SS_bag_145", bag.EndSelectPokemonParty); return; }
            bag.msgWindowController.CloseMsgWindow();
            if (!Fusion.Separate(index, rule.Value, out host, out var forgotten, out bool confusion, out _))
            {
                bag.msgWindowController.OpenRawMsgWindow(PcPlatform.PcStartMenuWords.W("This Pokémon can’t be separated. The save’s record of its partner is missing or damaged. Nothing was changed."),
                    true, null, bag.EndSelectPokemonParty);
                return;
            }
            Scene(bag, row, host, null, () =>
            {
                Name(host);
                Say(bag, "SS_bag_146", () => TellForgotten(bag, host, forgotten, 0, confusion));
            });
        }

        static void TellForgotten(UIBag bag, PokemonParam pp, List<WazaNo> moves, int i, bool confusion, Action after = null)
        {
            if (i < moves.Count)
            {
                Name(pp);
                MessageWordSetHelper.SetWazaNameWord(1, moves[i]);
                Say(bag, "SS_bag_149", () => TellForgotten(bag, pp, moves, i + 1, confusion, after));
            }
            else if (confusion)
            {
                Name(pp);
                MessageWordSetHelper.SetWazaNameWord(1, (WazaNo)93);
                Say(bag, "SS_bag_039", after);
            }
            else after?.Invoke();
        }

        // ---------------------------------------------------------------- one Pokemon's form

        static void ChangeForm(UIBag bag, PokemonPartyItem row, int form, int item)
        {
            var pp = row.param.pokemonParam;
            if (form < 0 || pp.IsEgg(EggCheckType.BOTH_EGG)) { NoEffect(bag); return; }
            bag.msgWindowController.CloseMsgWindow();
            int ability = (int)pp.GetTokuseiNo();
            pp.ChangeFormNo((ushort)form, null);
            if (FormChanges.IsUsedUp(item)) ItemWork.SubItem(item, 1);
            var (gone, offered) = FormChanges.Moves((int)pp.GetMonsNo(), form);
            var forgotten = new List<WazaNo>();
            bool confusion = false;
            if (gone != 0) Fusion.Forget(pp, (WazaNo)gone, forgotten, ref confusion);
            Fusion.Changed(pp);
            Scene(bag, row, pp, null, () =>
            {
                Name(pp);
                if (item == ZygardeAbility)
                {
                    MessageWordSetHelper.SetTokuseiWord(1, (TokuseiNo)pp.GetTokuseiNo());
                    Say(bag, "SS_bag_152", null);
                    return;
                }
                Say(bag, "SS_bag_146", () => TellForgotten(bag, pp, forgotten, 0, confusion, () => { if (offered != 0) Learn(bag, pp, (WazaNo)offered); }));
            });
        }

        // ---------------------------------------------------------------- Tera Shards

        static void ChangeTeraType(UIBag bag, PokemonPartyItem row, int item)
        {
            var pp = row.param.pokemonParam;
            if (pp.IsEgg(EggCheckType.BOTH_EGG)) { Say(bag, "SS_bag_144", bag.EndSelectPokemonParty); return; }
            void Tell(string text, Action after) => bag.msgWindowController.OpenRawMsgWindow(text, true, null, after);
            if (TeraShards.Refusal(pp, item) is { } no) { Tell(no, bag.EndSelectPokemonParty); return; }
            bag.msgWindowController.OpenRawMsgWindow(TeraShards.Question(pp, item), true, () =>
            {
                if (bag == null) return;
                Dpr.MsgWindow.MsgWindowManager.OpenYesNoMenu(choice =>
                {
                    if (bag == null) return;
                    bag.msgWindowController.CloseMsgWindow();
                    if (choice != 0) { bag.EndSelectPokemonParty(); return; }
                    if (!TeraShards.Change(pp, item)) { NoEffect(bag); return; }
                    Scene(bag, row, pp, null, () => Tell(TeraShards.Changed(pp), null));
                }, ContextMenuWindow.CursorType.Arrow, true, true, null, AK.EVENTS.UI_COMMON_DECIDE);
            }, null);
        }

        // The Zygarde Cube changes the form or the Ability; Shield asks which.
        const int ZygardeAbility = -1;

        static void ZygardeMenu(UIBag bag, PokemonPartyItem row)
        {
            var pp = row.param.pokemonParam;
            int form = FormChanges.ByItem(pp, 847), ability = FormChanges.ZygardeOtherAbility(pp);
            if (pp.IsEgg(EggCheckType.BOTH_EGG) || form < 0 && ability < 0) { NoEffect(bag); return; }
            var rows = new List<ContextMenuItem.Param>();
            if (form >= 0) rows.Add(new ContextMenuItem.Param { menuId = ContextMenuID.BAG_ROTOM_FORMCHANGE_1, text = PcPlatform.PcStartMenuWords.W("Change form") });
            if (ability >= 0) rows.Add(new ContextMenuItem.Param { menuId = ContextMenuID.BAG_ROTOM_FORMCHANGE_2, text = PcPlatform.PcStartMenuWords.W("Change Ability") });
            rows.Add(new ContextMenuItem.Param { menuId = ContextMenuID.BAG_ROTOM_FORMCHANGE_CANCEL });
            bag.msgWindowController.CloseMsgWindow();
            var menu = UIManager.Instance.CreateUIWindow<ContextMenuWindow>(UIWindowID.CONTEXTMENU);
            menu.onClicked = picked =>
            {
                if (picked == null || picked.param.menuId == ContextMenuID.BAG_ROTOM_FORMCHANGE_CANCEL) bag.EndSelectPokemonParty();
                else if (picked.param.menuId == ContextMenuID.BAG_ROTOM_FORMCHANGE_1) ChangeForm(bag, row, form, 847);
                else ChangeForm(bag, row, ability, ZygardeAbility);
                return true;
            };
            menu.Open(new ContextMenuWindow.Param { itemParams = rows.ToArray(), pivot = new Vector2(0.5f, 0.5f), position = new Vector3(1040f, 360f, 0f), minItemWidth = 122f });
        }

        // ---------------------------------------------------------------- the move a fusion brings

        const int MoveSlots = 4;

        /// <summary>A form change brings a move: learns it, or lets the player choose which one to forget for it.</summary>
        static void Learn(UIBag bag, PokemonParam pp, WazaNo move)
        {
            if (pp == null || move == WazaNo.NULL)
                return;
            switch (pp.AddWazaIfEmptyExist(move))
            {
                case WazaLearningResult.SUCCEEDED:
                    TellMove(bag, "SS_bag_039", pp, move);
                    break;
                case WazaLearningResult.FAILED_FULL:
                    OfferToForget(bag, pp, move);
                    break;
            }
        }

        static void OfferToForget(UIBag bag, PokemonParam pp, WazaNo move)
        {
            void NotLearned() => TellMove(bag, "SS_bag_042", pp, move);

            AskMove(bag, "SS_bag_040", pp, move, yes =>
            {
                if (!yes)
                {
                    NotLearned();
                    return;
                }
                bag.ShowWazaOboeWindow(pp, move, (learned, forgotten) =>
                {
                    if (learned == WazaNo.NULL || !Exchange(pp, forgotten, move))
                        NotLearned();
                    else
                        TellMove(bag, "SS_bag_041", pp, forgotten, move);
                });
            });
        }

        static bool Exchange(PokemonParam pp, WazaNo old, WazaNo move)
        {
            var place = pp.GetWazaIndex(old);
            if (old == WazaNo.NULL || place >= MoveSlots)
                return false;
            pp.SetWaza(place, move);
            return true;
        }

        static void MoveWords(PokemonParam pp, WazaNo first, WazaNo second)
        {
            Name(pp);
            MessageWordSetHelper.SetWazaNameWord(1, first);
            if (second != WazaNo.NULL)
                MessageWordSetHelper.SetWazaNameWord(2, second);
        }

        // A last message about a move; the bag goes on after it.
        static void TellMove(UIBag bag, string label, PokemonParam pp, WazaNo first, WazaNo second = WazaNo.NULL)
        {
            if (bag == null)
                return;
            MoveWords(pp, first, second);
            Say(bag, label, null);
        }

        // A question about a move. The menu comes when the text is complete, and the text stays until the answer.
        static void AskMove(UIBag bag, string label, PokemonParam pp, WazaNo move, Action<bool> answer)
        {
            if (bag == null)
                return;
            MoveWords(pp, move, move);
            bag.msgWindowController.OpenMsgWindow(BagText, label, true, false, () =>
            {
                if (bag == null)
                    return;
                Dpr.MsgWindow.MsgWindowManager.OpenYesNoMenu(choice =>
                {
                    if (bag != null)
                        answer(choice == 0);
                }, ContextMenuWindow.CursorType.Arrow, true, true, null, AK.EVENTS.UI_COMMON_DECIDE);
            }, null);
        }

        // ---------------------------------------------------------------- the change, shown

        // The data has changed already; the row's icon follows during the effect, then the cry, the party's new rows and `done`.
        static void Scene(UIBag bag, PokemonPartyItem row, PokemonParam pp, Action atChange, Action done)
        {
            bag.isWaitUpdate = true;
            Play(row, bag.effectRoot, pp, atChange, () =>
            {
                bag.isWaitUpdate = false;
                bag.CreatePokemonPartyParam((int)PlayerWork.playerParty.GetMemberIndex(pp));
                bag.pokemonParty.Setup(bag.pokemonPartyParam);
                bag.EndSelectPokemonParty();
                SmartPoint.AssetAssistant.Sequencer.Start(Unselect(bag));
                bag.bagItemPanel.ReloadItemList(false, 0);
                done();
            });
        }

        const int FormChangeLight = 9;      // place of the light in the menu effects
        const float ShowLimit = 10f;        // seconds; the bag waits for the end, which must come even if a sound or a load never reports back

        /// <summary>
        /// Shows a form change that has already happened in a row of the party list: light and sound, the new icon in the
        /// middle of them, then the cry, then <paramref name="done"/>, at the latest after ShowLimit. When the row goes away, the rest is dropped.
        /// </summary>
        static void Play(PokemonPartyItem row, RectTransform root, PokemonParam pp, Action atChange, Action done)
        {
            if (!IsGone(row))
                row._coroutine = SmartPoint.AssetAssistant.Sequencer.Start(ShowFormChange(row, root, pp, atChange, done));
        }

        static bool IsGone(PokemonPartyItem row) => row == null || row._isDestroy;

        static IEnumerator ShowFormChange(PokemonPartyItem row, RectTransform root, PokemonParam pp, Action atChange, Action done)
        {
            float end = Time.unscaledTime + ShowLimit;
            bool Late() => Time.unscaledTime >= end;

            Effect.EffectData light = null;
            bool loading = true;
            try
            {
                var effects = Effect.EffectManager.Instance;
                effects.Load(new[] { effects.dbEffects.MenuEffetData[FormChangeLight] }, (data, _) =>
                {
                    light = data;
                    loading = false;
                });
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                loading = false;
            }
            while (loading && !Late() && !IsGone(row))
                yield return null;
            if (IsGone(row))
                yield break;

            bool lightOn = false;
            bool soundOn = false;
            Action putOut = null;
            if (light == null)
                Debug.LogWarning("[FormItems] form change without its light: it could not be loaded");
            if (!Late())
            {
                try
                {
                    if (light != null)
                    {
                        lightOn = true;
                        putOut = ShineOn(row, root, light, () => lightOn = false);
                    }
                    soundOn = true;
                    Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_FORM_CHANGE_GIR, delegate { soundOn = false; });
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    soundOn = false;
                    lightOn = lightOn && putOut != null;
                }
            }

            bool changed = false;
            for (float time = 0f; !changed || lightOn || soundOn; time += Time.deltaTime)
            {
                if (!changed && (Late() || time >= row._formChangeLoadIconTiming))
                {
                    changed = true;
                    row._pokemonIcon.Load(pp, -1, -1);
                    atChange?.Invoke();
                }
                if (Late())
                    break;
                yield return null;
                if (IsGone(row))
                    yield break;
            }
            if (lightOn)
                putOut?.Invoke();

            bool crying = !Late();
            if (crying)
                Cry(row, pp, () => crying = false);
            while (crying && !Late())
            {
                yield return null;
                if (IsGone(row))
                    yield break;
            }

            if (Late())
                Debug.LogWarning("[FormItems] the form change did not end by itself");
            row._coroutine = null;
            done?.Invoke();
        }

        // Plays the light over the row's icon; the answer puts it out early. It is a pooled object: whatever happens, it must not stay
        // below root.
        static Action ShineOn(PokemonPartyItem row, RectTransform root, Effect.EffectData light, Action ended)
        {
            bool on = true;
            Action takeOut = null;
            void Finish()
            {
                if (!on)
                    return;
                on = false;
                takeOut?.Invoke();
                if (!IsGone(row))
                    row._effectInstance = null;
                ended();
            }

            var instance = Effect.EffectManager.Instance.Play(light, row._pokemonIcon.transform.position, Quaternion.identity, null,
                delegate { Finish(); });
            if (instance == null)
            {
                Finish();
                return null;
            }
            if (!on)
                return null;

            row._effectInstance = instance;
            if (root != null)
            {
                instance.SetTransformParent(root, true);
                takeOut = () =>
                {
                    if (instance != null)
                        instance.RestoreTransformParent();
                };
            }

            // The row stops its own coroutine when it goes away, so a second one looks after the light.
            IEnumerator Watch()
            {
                while (on && !IsGone(row))
                    yield return null;
                Finish();
            }
            SmartPoint.AssetAssistant.Sequencer.Start(Watch());

            return () =>
            {
                if (on && instance != null)
                    instance.Stop(0f, true);
                Finish();
            };
        }

        static void Cry(PokemonPartyItem row, PokemonParam pp, Action ended)
        {
            // Without a cry the row would never report its end.
            var voice = UIManager.Instance.GetPokemonVoiceData(pp.GetMonsNo(), pp.GetFormNo(), pp.GetSex(), pp.GetRareType(), false);
            if (voice == null || string.IsNullOrEmpty(voice.WwiseEvent))
                ended();
            else
                row.PlayVoice(pp, ended);
        }

        // The new rows come up with one selected; its animation takes the change back only from the next frame on.
        static IEnumerator Unselect(UIBag bag)
        {
            yield return null;
            yield return null;
            if (bag != null && !bag.isWaitPokemonParty) bag.pokemonParty.ResetSelectIndex();
        }

        /// <summary>(PokemonPartyItem.FormChange, which knows Rotom, Shaymin and Giratina) A held item changed the form: the change
        /// shown for Dialga, Palkia and Ogerpon as for Giratina; for Arceus, Genesect and Silvally, which change with no scene in the
        /// source games, only the icon. False = the game's own way.</summary>
        public static bool HeldChange(PokemonPartyItem row, ushort form, RectTransform root, Action<PokemonParam> onChangeIcon,
            Action<PokemonParam> onComplete, out bool playing)
        {
            playing = false;
            var pp = row.param.pokemonParam;
            int species = (int)pp.GetMonsNo();
            if (!Active || !(species is 483 or 484 or 493 or 649 or 773 or 1017)) return false;
            pp.ChangeFormNo(form, null);
            Fusion.Changed(pp);
            if (species is 493 or 649 or 773) { row.Setup(row.param); return true; }
            playing = !row._isDestroy;
            if (playing) Play(row, root, pp, () => onChangeIcon?.Invoke(pp), () => onComplete?.Invoke(pp));
            return true;
        }

        static void Name(PokemonParam pp) => MessageWordSetHelper.SetPokemonNickNameWord(0, pp, true);

        static void Say(UIBag bag, string label, Action after) => bag.msgWindowController.OpenMsgWindow(BagText, label, true, false, null, after);

        static void NoEffect(UIBag bag) => Say(bag, "SS_bag_115", bag.EndSelectPokemonParty);
    }
}
#endif
