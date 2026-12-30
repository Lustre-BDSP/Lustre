// PC platform layer: what Lustre says about a game that is not whole, and about a phone that cannot convert it, in the game's nine languages. Before the game runs its own language is not
// known, so this is the system's. Pure data and picking.
// MADE BY US AND NOT READ BY NATIVE SPEAKERS: corrections are welcome, one line here is one language.
using System.Collections.Generic;
using System.Globalization;

namespace PcPlatform
{
    public static class PcCopyWords
    {
        /// <summary>The place of a language in the lists (UnityEngine.SystemLanguage's name for it); -1 English.</summary>
        public static int Index(string system) => system switch
        {
            "Japanese" => 0, "French" => 1, "Italian" => 2, "German" => 3, "Spanish" => 4, "Korean" => 5, "Chinese" => 6, "ChineseSimplified" => 6, "ChineseTraditional" => 7, _ => -1
        };

        public static string In(int language, string english, params object[] put)
        {
            string text = language >= 0 && All.TryGetValue(english, out var words) ? words[language] : english;
            for (int i = 0; i < put.Length; i++) text = text.Replace("{" + i + "}", put[i] is int n ? Number(language, n) : put[i].ToString());
            return text;
        }

        /// <summary>The parts of the game it has to do without (PcConvert.MissingParts), for the page before it starts.</summary>
        public static string Lost(int language, List<string> parts) =>
            In(language, NotMade, parts.Count) + "\n\n" + string.Join("\n", parts.GetRange(0, System.Math.Min(6, parts.Count))) +
            (parts.Count > 6 ? "\n" + In(language, AndMore, parts.Count - 6) : "") + "\n\n" + In(language, Without);

        /// <summary>5961 as "5,961", "5.961" or "5 961".</summary>
        static string Number(int language, int n) =>
            n.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", language == 1 ? "\u00a0" : language >= 2 && language <= 4 ? "." : ",");

        public const string Missing = "Files of the game are missing ({0} of {1}). Copy the game's folder again, completely.",
            MissingInFile = "Files of the game are missing ({0} of {1}). Make the .nup file again from the complete game.",
            Damaged = "The prepared game is damaged or incomplete",
            Cannot = "A file of the game cannot be opened, so the game cannot go on:",
            Again = "Choose \"Make it again\": Lustre asks for your copy of the game and makes what is missing or damaged. Your saves and settings stay as they are. " +
                    "If this comes back, copy the game's folder again, completely.",
            MakeAgain = "Make it again", Quit = "Quit",
            OpenAgain = "Open Lustre again",
            ThenMade = "Close Lustre once and open it again: swipe it away in the app switcher, then tap its icon. It then makes what is missing or damaged from your copy of the game.",
            Checking = "Checking your prepared game...", Fine = "Nothing in your prepared game is damaged, and nothing was changed.",
            NotMade = "Files of the game that could not be prepared, even at the second try ({0}):", AndMore = "and {0} more, all named in the log",
            Without = "The game starts without them. Where it needs one of them, something can be missing or the game can stop.",
            NoThread = "This phone cannot convert the game by itself.",
            UseComputer = "One step of it needs more room in memory at once than this phone allows an app. Your copy of the game is fine. Take the files from a computer: " +
                          "Lustre there makes them from your copy of the game, and you copy them to this phone.",
            FromComputer = "Take files from a computer", GoBack = "Back";

