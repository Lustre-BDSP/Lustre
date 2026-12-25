// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.ReportWindowBase.Setup() and the coroutine .OpClose(UnityAction<UIWindow>, UIWindowID),
// written only from the clean-room batch 8 spec, the clean-room batch 8 spec
// and its interface. OpClose is a C# iterator method replacing <OpClose>d__16; the
// Setup lambdas are inline (the compiler makes <>c__DisplayClass17_0 and <>c).

namespace Dpr.UI
{
    public partial class ReportWindowBase
    {
        /// <summary>Fills place, name, badges, Pokedex count, last save time and party icons; resets the trackers; OnUpdate(0).</summary>
        protected virtual void Setup()
        {
            // Place: captured once.
            // LUSTRE (departs): a zone the loaded data's MapInfo has no row for - a save from another data set or version, or
            // none loaded (UNKNOWN, -1) - shows "Unknown location" and is logged once; the shipped code indexed the table and
            // threw, and the start menu that shows this card (PcStartMenu) could not open.
            int zone = (int)global::PlayerWork.zoneID;
            var zones = global::GameManager.mapInfo?.ZoneData;
            if (zones == null || zone < 0 || zone >= zones.Length)
            {
                string unknown = global::PcPlatform.PcStartMenu.UnknownZone(zone, zones?.Length ?? -1);
                _place.SetFormattedText(() =>
                {
                    global::Dpr.Message.MessageWordSetHelper.SetStringWord(0, unknown);
                }, null, null);
            }
            else
            {
                string placeName = zones[zone].PokePlaceName;
                _place.SetFormattedText(() =>
                {
                    global::Dpr.Message.MessageWordSetHelper.SetPlaceNameWord(0, placeName);
                }, null, null);
            }

            // Name (no capture).
            _name.SetFormattedText(() =>
            {
                global::Dpr.Message.MessageWordSetHelper.SetPlayerNickNameWord(0);
            }, null, null);

            // Badges (no capture; read when the lambda runs).
            _badge.SetFormattedText(() =>
            {
                global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)global::PlayerWork.badge);
            }, null, null);

            // Pokedex row.
            _zukanRoot.gameObject.SetActive(global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_ZUKAN_GET));

            // Seen count (filled even when the row is hidden; shipped).
            int seeCount = global::ZukanWork.GetZenkokuFlag()
                ? global::ZukanWork.SeeCount(false)
                : global::ZukanWork.SeeSinouCount(false);
            _zukanRegistNum.SetFormattedText(() =>
            {
                global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, seeCount);
            }, null, null);

            // Last save (stored file time, local time).
            global::DPData.GMTIME saveTime = global::SystemTimeWork.GetSaveTime();
            global::System.DateTime saveDate = global::System.DateTime.FromFileTime(saveTime.timestmp);
            _saveDatetime.SetFormattedText(() =>
            {
                global::Dpr.Message.MessageWordSetHelper.SetStringWord(0, string.Format(global::PcPlatform.PcGameText.Lit(17681), saveDate.Year));
                global::Dpr.Message.MessageWordSetHelper.SetStringWord(1, string.Format(global::PcPlatform.PcGameText.Lit(17682), saveDate.Month));
                global::Dpr.Message.MessageWordSetHelper.SetStringWord(2, string.Format(global::PcPlatform.PcGameText.Lit(17682), saveDate.Day));
                global::Dpr.Message.MessageWordSetHelper.SetStringWord(3, string.Format(global::PcPlatform.PcGameText.Lit(17682), saveDate.Hour));
                global::Dpr.Message.MessageWordSetHelper.SetStringWord(4, string.Format(global::PcPlatform.PcGameText.Lit(17682), saveDate.Minute));
            }, null, saveTime.saveCount == 0 ? global::PcPlatform.PcGameText.Lit(15861) : global::PcPlatform.PcGameText.Lit(15860));

            // Party icons.
            uint memberCount = global::PlayerWork.playerParty.GetMemberCount();
            for (int i = 0; i < _iconContent.childCount; i++)
            {
                global::Dpr.UI.PokemonIcon icon = _iconContent.GetChild(i).GetComponent<global::Dpr.UI.PokemonIcon>();
                if (i < memberCount)
                {
                    global::Pml.PokePara.PokemonParam member = global::PlayerWork.playerParty.GetMemberPointerConst((uint)i);
                    icon.gameObject.SetActive(true);
                    icon.Load(member, -1, -1);
                }
                else
                {
                    icon.gameObject.SetActive(false);
                }
            }

            // Change trackers: force "changed" on the next update.
            _prevNow = new global::System.DateTime(0L);
            _prevPlayTime.hour = ushort.MaxValue;
            _prevPlayTime.minute = byte.MaxValue;
            _prevPlayTime.second = byte.MaxValue;

            OnUpdate(0f);
        }

        /// <summary>Closes the message window, unhooks OnUpdate, waits for the close animation, releases, then onClosed_.</summary>
        public virtual global::System.Collections.IEnumerator OpClose(
            global::UnityEngine.Events.UnityAction<global::Dpr.UI.UIWindow> onClosed_, global::UIWindowID nextWindowId)
        {
            CloseMessageWindow();
            global::SmartPoint.AssetAssistant.Sequencer.update -= OnUpdate;

            yield return OpPlayCloseWindowAnimationAndWaiting(nextWindowId);

            global::Dpr.UI.UIManager.Instance._ReleaseUIWindow(this);
            if (onClosed_ != null)
            {
                onClosed_.Invoke(this);
            }
        }
    }
}
