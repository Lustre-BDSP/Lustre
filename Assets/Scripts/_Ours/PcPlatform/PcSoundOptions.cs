#if !SWITCH
// PC platform layer: the Sound page's Sound Output row of the Options window (Linux players only).
//   Sound page   Sound Output   ALSA (default) / PulseAudio      ConfigID 290 (290-299: this file)
// Which audio API Wwise's main output uses (PcWwiseOutput.cs). ALSA is the default because Wwise's own default, PulseAudio,
// crashes the game when the sound server kills its stream (a PipeWire / PulseAudio restart, the output device removed); ALSA still
// plays through the sound server. Saved to settings.ini (audio_api) with the window's "save these settings?" yes; Wwise picks
// its output when it starts, so the change applies at the next start (the row's description says so).
// Windows, macOS and phones have no row: their Wwise output is not affected.
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcSoundOptions
    {
        public const ConfigID OutputRow = (ConfigID)290;
        const string OutputName = "PcSoundOutput";
        public const string IniKey = "audio_api";

        static SettingMenuItem outputItem;
        static int outputIndex;          // 0 = ALSA, 1 = PulseAudio

        static bool Offered => PcSystem.LinuxPlayer;

        /// <summary>The saved choice: 1 for audio_api=pulse, else 0 (ALSA, also for a missing or unknown value).</summary>
        public static int Saved => (PcSettingsIni.Get(IniKey) ?? "").Trim().ToLowerInvariant() == "pulse" ? 1 : 0;

        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);
        public static bool Owns(ConfigID id) => id == OutputRow;

        public static void MoveRowsToEnd(Transform content)
        {
            var t = content.Find(OutputName);
            if (t != null)
                t.SetAsLastSibling();
        }

        // after the shipped volume rows
        public static void Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor)
        {
            outputItem = null;
            if (!Offered)
                return;
            outputItem = PcDisplayOptions.Row(content, OutputName, cursor);
            if (outputItem == null)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] sound options: no row to clone");
                return;
            }
            outputIndex = Saved;
            outputItem.SetupPc(OutputRow, S(Key.Title), new[] { "ALSA", "PulseAudio" }, outputIndex, onValueChanged);
            outputItem.gameObject.SetActive(true);
            int at = activeItems.FindIndex(i => i != null && i.configId == ConfigID.VoiceVolume);
            if (at < 0)
            {
                outputItem.transform.SetAsLastSibling();
                activeItems.Add(outputItem);
                return;
            }
            outputItem.transform.SetSiblingIndex(activeItems[at].transform.GetSiblingIndex() + 1);
            activeItems.Insert(at + 1, outputItem);
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (item == null || item.configId != OutputRow)
                return false;
            outputIndex = item.selectIndex;
            return true;
        }

        public static bool Pending => outputItem != null && outputIndex != Saved;

        // the shipped "save these settings?" yes: written now, used by Wwise at the next start
        public static void Accept()
        {
            if (outputItem == null || outputIndex == Saved)
                return;
            PcSettingsIni.Set("# sound output (Linux): alsa (default; through the sound server) / pulse (Wwise's own default, crashes when the sound server restarts); next start",
                IniKey + "=" + (outputIndex == 1 ? "pulse" : "alsa"));
            PcConfig.Log("audio output: " + (outputIndex == 1 ? "PulseAudio" : "ALSA") + " from the next start (Options > Sound)");
        }

        // the shipped Y reset: ALSA
        public static void ResetToDefault()
        {
            outputIndex = 0;
            if (outputItem != null)
                outputItem.SetSelectIndex(0, true, false);
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            // ALSA asked for, but it reaches no sound server here: say so (PulseAudio is in use, with its crash risk)
            if (PcWwiseOutput.NoAlsaRoute && Saved == 0)
                return PcDisplayOptions.TextModel(item, optionFile, S(Key.NoRoute1), S(Key.NoRoute2));
            return PcDisplayOptions.TextModel(item, optionFile, S(Key.Desc1), S(Key.Desc2));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key { Title, Desc1, Desc2, NoRoute1, NoRoute2 }

        static string S(Key k)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = table["en"][(int)k];
            if (lang == "en" || !table.TryGetValue(lang, out var row))
                return en;
            return PcDisplayOptions.Drawable(row[(int)k], en);
        }

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] { "Sound Output", "Applies at the next start. With PulseAudio the game",
                            "can crash when the sound server restarts.",
                            "No ALSA route to the sound server: PulseAudio is used.",
                            "Installing pipewire-alsa avoids its crash." } },
            { "jp_kanji", new[] { "音声出力", "次の起動から反映。PulseAudioは　音声",
                            "サーバーの再起動で　止まることも。",
                            "ALSAが使えず　PulseAudioを使用中です。",
                            "pipewire-alsaを入れると　停止を防げます。" } },
            { "jp_kana", new[] { "おんせいしゅつりょく", "つぎの　きどうから　かわります。",
                            "PulseAudioは　とまることが　あります。",
                            "ALSAが　つかえず　PulseAudioです。",
                            "pipewire-alsaを　いれると　なおります。" } },
            { "fr", new[] { "Sortie audio", "S'applique au prochain démarrage. PulseAudio",
                            "peut planter si le serveur de son redémarre.",
                            "ALSA indisponible : PulseAudio est utilisé.",
                            "Installer pipewire-alsa évite son plantage." } },
            { "it", new[] { "Uscita audio", "Si applica al prossimo avvio. Con PulseAudio il gioco",
                            "può chiudersi se il server audio si riavvia.",
                            "ALSA non disponibile: si usa PulseAudio.",
                            "Installare pipewire-alsa evita la chiusura." } },
            { "de", new[] { "Tonausgabe", "Gilt ab dem nächsten Start. PulseAudio kann",
                            "abstürzen, wenn der Soundserver neu startet.",
                            "ALSA fehlt: PulseAudio wird verwendet.",
                            "Mit pipewire-alsa stürzt es nicht ab." } },
            { "es", new[] { "Salida de sonido", "Se aplica en el próximo inicio. PulseAudio puede",
                            "cerrarse si el servidor de sonido se reinicia.",
                            "No hay ruta ALSA al servidor de sonido: se usa PulseAudio.",
                            "Instalar pipewire-alsa evita el cierre." } },
            { "ko", new[] { "사운드 출력", "다음 실행부터 적용됩니다. PulseAudio는",
                            "사운드 서버가 재시작되면 멈출 수 있습니다.",
                            "ALSA를 쓸 수 없어 PulseAudio를 씁니다.",
                            "pipewire-alsa를 설치하면 안정됩니다." } },
            { "sch", new[] { "声音输出", "下次启动时生效。使用PulseAudio时，",
                            "声音服务器重启可能导致游戏崩溃。",
                            "ALSA不可用，正在使用PulseAudio。",
                            "安装pipewire-alsa可避免崩溃。" } },
            { "tch", new[] { "聲音輸出", "下次啟動時生效。使用PulseAudio時，",
                            "聲音伺服器重新啟動可能導致遊戲當機。",
                            "ALSA無法使用，正在使用PulseAudio。",
                            "安裝pipewire-alsa可避免當機。" } },
        };
    }
}
#endif