        // Japanese, French, Italian, German, Spanish, Korean, Simplified Chinese, Traditional Chinese
        public static readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            [Missing] = new[]
            {
                "ゲームのファイルが足りません（{1}個のうち{0}個）。ゲームのフォルダーを、もう一度すべてコピーしてください。",
                "Il manque des fichiers du jeu ({0} sur {1}). Copiez de nouveau le dossier du jeu, en entier.",
                "Mancano dei file del gioco ({0} su {1}). Copia di nuovo la cartella del gioco, per intero.",
                "Es fehlen Dateien des Spiels ({0} von {1}). Kopiere den Ordner des Spiels noch einmal, und zwar vollständig.",
                "Faltan archivos del juego ({0} de {1}). Copia otra vez la carpeta del juego, completa.",
                "게임 파일이 부족합니다({1}개 중 {0}개). 게임 폴더를 처음부터 끝까지 다시 복사해 주세요.",
                "缺少游戏文件（共{1}个，缺{0}个）。请重新完整复制游戏文件夹。",
                "缺少遊戲檔案（共{1}個，缺{0}個）。請重新完整複製遊戲資料夾。",
            },
            [MissingInFile] = new[]
            {
                "ゲームのファイルが足りません（{1}個のうち{0}個）。そろっているゲームから、.nupファイルを作り直してください。",
                "Il manque des fichiers du jeu ({0} sur {1}). Refaites le fichier .nup à partir du jeu complet.",
                "Mancano dei file del gioco ({0} su {1}). Crea di nuovo il file .nup dal gioco completo.",
                "Es fehlen Dateien des Spiels ({0} von {1}). Erstelle die .nup-Datei noch einmal aus dem vollständigen Spiel.",
                "Faltan archivos del juego ({0} de {1}). Crea otra vez el archivo .nup a partir del juego completo.",
                "게임 파일이 부족합니다({1}개 중 {0}개). 완전한 게임으로 .nup 파일을 다시 만들어 주세요.",
                "缺少游戏文件（共{1}个，缺{0}个）。请用完整的游戏重新制作.nup文件。",
                "缺少遊戲檔案（共{1}個，缺{0}個）。請用完整的遊戲重新製作.nup檔案。",
            },
            [Damaged] = new[]
            {
                "準備したゲームが壊れているか、足りないところがあります", "Le jeu préparé est endommagé ou incomplet", "Il gioco preparato è danneggiato o incompleto",
                "Das vorbereitete Spiel ist beschädigt oder unvollständig", "El juego preparado está dañado o incompleto", "준비된 게임이 손상되었거나 완전하지 않습니다",
                "准备好的游戏已损坏或不完整", "準備好的遊戲已損壞或不完整",
            },
            [Cannot] = new[]
            {
                "ゲームのファイルを開けないため、続けられません：", "Un fichier du jeu ne peut pas être ouvert, le jeu ne peut donc pas continuer :",
                "Un file del gioco non si può aprire, quindi il gioco non può continuare:", "Eine Datei des Spiels lässt sich nicht öffnen, deshalb kann es nicht weitergehen:",
                "No se puede abrir un archivo del juego, así que no puede continuar:", "게임 파일을 열 수 없어 계속할 수 없습니다:", "无法打开游戏文件，游戏不能继续：", "無法開啟遊戲檔案，遊戲不能繼續：",
            },
            [Again] = new[]
            {
                "「作り直す」を選ぶと、Lustreがあなたのゲームのコピーをたずね、足りないものや壊れたものを作ります。セーブデータと設定はそのまま残ります。また同じことが起きるときは、ゲームのフォルダーをもう一度すべてコピーしてください。",
                "Choisissez « Refaire » : Lustre demande votre copie du jeu et refait ce qui manque ou est endommagé. Vos sauvegardes et vos réglages restent tels quels. Si cela se reproduit, copiez de nouveau le dossier du jeu, en entier.",
                "Scegli «Rifai»: Lustre chiede la tua copia del gioco e rifà ciò che manca o è danneggiato. I salvataggi e le impostazioni restano come sono. Se succede di nuovo, copia ancora la cartella del gioco, per intero.",
                "Wähle „Neu erstellen“: Lustre fragt nach deiner Kopie des Spiels und erstellt, was fehlt oder beschädigt ist. Deine Spielstände und Einstellungen bleiben, wie sie sind. Kommt das wieder vor, kopiere den Ordner des Spiels noch einmal, und zwar vollständig.",
                "Elige «Volver a crear»: Lustre pide tu copia del juego y vuelve a crear lo que falta o está dañado. Tus partidas y ajustes se quedan como están. Si vuelve a pasar, copia otra vez la carpeta del juego, completa.",
                "\"다시 만들기\"를 선택하면 Lustre가 가지고 있는 게임 사본을 묻고, 없거나 손상된 것을 다시 만듭니다. 저장 데이터와 설정은 그대로 남습니다. 같은 일이 또 생기면 게임 폴더를 처음부터 끝까지 다시 복사해 주세요.",
                "选择“重新制作”：Lustre会询问您的游戏副本，并补上缺少或损坏的部分。存档和设置保持不变。如果再次出现，请重新完整复制游戏文件夹。",
                "選擇「重新製作」：Lustre會詢問您的遊戲副本，並補上缺少或損壞的部分。存檔和設定保持不變。如果再次出現，請重新完整複製遊戲資料夾。",
            },
            [MakeAgain] = new[] { "作り直す", "Refaire", "Rifai", "Neu erstellen", "Volver a crear", "다시 만들기", "重新制作", "重新製作" },
            [OpenAgain] = new[]
            {
                "Lustreをもう一度開く", "Rouvrir Lustre", "Riapri Lustre", "Lustre neu öffnen", "Volver a abrir Lustre", "Lustre 다시 열기", "重新打开Lustre", "重新開啟Lustre",
            },
            [ThenMade] = new[]
            {
                "Lustreを一度閉じて、もう一度開いてください。アプリの切り替え画面でLustreをスワイプして閉じ、アイコンをタップします。そのあと、足りないものや壊れたものをあなたのゲームのコピーから作ります。",
                "Fermez Lustre une fois et rouvrez-le : balayez-le dans le sélecteur d'applications, puis touchez son icône. Il refait ensuite ce qui manque ou est endommagé à partir de votre copie du jeu.",
                "Chiudi Lustre una volta e riaprilo: scorrilo via nel selettore delle app, poi tocca la sua icona. Poi rifà ciò che manca o è danneggiato dalla tua copia del gioco.",
                "Schließe Lustre einmal und öffne es wieder: Wische es in der App-Übersicht weg und tippe dann auf sein Symbol. Danach erstellt es aus deiner Kopie des Spiels, was fehlt oder beschädigt ist.",
                "Cierra Lustre una vez y vuelve a abrirlo: deslízalo fuera en el selector de aplicaciones y toca su icono. Después vuelve a crear lo que falta o está dañado a partir de tu copia del juego.",
                "Lustre를 한 번 닫았다가 다시 열어 주세요. 앱 전환 화면에서 Lustre를 밀어서 닫은 다음 아이콘을 누르세요. 그러면 없거나 손상된 것을 게임 사본으로 다시 만듭니다.",
                "请关闭Lustre一次再重新打开：在应用切换界面将它划掉，然后点按图标。之后它会用您的游戏副本补上缺少或损坏的部分。",
                "請關閉Lustre一次再重新開啟：在應用程式切換畫面將它滑掉，然後點一下圖示。之後它會用您的遊戲副本補上缺少或損壞的部分。",
            },
            [Checking] = new[]
            {
                "準備したゲームを調べています…", "Vérification de votre jeu préparé...", "Controllo del gioco preparato...", "Dein vorbereitetes Spiel wird geprüft...",
                "Comprobando tu juego preparado...", "준비된 게임을 확인하는 중...", "正在检查准备好的游戏…", "正在檢查準備好的遊戲…",
            },
            [Fine] = new[]
            {
                "準備したゲームに壊れているところはありませんでした。何も変更していません。", "Rien n'est endommagé dans votre jeu préparé, et rien n'a été modifié.",
                "Nel gioco preparato non c'è nulla di danneggiato, e non è stato modificato nulla.", "In deinem vorbereiteten Spiel ist nichts beschädigt, und es wurde nichts geändert.",
                "No hay nada dañado en tu juego preparado, y no se ha cambiado nada.", "준비된 게임에 손상된 것이 없으며, 아무것도 변경하지 않았습니다.",
                "准备好的游戏没有损坏，也没有做任何更改。", "準備好的遊戲沒有損壞，也沒有做任何變更。",
            },
            [NotMade] = new[]
            {
                "2回目でも準備できなかったゲームのファイル（{0}個）：", "Fichiers du jeu qui n'ont pas pu être préparés, même au deuxième essai ({0}) :",
                "File del gioco che non è stato possibile preparare, nemmeno al secondo tentativo ({0}):", "Dateien des Spiels, die sich auch beim zweiten Versuch nicht vorbereiten ließen ({0}):",
                "Archivos del juego que no se han podido preparar, ni siquiera al segundo intento ({0}):", "두 번째 시도에서도 준비하지 못한 게임 파일({0}개):",
                "第二次尝试后仍无法准备的游戏文件（{0}个）：", "第二次嘗試後仍無法準備的遊戲檔案（{0}個）：",
            },
            [AndMore] = new[]
            {
                "ほか{0}個（すべてログに書かれています）", "et {0} de plus, tous nommés dans le journal", "e altri {0}, tutti indicati nel log", "und {0} weitere, alle im Protokoll genannt",
                "y {0} más, todos indicados en el registro", "외 {0}개(모두 로그에 적혀 있습니다)", "以及另外{0}个，日志中有完整列表", "以及另外{0}個，記錄檔中有完整清單",
            },
            [Without] = new[]
            {
                "ゲームは、これらのファイルなしで始まります。必要な場面では、何かが欠けたり、ゲームが止まったりすることがあります。",
                "Le jeu démarre sans eux. Là où il en a besoin, quelque chose peut manquer ou le jeu peut s'arrêter.",
                "Il gioco parte senza. Dove ne ha bisogno, può mancare qualcosa o il gioco può fermarsi.",
                "Das Spiel startet ohne sie. Wo es eine davon braucht, kann etwas fehlen oder das Spiel stehen bleiben.",
                "El juego empieza sin ellos. Donde necesite alguno, puede faltar algo o el juego puede detenerse.",
                "게임은 이 파일들 없이 시작합니다. 파일이 필요한 곳에서는 무언가가 빠지거나 게임이 멈출 수 있습니다.",
                "游戏将在没有这些文件的情况下启动。需要用到它们的地方，可能会缺少内容，游戏也可能停止。",
                "遊戲將在沒有這些檔案的情況下啟動。需要用到它們的地方，可能會缺少內容，遊戲也可能停止。",
            },
            [NoThread] = new[]
            {
                "このスマートフォンだけでは、ゲームを変換できません。", "Ce téléphone ne peut pas convertir le jeu lui-même.", "Questo telefono non può convertire il gioco da solo.",
                "Dieses Handy kann das Spiel nicht selbst umwandeln.", "Este teléfono no puede convertir el juego por sí solo.", "이 휴대전화만으로는 게임을 변환할 수 없습니다.",
                "这部手机无法自行转换游戏。", "這支手機無法自行轉換遊戲。",
            },
            [UseComputer] = new[]
            {
                "途中で、この端末がアプリに許すよりも大きなメモリ領域が一度に必要になります。あなたのゲームのコピーに問題はありません。パソコンからファイルを受け取ってください。パソコンのLustreがあなたのゲームのコピーからファイルを作るので、それをこのスマートフォンにコピーします。",
                "Une étape demande plus de place en mémoire d'un seul coup que ce téléphone n'en permet à une application. Votre copie du jeu est en bon état. Prenez les fichiers d'un ordinateur : Lustre les y crée à partir de votre copie du jeu, et vous les copiez sur ce téléphone.",
                "Un passaggio richiede in una volta più spazio in memoria di quanto questo telefono ne conceda a un'app. La tua copia del gioco è a posto. Prendi i file da un computer: lì Lustre li crea dalla tua copia del gioco, e tu li copi su questo telefono.",
                "Ein Schritt braucht auf einmal mehr Platz im Speicher, als dieses Handy einer App erlaubt. Deine Kopie des Spiels ist in Ordnung. Nimm die Dateien von einem Computer: Lustre erstellt sie dort aus deiner Kopie des Spiels, und du kopierst sie auf dieses Handy.",
                "Un paso necesita de una vez más espacio en la memoria del que este teléfono permite a una aplicación. Tu copia del juego está bien. Toma los archivos de un ordenador: allí Lustre los crea a partir de tu copia del juego, y tú los copias a este teléfono.",
                "변환 중 한 단계에서 이 휴대전화가 앱에 허용하는 것보다 큰 메모리 공간이 한꺼번에 필요합니다. 가지고 있는 게임 사본에는 문제가 없습니다. 컴퓨터에서 파일을 가져오세요. 컴퓨터의 Lustre가 게임 사본으로 파일을 만들면, 그 파일을 이 휴대전화로 복사하면 됩니다.",
                "其中一步一次需要的内存空间，超过了这部手机允许应用使用的大小。您的游戏副本没有问题。请从电脑获取文件：电脑上的Lustre会用您的游戏副本制作文件，然后您把它们复制到这部手机。",
                "其中一步一次需要的記憶體空間，超過了這支手機允許應用程式使用的大小。您的遊戲副本沒有問題。請從電腦取得檔案：電腦上的Lustre會用您的遊戲副本製作檔案，然後您把它們複製到這支手機。",
            },
            [FromComputer] = new[]
            {
                "パソコンからファイルを受け取る", "Prendre les fichiers d'un ordinateur", "Prendi i file da un computer", "Dateien von einem Computer nehmen",
                "Tomar los archivos de un ordenador", "컴퓨터에서 파일 가져오기", "从电脑获取文件", "從電腦取得檔案",
            },
            [GoBack] = new[] { "もどる", "Retour", "Indietro", "Zurück", "Atrás", "뒤로", "返回", "返回" },
            [Quit] = new[] { "終了", "Quitter", "Esci", "Beenden", "Salir", "종료", "退出", "結束" },
        };
    }
}
