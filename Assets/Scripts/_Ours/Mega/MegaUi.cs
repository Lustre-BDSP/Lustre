#if !SWITCH
// Mega Evolution, Ultra Burst, Z-Moves and Terastallization in the battle's move list (Luminescent mode): what the Pokemon may do, which of
// it is chosen, and the request that goes with the move. Our own (2026-12-12; the bar and more than one option 2026-12-25).
// BDSP has no Dynamax button to reuse, so a bar of our own stands above the topmost move (GimmickBar): the sign of R, the name of what is
// chosen, a symbol for each option. R goes to the next option, after the last one to none; so does a click or a tap on the bar, and one on a
// symbol takes that option or gives it up. Choosing a move writes the request into the FIGHT action (GimmickChoice.Write, read by
// MegaBattle and UltraZMove on the host). Offered is only what the host would accept now: MegaBattle.CanMega and its trainer's Key Stone,
// UltraZMove.Available, TeraCommands.Eligible, and in doubles nothing the player's other Pokemon asked for this turn.
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Battle.View;
using Dpr.Battle.View.UI;
using PcPlatform;
using UnityEngine;

namespace Mega
{
    public static class MegaUi
    {
        const int BUTTON_R = 128;      // the game's input mask of R (GameController)
        const uint SE_TOGGLE = 1570109472u;     // the move list's own description-toggle sound

        static MainModule s_main;
        static BUIWazaList s_list;
        static GimmickBar s_bar;
        static readonly List<Gimmick> s_offered = new List<Gimmick>();
        static Gimmick s_choice;
        static bool s_open, s_force, s_possible = true, s_hover;
        static int s_hovered = -1, s_move = -1;
        // (doubles: the battler that asked for a transformation this turn, and the one for a Z-Move; the host takes one of each)
        static int s_burstPoke = -1, s_zPoke = -1, s_lastIndex = int.MaxValue;

        /// <summary>BattleViewSystem.CMD_UI_SelectWaza_Start (entry): the battle whose move list opens.</summary>
        public static void OnSelectStart(MainModule main) { s_main = main; SelectStarts++; }

        /// <summary>For tests: how many times move selection has begun, and whether the move list is open now.</summary>
        public static int SelectStarts { get; private set; }
        public static bool ListOpen => s_open && s_list != null && s_list.IsFocus;

        /// <summary>BUIWazaList.Initialize (exit).</summary>
        public static void OnInitialize(BUIWazaList list, BTL_POKEPARAM bpp, byte pokeIndex)
        {
            if (pokeIndex <= s_lastIndex)       // a new round of choices (next turn, or back to the first Pokémon)
                s_burstPoke = s_zPoke = -1;
            s_lastIndex = pokeIndex;
            s_list = list;
            s_open = true;
            s_choice = Gimmick.None;
            s_hover = false;
            s_hovered = s_move = -1;
            s_offered.Clear();
            bool local = NatDex.TeraCommands.Local(s_main, bpp);
            if (local || MegaOptions.On && s_main != null && bpp != null)
            {
                var pokecon = s_main.m_battleEnvForClient?.m_pokecon;
                bool Free(int by) => by < 0 || by == bpp.GetID();
                bool tera = local && NatDex.TeraCommands.Eligible(s_main, pokecon, bpp) && Free(s_burstPoke);
                bool z = UltraZMove.Available(s_main, bpp) && Free(s_zPoke);
                MegaTable.Row rule = default;
                // (the battle server's own Key Stone / Z-Power Ring rule for this player, so an option is there only when it would be
                // accepted)
                bool turns = MegaOptions.On && MegaBattle.Eligible(bpp, out rule) && MegaBattle.CanMega(pokecon, bpp)
                    && MegaBattle.TrainerMay(s_main, s_main.GetPlayerClientID(), in rule) && Free(s_burstPoke);
                bool mixed = MegaOptions.MultiGimmick;
                if (!mixed && (s_burstPoke >= 0 && s_burstPoke != bpp.GetID() || s_zPoke >= 0 && s_zPoke != bpp.GetID()))
                    tera = z = turns = false;           // (one for the player's side a turn, as it was)
                GimmickChoice.Offer(s_offered, mixed, turns ? rule.kind == MegaTable.Kind.Ultra ? Gimmick.Ultra : Gimmick.Mega : Gimmick.None, z, tera);
                Prewarm(bpp, in rule);
            }
            Open(bpp);
        }

