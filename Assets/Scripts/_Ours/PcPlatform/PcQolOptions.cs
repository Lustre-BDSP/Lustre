#if !SWITCH
// PC platform layer: the quality-of-life options as rows of the game's Options window (Game and Controls pages).
// Every row defaults to the original behaviour, and nothing of a
// feature shows outside the Options window while its row is at the default (no X-menu entries, no new menus).
//
//   ConfigID  page      row                    settings.ini        what (where)
//   160       Game      Instant text           qol_instant_text       whole lines at once (MsgWindow; not contests / timed scenes)
//   161       Game      Auto-advance text      qol_auto_advance       pages move on after a pause (MsgWindow, EvDataManager, battle)
//   162       Controls  Running                qol_run                Always: run on foot, hold B to walk (FieldPlayerEntity)
//   163       Controls  Automatic fast-forward qol_auto_ff            in battles / in battles + text (PcGameSpeed)
//   164       Game      Soft reset             qol_soft_reset         L+R+Minus+Plus / Ctrl+R: start again into the save (PcSoftReset)
//   165       Game      Save backups           qol_save_backups       rolling copies of every save + Restore (PcSaveBackups)
//   166       Game      Battle camera fix      qol_battle_camera      no cut back to the default camera (BattleViewSystem)
//   167       Controls  Luminescent buttons    qol_lumi_buttons       Pokétch on +, registered items on Y, no Y Union Room
//   168       Controls  Two-button Pokétch     qol_poketch2           ZL = previous app, Pokémon apps in colour (PoketchWindow)
// (No Boxes entry: the original already opens the Boxes with R on the party screen.)
// (ConfigIDs: 100-115 the other PC rows, 500 on PcExtrasOptions, 170-177 PcEffectOptions, 180-189 graphics, 190-199 UI, 200+ keys.)
// Applied with the window's "save these settings?" yes, like the shipped rows; `--set qol_run=1` etc. for one run.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcQolOptions
    {
        public const int FirstRow = 160;
        public const int Count = 9;

        enum Row { InstantText, AutoAdvance, Run, AutoFastForward, SoftReset, SaveBackups, BattleCamera, LumiButtons, Poketch2 }

        static readonly string[] Keys = { "qol_instant_text", "qol_auto_advance", "qol_run", "qol_auto_ff", "qol_soft_reset", "qol_save_backups",
            "qol_battle_camera", "qol_lumi_buttons", "qol_poketch2" };
        static readonly bool[] OnControlsPage = { false, false, true, true, false, false, false, true, true };
        // each row's values (their words), index 0 = the original behaviour
        static readonly Key[][] Values =
        {
            new[] { Key.Off, Key.On },
            new[] { Key.Off, Key.Fast, Key.Normal, Key.Slow },
            new[] { Key.HoldB, Key.Always },
            new[] { Key.KeyOnly, Key.InBattles, Key.BattlesText },
            new[] { Key.Off, Key.On },
            new[] { Key.Off, Key.On },
            new[] { Key.Off, Key.On },
            new[] { Key.Off, Key.On },
            new[] { Key.Off, Key.On },
        };
        static readonly float[] AdvanceSeconds = { 0f, 0.6f, 1.2f, 2f };

        static int[] value;                     // in effect (lazy: settings.ini on first use)
        static readonly int[] chosen = new int[Count];
        static readonly SettingMenuItem[] items = new SettingMenuItem[Count];

        // ---- the settings, as the game reads them ---------------------------------------------------------------------------

        /// <summary>Whole lines at once instead of letter by letter (messages at the player's own text speed only).</summary>
        public static bool InstantText => Get(Row.InstantText) != 0;
        /// <summary>Seconds a finished page waits before it moves on by itself, 0 = off (a press still moves on at once).</summary>
        public static float AutoAdvanceSeconds => AdvanceSeconds[Mathf.Clamp(Get(Row.AutoAdvance), 0, AdvanceSeconds.Length - 1)];
        /// <summary>Run on foot without holding B; B held walks.</summary>
        public static bool AlwaysRun => Get(Row.Run) != 0;
        /// <summary>0 the fast-forward key only, 1 also on by itself in battles, 2 in battles and while a message shows.</summary>
        public static int AutoFastForward => Get(Row.AutoFastForward);
        public static bool SoftReset => Get(Row.SoftReset) != 0 && PcSoftReset.Supported;
        public static bool SaveBackups => Get(Row.SaveBackups) != 0;
        /// <summary>Luminescent's Battle Camera Fix: BattleViewSystem.ResetDefaultCamera does not move the camera.</summary>
        public static bool BattleCameraFix => Get(Row.BattleCamera) != 0;
        /// <summary>Luminescent's Controls Remap: the Pokétch on +, registered items on Y, Y no longer offers the Union Room.</summary>
        public static bool LumiButtons => Get(Row.LumiButtons) != 0;
        /// <summary>Luminescent's Two-Button Pokétch, the parts that need no prefab: a back key (ZL here; Lumi
        /// used L3, our pads' fast-forward) = the previous app, the five Pokémon apps without their grey tint.</summary>
        public static bool TwoButtonPoketch => Get(Row.Poketch2) != 0;

        /// <summary>Auto-advance: `waited` (seconds) counts up by the frame's game time; true once it reaches the option's pause.</summary>
        public static bool AutoAdvanceDue(ref float waited)
        {
            PcMouseUi.MessageWaits();       // (asked in every frame in which a message that is shown to its end waits for A)
            float limit = AutoAdvanceSeconds;
            if (limit <= 0f)
                return false;
            waited += Time.deltaTime;
            return waited >= limit;
        }

        /// <summary>Auto-advance: true when `elapsed` seconds have reached the option's pause (false with the option off).</summary>
        public static bool AutoAdvanceAfter(float elapsed)
        {
            float limit = AutoAdvanceSeconds;
            return limit > 0f && elapsed >= limit;
        }

        static int Get(Row r)
        {
            Load();
            return value[(int)r];
        }

        static void Load()
        {
            if (value != null)
                return;
            value = new int[Count];
            var on = new List<string>();
            for (int i = 0; i < Count; i++)
            {
                string v = PcSettingsIni.Get(Keys[i]);
                if (v != null && int.TryParse(v.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
                    value[i] = Mathf.Clamp(n, 0, Values[i].Length - 1);
                if (value[i] != 0)
                    on.Add(Keys[i] + "=" + value[i]);
            }
            if (on.Count > 0)
                UnityEngine.Debug.Log("[PcPlatform] quality-of-life options: " + string.Join(", ", on.ToArray()));
        }

        // ---- the Pokétch's grey tint (Two-button Pokétch): the apps' grey materials, kept to follow the option -----------------

        static readonly List<WeakReference> grayMaterials = new List<WeakReference>();
        static readonly int GrayscaleAmount = Shader.PropertyToID("_GrayscaleAmount");

        /// <summary>The grey amount a Pokémon Pokétch app's material gets (the original 1, Two-button 0); the material is kept and
        /// follows a later change of the option.</summary>
        public static float PoketchGray(Material m)
        {
            if (m != null)
            {
                grayMaterials.RemoveAll(w => !(w.Target is Material t) || t == null);
                grayMaterials.Add(new WeakReference(m));
            }
            return TwoButtonPoketch ? 0f : 1f;
        }

        static void ApplyPoketchGray()
        {
            float amount = TwoButtonPoketch ? 0f : 1f;
            foreach (var w in grayMaterials)
                if (w.Target is Material m && m != null)
                    m.SetFloat(GrayscaleAmount, amount);
        }

        // ---- the rows ---------------------------------------------------------------------------------------------------------

        static string RowName(int i) => "PcQol_" + i;

        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);

        public static bool Owns(ConfigID id) => (int)id >= FirstRow && (int)id < FirstRow + Count;

        /// <summary>The row is on the Controls page (else the Game page) - PcOptionsPages.</summary>
        public static bool OnControls(ConfigID id) => Owns(id) && OnControlsPage[(int)id - FirstRow];

        static bool Shown(int i) => i != (int)Row.SoftReset || PcSoftReset.Supported;

        public static void MoveRowsToEnd(Transform content)
        {
            for (int i = 0; i < Count; i++)
            {
                var t = content.Find(RowName(i));
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // the rows at list position insertAt; returns how many were put in
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            Load();
            int n = 0;
            for (int i = 0; i < Count; i++)
            {
                items[i] = null;
                var old = content.Find(RowName(i));
                if (!Shown(i))
                {
                    if (old != null)
                        old.gameObject.SetActive(false);
                    continue;
                }
                var item = PcDisplayOptions.Row(content, RowName(i), cursor);
                if (item == null)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] quality-of-life options: no row to clone");
                    break;
                }
                chosen[i] = value[i];
                var words = new string[Values[i].Length];
                for (int v = 0; v < words.Length; v++)
                    words[v] = S(Values[i][v]);
                item.SetupPc((ConfigID)(FirstRow + i), S(Key.TitleInstant + i), words, chosen[i], onValueChanged);
                PcQualityOptions.FitTitle(item);             // (the shipped title size; one-line autosize only for a too-wide title)
                item.gameObject.SetActive(true);
                item.transform.SetSiblingIndex(insertAt + n);
                activeItems.Insert(insertAt + n, item);
                items[i] = item;
                n++;
            }
            return n;
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item))
                return false;
            chosen[(int)item.configId - FirstRow] = item.selectIndex;
            return true;
        }

        public static bool Pending
        {
            get
            {
                if (value == null)
                    return false;
                for (int i = 0; i < Count; i++)
                    if (items[i] != null && chosen[i] != value[i])
                        return true;
                return false;
            }
        }

        // the shipped "save these settings?" yes
        public static void Accept()
        {
            if (!Pending)
                return;
            var entries = new List<string>();
            for (int i = 0; i < Count; i++)
            {
                if (items[i] == null || chosen[i] == value[i])
                    continue;
                value[i] = chosen[i];
                entries.Add(Keys[i] + "=" + value[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
                UnityEngine.Debug.Log("[PcPlatform] quality-of-life option " + Keys[i] + "=" + value[i] + " (saved)");
            }
            PcSettingsIni.Set("# quality-of-life options, 0 = the original game (Options > Game / Controls)", entries.ToArray());
            ApplyPoketchGray();
        }

        // the shipped Y reset: every row back to the original game
        public static void ResetToDefault()
        {
            for (int i = 0; i < Count; i++)
            {
                chosen[i] = 0;
                if (items[i] != null)
                    items[i].SetSelectIndex(0, true, false);
            }
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            int i = (int)item.configId - FirstRow;
            var desc = i == (int)Row.SoftReset && PcTouchControls.TouchDriven ? Key.DescResetTouch1 : Key.DescInstant1 + 2 * i;
            string needs = i == (int)Row.AutoFastForward ? PcControlsOptions.NeedsRate : null;      // (a phone at 30 frames)
            // (the description is one sentence over both lines: the row's own name stands before what it needs)
            return needs != null ? PcDisplayOptions.TextModel(item, optionFile, S(Key.TitleAutoFf), needs) : PcDisplayOptions.TextModel(item, optionFile, S(desc), S(desc + 1));
        }

        // ---- texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -----------------

        public enum Key
        {
            TitleInstant, TitleAdvance, TitleRun, TitleAutoFf, TitleSoftReset, TitleBackups, TitleCamera, TitleLumiButtons, TitlePoketch2,
            Off, On, Fast, Normal, Slow, HoldB, Always, KeyOnly, InBattles, BattlesText,
            DescInstant1, DescInstant2, DescAdvance1, DescAdvance2, DescRun1, DescRun2, DescAutoFf1, DescAutoFf2, DescSoftReset1, DescSoftReset2,
            DescBackups1, DescBackups2, DescCamera1, DescCamera2, DescLumiButtons1, DescLumiButtons2, DescPoketch2a, DescPoketch2b,
            DescResetTouch1, DescResetTouch2,
        }

        public static string S(Key k)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = table["en"][(int)k];
            string[] row;
            if (lang == "en" || !table.TryGetValue(lang, out row) || (int)k >= row.Length || string.IsNullOrEmpty(row[(int)k]) && !string.IsNullOrEmpty(en))
                return en;
            return PcDisplayOptions.Drawable(row[(int)k], en);
        }

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] {
                "Instant text", "Auto-advance text", "Running", "Automatic fast-forward", "Soft reset", "Save backups",
                "Battle camera fix", "Luminescent buttons", "Two-button Pokétch",
                "Off", "On", "Fast", "Normal", "Slow", "Hold B", "Always", "Key only", "In battles", "Battles + text",
                "Text appears a whole line at a time.", "Contests and timed scenes keep their pace.",
                "Messages move on by themselves after a pause.", "A press still moves on at once.",
                "Always: run without holding B; hold B to walk.", "The bike, surfing and ice work as before.",
                "Fast-forward also runs by itself in battles", "(and while text shows). Not in contests or movies.",
                "L + R + − + + (or Ctrl + R) restarts the game in", "your last save. What you did since is lost.",
                "Keeps your last 5 saves and one for each day.", "Restore one from the start menu's game page.",
                "The camera no longer cuts back to its default", "view after each move (Luminescent's fix).",
                "Pokétch on +, registered items on Y;", "Y no longer opens the Union Room question.",
                "ZL (keyboard Q): the previous app; in the field", "it no longer acts as A. Pokémon apps in color.",
                "In the touch menu (three bars): restarts the game in", "your last save. What you did since is lost." } },
            { "jp_kanji", new[] {
                "メッセージ瞬間表示", "メッセージ自動送り", "走る", "自動早送り", "ソフトリセット", "セーブのバックアップ",
                "バトルカメラの修正", "ルミネセントのボタン配置", "ポケッチの２ボタン操作",
                "オフ", "オン", "速い", "普通", "遅い", "Bで走る", "常に走る", "ボタンのみ", "バトル中", "バトルと文章",
                "文章を　１行ずつ　一度に　表示します。", "コンテストなどの　速さは　そのままです。",
                "少し待つと　文章が　自動で　進みます。", "ボタンを　押すと　すぐに　進みます。",
                "常に走る：いつも　走り、Bで　歩きます。", "自転車・なみのり・氷の上は　同じです。",
                "バトル中（と文章の表示中）に　自動で", "早送り。コンテストや　ムービーは　除く。",
                "L＋R＋－＋＋（Ctrl＋R）で　最後のセーブから", "再開します。その後の　進行は　失われます。",
                "最新５件と　１日１件の　セーブを　残します。", "スタートメニューから　戻せます。",
                "技の　あとに　カメラが　元の　位置に", "戻りません（ルミネセントの　修正）。",
                "ポケッチは＋、登録した　道具は　Y。", "ユニオンルームの　質問は　出ません。",
                "ZL（キーボード：Q）で　前の　アプリへ。", "ZLは　Aに　ならず、アプリが　カラーに。",
                "画面の　メニュー（3本線）で　最後のセーブから", "再開します。その後の　進行は　失われます。" } },
            { "jp_kana", new[] {
                "しゅんかん　ひょうじ", "メッセージ　じどう　おくり", "はしる", "じどう　はやおくり", "ソフトリセット", "セーブの　バックアップ",
                "バトルカメラの　しゅうせい", "ルミネセントの　ボタン", "ポケッチの　２ボタン",
                "オフ", "オン", "はやい", "ふつう", "おそい", "Bで　はしる", "つねに　はしる", "ボタンのみ", "バトルちゅう", "バトルと　ぶんしょう",
                "ぶんしょうを　１ぎょうずつ　だします。", "コンテストや　えんしゅつは　そのまま。",
                "すこし　まつと　メッセージが　すすみます。", "ボタンを　おすと　すぐに　すすみます。",
                "いつも　はしり、Bで　あるきます。", "じてんしゃや　なみのりは　そのままです。",
                "バトルちゅう（と　ぶんしょう）に　じどうで", "はやおくり。コンテストなどは　のぞきます。",
                "L＋R＋－＋＋（Ctrl＋R）で　セーブから", "はじめます。　その　あとは　きえます。",
                "さいしん５けんと　１にち１けんです。", "スタートメニューから　もどせます。",
                "わざの　あとに　カメラが　もとの　いちに", "もどりません（ルミネセントの　しゅうせい）。",
                "ポケッチは＋、とうろくした　どうぐは　Y。", "ユニオンルームの　しつもんは　でません。",
                "ZL（Q）で　まえの　アプリへ。", "ZLは　Aに　ならず、アプリが　カラーに。",
                "がめんの　メニュー（3ぼんせん）で　セーブから", "はじめます。その　あとの　きろくは　きえます。" } },
            { "fr", new[] {
                "Texte instantané", "Défilement automatique", "Course", "Avance rapide automatique", "Réinitialisation rapide", "Copies de sauvegarde",
                "Correction caméra de combat", "Touches de Luminescent", "Pokémontre à deux boutons",
                "Désactivé", "Activé", "Rapide", "Normal", "Lent", "Maintenir B", "Toujours", "Touche seule", "En combat", "Combat + texte",
                "Le texte s'affiche une ligne entière à la fois.", "Les concours gardent leur rythme.",
                "Les messages défilent seuls après une pause.", "Une pression les fait toujours avancer aussitôt.",
                "Toujours : courir sans B ; avec B, marcher.", "Le vélo, le surf et la glace ne changent pas.",
                "L'avance rapide se lance aussi seule en combat", "(et pendant le texte). Pas en concours ni vidéos.",
                "L + R + − + + (ou Ctrl + R) relance le jeu à votre", "dernière sauvegarde. La suite est perdue.",
                "Garde vos 5 dernières sauvegardes, une par jour.", "À restaurer depuis le menu de départ.",
                "La caméra ne revient plus à sa vue de départ", "après chaque capacité.",
                "Pokémontre sur +, objets enregistrés sur Y ;", "Y ne propose plus la Salle Union.",
                "ZL (clavier Q) : appli précédente ; sur le terrain,", "ZL n'est plus A. Applis Pokémon en couleurs.",
                "Menu tactile (trois barres) : relance le jeu à votre", "dernière sauvegarde. La suite est perdue." } },
            { "it", new[] {
                "Testo istantaneo", "Avanzamento automatico", "Corsa", "Avanti veloce automatico", "Reset rapido", "Copie dei salvataggi",
                "Correzione camera in lotta", "Tasti di Luminescent", "Pokémon Watch a due tasti",
                "Disattivo", "Attivo", "Veloce", "Normale", "Lento", "Tieni B", "Sempre", "Solo tasto", "In lotta", "Lotta + testo",
                "Il testo appare una riga intera alla volta.", "Gare e scene a tempo mantengono il loro ritmo.",
                "I messaggi avanzano da soli dopo una pausa.", "Premendo un tasto avanzano subito.",
                "Sempre: corri senza B; tieni B per camminare.", "Bici, Surf e ghiaccio restano come prima.",
                "L'avanti veloce parte da solo anche in lotta", "(e con il testo). Non in gare o filmati.",
                "L + R + − + + (o Ctrl + R): riavvia dall'ultimo", "salvataggio. I progressi successivi si perdono.",
                "Tiene gli ultimi 5 salvataggi e uno al giorno.", "Ripristinali dal menu iniziale.",
                "La camera non torna più alla vista predefinita", "dopo ogni mossa (correzione di Luminescent).",
                "Pokémon Watch su +, strumenti registrati su Y;", "Y non propone più la Sala Unione.",
                "ZL (tastiera Q): app precedente; sul campo ZL", "non vale più come A. App dei Pokémon a colori.",
                "Menu a tocco (tre barre): riavvia dall'ultimo", "salvataggio. I progressi successivi si perdono." } },
            { "de", new[] {
                "Sofortiger Text", "Text automatisch weiter", "Rennen", "Auto-Schnelldurchlauf", "Soft-Reset", "Spielstand-Kopien",
                "Kampfkamera-Korrektur", "Luminescent-Tastenbelegung", "Pokétch mit zwei Tasten",
                "Aus", "An", "Schnell", "Normal", "Langsam", "B halten", "Immer", "Nur Taste", "In Kämpfen", "Kämpfe + Text",
                "Der Text erscheint Zeile für Zeile auf einmal.", "Wettbewerbe behalten ihr Tempo.",
                "Texte gehen nach einer Pause selbst weiter.", "Ein Tastendruck geht weiterhin sofort weiter.",
                "Immer: rennen ohne B; B halten zum Gehen.", "Fahrrad, Surfer und Eis bleiben wie zuvor.",
                "Der Schnelldurchlauf läuft in Kämpfen (und bei", "Text) von selbst. Nicht bei Wettbewerben.",
                "L + R + − + + (oder Strg + R): Neustart beim", "letzten Speichern. Alles danach geht verloren.",
                "Behält die letzten 5 Spielstände, einen pro Tag.", "Wiederherstellen im Startmenü.",
                "Die Kamera springt nach einer Attacke nicht", "mehr in ihre Grundansicht zurück.",
                "Pokétch auf +, registrierte Items auf Y;", "Y bietet nicht mehr den Union-Raum an.",
                "ZL (Tastatur Q): vorige App; im Feld wirkt ZL", "nicht mehr wie A. Pokémon-Apps in Farbe.",
                "Touch-Menü (drei Striche): startet das Spiel beim", "letzten Speichern neu. Alles danach geht verloren." } },
            { "es", new[] {
                "Texto instantáneo", "Avance automático del texto", "Correr", "Avance rápido automático", "Reinicio rápido", "Copias de las partidas",
                "Corrección de la cámara", "Botones de Luminescent", "Poké-reloj de dos botones",
                "No", "Sí", "Rápido", "Normal", "Lento", "Mantener B", "Siempre", "Solo la tecla", "En combates", "Combates + texto",
                "El texto aparece una línea entera de una vez.", "Los concursos mantienen su ritmo.",
                "Los mensajes avanzan solos tras una pausa.", "Pulsar un botón sigue avanzando al momento.",
                "Siempre: correr sin B; mantén B para caminar.", "La bici, el surf y el hielo no cambian.",
                "El avance rápido se activa solo en combate", "(y con texto). No en concursos ni vídeos.",
                "L + R + − + + (o Ctrl + R) reinicia el juego en tu", "última partida guardada. Lo posterior se pierde.",
                "Guarda tus 5 últimas partidas y una al día.", "Restáuralas en el menú de inicio.",
                "La cámara ya no vuelve a su vista inicial", "tras cada movimiento.",
                "Poké-reloj en +, objetos registrados en Y;", "Y ya no ofrece la Sala Unión.",
                "ZL (teclado Q): aplicación anterior; en el mapa", "ZL ya no es A. Apps de Pokémon en color.",
                "Menú táctil (tres barras): reinicia el juego en tu", "última partida guardada. Lo posterior se pierde." } },
            { "ko", new[] {
                "메시지 즉시 표시", "메시지 자동 넘김", "달리기", "자동 빨리 감기", "소프트 리셋", "세이브 백업",
                "배틀 카메라 수정", "루미네센트 버튼 배치", "포켓치 2버튼 조작",
                "끄기", "켜기", "빠르게", "보통", "느리게", "B로 달리기", "항상", "키만", "배틀 중", "배틀 + 메시지",
                "글자를 한 줄씩 한 번에 표시합니다.", "콘테스트와 연출의 타이밍은 그대로입니다.",
                "잠시 후 메시지가 자동으로 넘어갑니다.", "버튼을 누르면 바로 넘어갑니다.",
                "항상: B 없이 달리고, B를 누르면 걷습니다.", "자전거, 파도타기, 얼음은 그대로입니다.",
                "배틀 중(과 메시지 표시 중)에도 자동으로", "빨리 감습니다. 콘테스트와 영상은 제외.",
                "L + R + − + + (또는 Ctrl + R): 재시작.", "마지막 세이브 이후의 진행은 사라집니다.",
                "최근 세이브 5개와 하루 1개를 보관합니다.", "시작 메뉴의 게임 페이지에서 되돌립니다.",
                "기술 후에 카메라가 기본 시점으로", "돌아가지 않습니다(루미네센트 수정).",
                "포켓치는 +, 등록한 도구는 Y,", "Y로 유니언룸 질문이 나오지 않습니다.",
                "ZL(키보드 Q): 이전 앱. 필드에서 ZL은", "A로 작동하지 않습니다. 포켓몬 앱이 컬러로.",
                "터치 메뉴(세 줄)에서 마지막 세이브부터", "다시 시작합니다. 이후의 진행은 사라집니다." } },
            { "sch", new[] {
                "文字立即显示", "文字自动前进", "奔跑", "自动快进", "软重置", "存档备份",
                "对战镜头修正", "Luminescent按键配置", "宝可表双按键",
                "关", "开", "快", "普通", "慢", "按住B", "总是", "仅按键", "对战中", "对战与文字",
                "文字一次显示一整行。", "华丽大赛与定时演出保持原有节奏。",
                "停顿片刻后讯息自动前进。", "按下按键仍会立即前进。",
                "总是：不按B也奔跑；按住B则步行。", "自行车、冲浪与冰面不变。",
                "对战中（及显示文字时）也自动快进。", "华丽大赛与影片除外。",
                "L＋R＋－＋＋（或Ctrl＋R）重启游戏，", "直接回到上次的存档。之后的进度会丢失。",
                "保留最近5个存档与每天1个。", "在开始菜单的游戏页面恢复。",
                "每个招式后镜头不再", "切回默认视角（Luminescent的修正）。",
                "宝可表改为＋，登记的道具改为Y；", "Y不再询问联合房间。",
                "ZL（键盘Q）：上一个应用程序；在野外ZL", "不再当作A键。宝可梦应用程序显示彩色。",
                "在触控菜单（三条横线）中：重启游戏，", "直接回到上次的存档。之后的进度会丢失。" } },
            { "tch", new[] {
                "文字立即顯示", "文字自動前進", "奔跑", "自動快轉", "軟重置", "存檔備份",
                "對戰鏡頭修正", "Luminescent按鍵配置", "寶可錶雙按鍵",
                "關", "開", "快", "普通", "慢", "按住B", "總是", "僅按鍵", "對戰中", "對戰與文字",
                "文字一次顯示一整行。", "華麗大賽與定時演出保持原有節奏。",
                "停頓片刻後訊息自動前進。", "按下按鍵仍會立即前進。",
                "總是：不按B也奔跑；按住B則步行。", "自行車、衝浪與冰面不變。",
                "對戰中（及顯示文字時）也自動快轉。", "華麗大賽與影片除外。",
                "L＋R＋－＋＋（或Ctrl＋R）重新啟動遊戲，", "直接回到上次的存檔。之後的進度會遺失。",
                "保留最近5個存檔與每天1個。", "在開始選單的遊戲頁面恢復。",
                "每個招式後鏡頭不再", "切回預設視角（Luminescent的修正）。",
                "寶可錶改為＋，登記的道具改為Y；", "Y不再詢問聯合房間。",
                "ZL（鍵盤Q）：上一個應用程式；在野外ZL", "不再當作A鍵。寶可夢應用程式顯示彩色。",
                "在觸控選單（三條橫線）中：重新啟動遊戲，", "直接回到上次的存檔。之後的進度會遺失。" } },
        };
    }
}
#endif