        // The files of what is offered, parsed on worker threads while the player chooses (PcPrewarm), so that a scene's first frame only
        // makes the Unity objects and the list opens no later.
        static void Prewarm(BTL_POKEPARAM bpp, in MegaTable.Row rule)
        {
            // The battle's arena probe (SV effect models, the Tera crystal and orb), taken while the player chooses: once per
            // battle and arena light, a few faces a frame from the next frame (PcSceneProbe), so no move or Tera activation waits.
            var view = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<BattleViewCore>.Instance?.ViewSystem;
            if (view == null)
                return;
            var near = view.GetPokeModel(BtlvPos.BTL_VPOS_NEAR_1);
            var far = view.GetPokeModel(BtlvPos.BTL_VPOS_FAR_1);
            PcMegaSequence.PrewarmArenaProbe(near != null ? near.gameObject : null, far != null ? far.gameObject : null);
            var mode = s_offered.Count == 0 ? MegaOptions.Anim.Off : MegaOptions.Presentation(s_main);
            bool trainer = false;
            foreach (var option in s_offered)
            {
                if (mode != MegaOptions.Anim.Off && option != Gimmick.Ultra && !trainer)
                {
                    PcMegaSequence.PrewarmTrainer(view.GetTrainerModel(BtlvPos.BTL_VPOS_NEAR_1)?.gameObject);
                    trainer = true;
                }
                if (option == Gimmick.Tera)
                    NatDex.TeraCommands.Prewarm(s_main, view, bpp);
                else if (option == Gimmick.Z && mode == MegaOptions.Anim.Full)
                    PcMegaSequence.PrewarmZGesture(UltraZMove.GestureType(bpp.GetItem()), PlayerWork.playerSex ? 0 : 1);
                else if (option == Gimmick.Mega && mode != MegaOptions.Anim.Off)
                {
                    // Start the exact model and animation variants alongside the scene banks.
                    // In doubles the active move list need not belong to the first near slot.
                    // m190 rechecks the actual form at activation and shares the same prefetch key.
                    if (bpp.GetSrcData() is { } source)
                        PcBattleModel.Prefetch(rule.species, rule.toForm, source.IsRare(), source.GetSex() == global::Pml.Sex.FEMALE);
                    PcMegaSequence.PrewarmMega(rule.species, mode == MegaOptions.Anim.Full);
                }
            }
        }

        /// <summary>BUIWazaList.OnUpdate (entry).</summary>
        public static void OnUpdate(BUIWazaList list)
        {
            if (list != s_list || s_offered.Count == 0 || !list.IsFocus)
                return;
            // A click or a tap comes through the menus' own way (PcMouseUi), before it becomes the A that would choose a move: one step
            // for each press, whether it is the mouse or a finger.
            PcMouseHover.SetClickHandler(list, s_click);
            if (BtlvInput.GetPush(BUTTON_R))
                Choose(GimmickChoice.Next(s_offered, s_choice));

            bool hover = s_hover;
            int hovered = s_hovered;
            if (PcTouchControls.PointerActive)
            {
                hover = false;                          // (a finger does not stay over a thing)
                hovered = -1;
            }
            else if (PcMouseHover.HoverDue && s_bar != null)
            {
                hover = s_bar.Over(PcMouseHover.Pointer);
                hovered = hover ? s_bar.SymbolAt(PcMouseHover.Pointer) : -1;
            }
            if (hover == s_hover && hovered == s_hovered && list.CurrentIndex == s_move)
                return;
            s_hover = hover;
            s_hovered = hovered;
            Refresh();
        }

        static readonly System.Func<Vector2, bool> s_click = Click;

        static bool Click(Vector2 point)
        {
            var list = s_list;
            if (!s_open || list == null || !list.IsFocus || list.IsValid || s_offered.Count == 0 || s_bar == null || !s_bar.Over(point))
                return false;
            int symbol = s_bar.SymbolAt(point);
            Choose(symbol >= 0 ? GimmickChoice.Pick(s_offered, s_choice, symbol) : GimmickChoice.Next(s_offered, s_choice));
            return true;
        }

        static void Choose(Gimmick choice)
        {
            s_choice = choice;
            var core = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<BattleViewCore>.Instance;
            core?.UISystem?.PlaySe(SE_TOGGLE);
            PcTest.Probe("gimmick_choice");
            Refresh();
        }

        /// <summary>BattleViewSystem.CMD_UI_SelectWaza_Wait returned true (the list is done, chosen or cancelled), before BTL_CLIENT copies
        /// the action: the request of a chosen move, all of its bits written every time.</summary>
        public static void OnListDone()
        {
            var list = s_list;
            if (list == null)
                return;
            var dest = list._destActionParam;
            var bpp = list._btlPokeParam;
            if (MegaBattle.Trace)
                UnityEngine.Debug.Log("[Mega] trace submit: action " + (dest != null ? (int)BTL_ACTION.GetAction(dest.value) : -1) + " offered " + string.Join("+", s_offered)
                    + " chosen " + s_choice + " force " + s_force + " mega " + MegaOptions.On + " dest " + (dest != null));
            if (dest == null || BTL_ACTION.GetAction(dest.value) != BtlAction.BTL_ACTION_FIGHT)
                return;
            var choice = s_offered.Contains(s_choice) ? s_choice : Gimmick.None;
            bool local = NatDex.TeraCommands.Local(s_main, bpp);
            if (s_force && choice == Gimmick.None)
                choice = local ? Gimmick.Tera : Gimmick.Mega;
            s_force = false;
            // (the rules once more: the options may have changed since the list opened, and a Z-Move needs a move that can be one)
            if (bpp == null || choice switch
                {
                    Gimmick.Tera => !local,
                    Gimmick.Z => !UltraZMove.Available(s_main, bpp, (Pml.WazaNo)dest.value.fight_waza),
                    _ => !MegaOptions.On
                })
                choice = Gimmick.None;
            GimmickChoice.Write(choice, out bool burst, out bool forbid, out bool force);
            if (dest.value.fight_ultraBurstFlag != burst) dest.value.fight_ultraBurstFlag = burst;
            if (dest.value.fight_forbidGWaza != forbid) dest.value.fight_forbidGWaza = forbid;
            if (dest.value.fight_forceGWaza != force) dest.value.fight_forceGWaza = force;
            if (choice != Gimmick.None || s_offered.Count > 0)
                UnityEngine.Debug.Log("[Mega] move list: poke " + (bpp != null ? bpp.GetID() : -1) + (choice != Gimmick.None ? " requests " + Name(choice)
                    : " declines " + string.Join(", ", s_offered.ConvertAll(Name))) + " (move " + dest.value.fight_waza + ")");
            if (bpp == null)
                return;
            Taken(ref s_burstPoke, burst, bpp.GetID());
            Taken(ref s_zPoke, choice == Gimmick.Z, bpp.GetID());
        }

        static void Taken(ref int by, bool now, int poke)
        {
            if (now) by = poke;
            else if (by == poke) by = -1;
        }

        /// <summary>BUIWazaList.OnHide (exit).</summary>
        public static void OnHide(BUIWazaList list)
        {
            if (list != s_list)
                return;
            if (s_open && s_offered.Count > 0)
                PcMouseHover.SetClickHandler(null, null);
            s_open = false;
            s_bar?.Close();
        }

        /// <summary>For tests: choose an option as if R were pressed until it stands there (null: the first; false: it is not offered).</summary>
        public static bool Arm(string option = null)
        {
            var choice = s_offered.Count == 0 ? Gimmick.None : option == null ? s_offered[0]
                : s_offered.Find(x => x.ToString().Equals(option, System.StringComparison.OrdinalIgnoreCase));
            if (choice == Gimmick.None)
                return false;
            s_choice = choice;
            Refresh();
            return true;
        }

        /// <summary>For tests: the next chosen move carries the request even when nothing is offered (the host must refuse
        /// it).</summary>
        public static void Force() => s_force = true;

        public static bool Available => s_offered.Count > 0;
        /// <summary>For tests: "Mega Z Tera", the chosen one, and where the bar's word (-1) or a symbol is on the screen.</summary>
        public static string Offered => string.Join(" ", s_offered);
        public static string Chosen => s_choice.ToString();
        public static bool Where(int symbol, out Vector2 point)
        {
            point = default;
            if (!ListOpen || s_bar == null || !s_bar.Visible) return false;
            point = s_bar.Centre(symbol);
            return true;
        }

        static string Name(Gimmick option) => option switch
        {
            Gimmick.Mega => "Mega Evolution",
            Gimmick.Ultra => "Ultra Burst",
            Gimmick.Z => "Z-Move",
            Gimmick.Tera => "Terastallization",
            _ => ""
        };

        // The symbol of an option: a Z-Move's of its crystal's type (Ultra Sun has none at its button: the crystal's own picture shows
        // it), Terastallization's of the type this Pokemon would take, else the general one.
        static string Picture(Gimmick option, BTL_POKEPARAM bpp)
        {
            switch (option)
            {
                case Gimmick.Mega: return "mega";
                case Gimmick.Ultra: return "ultra|z";
                case Gimmick.Z:
                    int crystal = UltraZMove.GestureType(bpp.GetItem());
                    return (crystal < 0 ? "" : "z_type_" + crystal.ToString("00") + "|")
                        + "item:" + bpp.GetItem() + "|z";
                default:
                    int type = NatDex.TeraCommands.Choice(bpp);
                    return type < 0 ? "tera" : "tera_type_" + (type == NatDex.TeraBattle.Stellar ? 18 : type).ToString("00") + "|tera";
            }
        }

        static void Open(BTL_POKEPARAM bpp)
        {
            if (s_offered.Count == 0)
            {
                s_bar?.Close();
                return;
            }
            if (s_bar == null || !s_bar.Alive(s_list))
                s_bar = GimmickBar.Make(s_list);
            if (s_bar == null)
                return;
            s_bar.Open(s_offered.ConvertAll(x => Picture(x, bpp)));
            Refresh();
        }

        static void Refresh()
        {
            if (s_list == null || s_bar == null || s_offered.Count == 0)
                return;
            // Not every move can be a Z-Move: the bar dims while the cursor stands on one that cannot.
            s_move = s_list.CurrentIndex;
            s_possible = true;
            if (s_choice == Gimmick.Z || s_choice == Gimmick.None && s_offered.Count == 1 && s_offered[0] == Gimmick.Z)
            {
                var bpp = s_list._btlPokeParam;
                s_possible = bpp == null || s_move < 0 || s_move >= bpp.WAZA_GetCount() || UltraZMove.Available(s_main, bpp, bpp.WAZA_GetID((byte)s_move));
            }
            var word = s_choice != Gimmick.None ? s_choice : s_offered.Count == 1 ? s_offered[0] : Gimmick.None;
            s_bar.Show(PcStartMenuWords.W(word switch
                {
                    Gimmick.None => "Choose",
                    Gimmick.Tera => "Terastallize",
                    _ => Name(word)
                }), s_offered.IndexOf(s_choice), s_possible, s_hover, s_hovered);
        }
    }
}
#endif
