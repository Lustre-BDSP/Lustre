// PC platform layer: every text of a raid, in English and the game's other languages. Pure data; all lines are ours, not quotes from a game.
// MACHINE-MADE BY US AND NOT READ BY NATIVE SPEAKERS (2026-12-27): corrections are welcome, one line here is one language.
// {0} is a name the game puts in. \n is a line break (Japanese, Korean and Chinese lines are broken by hand: at most 19 full letters); the others are
// wrapped by the message window.
using System.Collections.Generic;

namespace PcPlatform
{
    public static class RaidWords
    {
        // at the tear
        public const string Start = "Start a raid", HowHard = "How strong should the raid be?", Normal = "Normal", Hard = "Hard", Back = "Back",
            Who = "Which Pokémon will fight?", NoRoom = "Your party and your Boxes are full. There is no room for the Pokémon you would catch.",
            Nobody = "None of your Pokémon can take part in a raid.", PushedOut = "The rift pushed everybody out. The tear is still open.";
        // ... with other players
        public const string WithWhom = "Who should come along?", Alone = "Computer partners", MyTeam = "My team", Everybody = "Everybody near",
            NobodyNear = "Nobody who could join is near you.", AllBusy = "The others near you are busy.", TooSoon = "You asked several times just now. Wait a moment.";
        // on the screen of the battle
        public const string Turns = "Turns left", Cheers = "Cheers", Tera = "Tera", Focus = "Focus", Ready = "ready", Full = "full", InUse = "in use",
            Wait = "Wait", Cheer = "Cheer", Attack = "Attack!", Hold = "Hold on!", Heal = "Heal!";
        // said during the battle
        public const string ShieldUpTera = "{0} put up a shield! Terastallized attacks get through it best.",
            ShieldUp = "{0} put up a shield! Attacks with full focus get through it best.",
            ShieldDown = "{0}’s shield broke!",
            ResetPlayers = "{0} wiped out every stat change on your side!",
            ResetBoss = "{0} shook off everything that held it back!",
            DrainTera = "{0} drained everybody’s Tera energy!",
            DrainFocus = "{0} broke everybody’s focus!",
            ExtraMove = "{0} is gathering strength for another move!",
            CheerAttack = "{0} cheers everybody on to attack!",
            CheerDefence = "{0} cheers everybody on to hold out!",
            CheerHeal = "{0}’s cheer gives everybody new strength!",
            Lost = "There are no turns left. The rift pushes everybody out!",
            Won = "{0} is exhausted! Now is the time to catch it.",
            Returned = "{0}’s Pokémon is back in the raid!";
        // said about a wild Terastallized Pokemon
        public const string CrystalBroke = "{0}’s crystal broke! Now it can be caught.", CrystalHolds = "It cannot be caught while its crystal holds!";

        /// <summary>In the language with this place in RiftWords' order (-1 English).</summary>
        public static string In(int index, string english) => index >= 0 && All.TryGetValue(english, out var words) ? words[index] : english;

        // Japanese in kana, Japanese with kanji, French, Italian, German, Spanish, Korean, Simplified Chinese, Traditional Chinese
        public static readonly Dictionary<string, string[]> All = new()
        {
            [Start] = new[] { "レイドを　はじめる", "レイドを　始める", "Lancer un raid", "Inizia un raid", "Raid starten", "Empezar una incursión", "레이드 시작", "开始团体战", "開始團體戰" },
            [HowHard] = new[] { "レイドの　つよさは？", "レイドの　強さは？", "Quelle difficulté pour ce raid ?", "Quanto dev’essere difficile il raid?", "Wie stark soll der Raid sein?",
                "¿Qué dificultad tendrá la incursión?", "레이드의 난이도는?", "团体战要多难？", "團體戰要多難？" },
            [Normal] = new[] { "ふつう", "普通", "Normal", "Normale", "Normal", "Normal", "보통", "普通", "普通" },
            [Hard] = new[] { "むずかしい", "難しい", "Difficile", "Difficile", "Schwer", "Difícil", "어려움", "困难", "困難" },
            [Back] = new[] { "もどる", "戻る", "Retour", "Indietro", "Zurück", "Atrás", "뒤로", "返回", "返回" },
            [Who] = new[] { "どの　ポケモンで　たたかう？", "どの　ポケモンで　戦う？", "Quel Pokémon va combattre ?", "Quale Pokémon lotterà?", "Welches Pokémon soll kämpfen?",
                "¿Qué Pokémon luchará?", "어느 포켓몬으로 싸울까?", "派哪只宝可梦上场？", "派哪隻寶可夢上場？" },
            [NoRoom] = new[] { "てもちも　ボックスも　いっぱいで\nつかまえた　ポケモンを　いれられない！", "手持ちも　ボックスも　いっぱいで\n捕まえた　ポケモンを　入れられない！",
                "Votre équipe et vos Boîtes sont pleines. Il n’y a pas de place pour le Pokémon que vous attraperiez.",
                "La squadra e i Box sono pieni. Non c’è posto per il Pokémon che cattureresti.",
                "Dein Team und deine Boxen sind voll. Für das gefangene Pokémon ist kein Platz.",
                "Tu equipo y tus Cajas están llenos. No hay sitio para el Pokémon que atraparías.",
                "지닌 포켓몬과 박스가 가득 차서\n잡은 포켓몬을 넣을 곳이 없다!", "同行和盒子都满了，\n没有地方放捉到的宝可梦！", "同行和盒子都滿了，\n沒有地方放捉到的寶可夢！" },
            [Nobody] = new[] { "レイドに　でられる　ポケモンが　いない", "レイドに　出られる　ポケモンが　いない", "Aucun de vos Pokémon ne peut participer à un raid.",
                "Nessuno dei tuoi Pokémon può partecipare a un raid.", "Keines deiner Pokémon kann an einem Raid teilnehmen.",
                "Ninguno de tus Pokémon puede participar en una incursión.", "레이드에 나갈 수 있는 포켓몬이 없다", "没有可以参加团体战的宝可梦。", "沒有可以參加團體戰的寶可夢。" },
            [PushedOut] = new[] { "さけめの　そとへ　おしだされた\nさけめは　まだ　ひらいている", "裂け目の　外へ　押し出された\n裂け目は　まだ　開いている",
                "La faille a repoussé tout le monde. Elle est toujours ouverte.", "Lo squarcio ha respinto tutti. È ancora aperto.",
                "Der Riss hat alle hinausgedrängt. Er ist noch offen.", "La grieta ha expulsado a todos. Sigue abierta.",
                "모두 균열 밖으로 밀려났다\n균열은 아직 열려 있다", "所有人都被推出了裂缝。\n裂缝依然开着。", "所有人都被推出了裂縫。\n裂縫依然開著。" },

            [WithWhom] = new[] { "だれと　いっしょに　いく？", "誰と　一緒に　行く？", "Qui doit venir avec vous ?", "Chi deve venire con te?", "Wer soll mitkommen?", "¿Quién te acompaña?",
                "누구와 함께 갈까?", "和谁一起去？", "和誰一起去？" },
            [Alone] = new[] { "コンピュータ", "コンピュータ", "Ordinateur", "Computer", "Computerpartner", "Ordenador", "컴퓨터 동료", "电脑同伴", "電腦同伴" },
            [MyTeam] = new[] { "チームの　なかま", "チームの　仲間", "Mon équipe", "La mia squadra", "Mein Team", "Mi equipo", "내 팀", "我的队伍", "我的隊伍" },
            [Everybody] = new[] { "ちかくの　みんな", "近くの　みんな", "Tous ceux à côté", "Tutti qui vicino", "Alle in der Nähe", "Todos los de cerca", "근처의 모두", "附近所有人", "附近所有人" },
            [NobodyNear] = new[] { "さんか　できる　ひとが\nちかくに　いない", "参加　できる　人が\n近くに　いない", "Personne à côté de vous ne peut participer.", "Qui vicino non c’è nessuno che possa partecipare.",
                "In deiner Nähe ist niemand, der mitmachen kann.", "No hay nadie cerca que pueda participar.", "근처에 참가할 수 있는 사람이 없다", "附近没有可以参加的人。", "附近沒有可以參加的人。" },
            [AllBusy] = new[] { "ちかくの　ひとは　いま　いそがしい", "近くの　人は　今　忙しい", "Les autres à côté de vous sont occupés.", "Gli altri qui vicino sono occupati.",
                "Die anderen in deiner Nähe sind beschäftigt.", "Los demás que están cerca están ocupados.", "근처의 다른 사람들은 지금 바쁘다", "附近的人现在都在忙。", "附近的人現在都在忙。" },
            [TooSoon] = new[] { "なんども　さそった　ばかりだ\nすこし　まって　ください", "何度も　誘った　ばかりだ\n少し　待って　ください", "Vous venez de demander plusieurs fois. Attendez un instant.",
                "Hai appena chiesto più volte. Aspetta un momento.", "Du hast eben mehrmals gefragt. Warte einen Moment.", "Acabas de preguntar varias veces. Espera un momento.",
                "방금 여러 번 물어봤다\n조금만 기다려 주세요", "你刚刚问了好几次。\n请稍等一下。", "你剛剛問了好幾次。\n請稍等一下。" },

            [Turns] = new[] { "のこりターン", "残りターン", "Tours restants", "Turni rimasti", "Runden übrig", "Turnos restantes", "남은 턴", "剩余回合", "剩餘回合" },
            [Cheers] = new[] { "おうえん", "応援", "Encouragements", "Incitamenti", "Anfeuern", "Ánimos", "응원", "声援", "聲援" },
            [Tera] = new[] { "テラスタル", "テラスタル", "Téra", "Tera", "Tera", "Tera", "테라스탈", "太晶", "太晶" },
            [Focus] = new[] { "しゅうちゅう", "集中", "Concentration", "Concentrazione", "Fokus", "Concentración", "집중", "专注", "專注" },
            [Ready] = new[] { "つかえる", "使える", "prête", "pronto", "bereit", "listo", "가능", "可用", "可用" },
            [Full] = new[] { "さいだい", "最大", "au maximum", "al massimo", "voll", "al máximo", "최대", "全满", "全滿" },
            [InUse] = new[] { "はつどうちゅう", "発動中", "en cours", "in uso", "aktiv", "en uso", "사용 중", "使用中", "使用中" },
            [Wait] = new[] { "まつ", "待つ", "Attendre", "Attendi", "Warten", "Esperar", "기다린다", "等待", "等待" },
            [Cheer] = new[] { "おうえん", "応援", "Encourager", "Incita", "Anfeuern", "Animar", "응원", "声援", "聲援" },
            [Attack] = new[] { "せめろ！", "攻めろ！", "À l’attaque !", "All’attacco!", "Angriff!", "¡Al ataque!", "공격!", "进攻！", "進攻！" },
            [Hold] = new[] { "たえろ！", "耐えろ！", "Tenez bon !", "Resistete!", "Haltet durch!", "¡Resistid!", "버텨라!", "坚持住！", "堅持住！" },
            [Heal] = new[] { "げんきに！", "元気に！", "Soignez-vous !", "Curatevi!", "Erholt euch!", "¡Recuperaos!", "힘내라!", "恢复！", "恢復！" },

            [ShieldUpTera] = new[] { "{0}は　シールドを　はった！\nテラスタルの　こうげきが　よく　とおる", "{0}は　シールドを　張った！\nテラスタルした　攻撃が　よく　通る",
                "{0} déploie un bouclier ! Les attaques Téracristallisées le traversent le mieux.", "{0} ha creato uno scudo! Gli attacchi teracristallizzati lo attraversano meglio.",
                "{0} errichtet einen Schild! Terakristallisierte Angriffe durchdringen ihn am besten.", "¡{0} ha creado un escudo! Los ataques teracristalizados lo atraviesan mejor.",
                "{0}은(는) 실드를 펼쳤다!\n테라스탈한 공격이 잘 통한다", "{0}张开了护盾！\n太晶化后的攻击更容易穿透。", "{0}張開了護盾！\n太晶化後的攻擊更容易穿透。" },
            [ShieldUp] = new[] { "{0}は　シールドを　はった！\nしゅうちゅうすれば　よく　とおる", "{0}は　シールドを　張った！\n集中した　攻撃が　よく　通る",
                "{0} déploie un bouclier ! Une concentration maximale aide à le traverser.", "{0} ha creato uno scudo! Con la massima concentrazione lo si attraversa meglio.",
                "{0} errichtet einen Schild! Mit vollem Fokus durchdringt man ihn am besten.", "¡{0} ha creado un escudo! Con la máxima concentración se atraviesa mejor.",
                "{0}은(는) 실드를 펼쳤다!\n집중한 공격이 잘 통한다", "{0}张开了护盾！\n全神贯注的攻击更容易穿透。", "{0}張開了護盾！\n全神貫注的攻擊更容易穿透。" },
            [ShieldDown] = new[] { "{0}の\nシールドが　こわれた！", "{0}の\nシールドが　壊れた！", "Le bouclier de {0} est brisé !", "Lo scudo di {0} si è infranto!", "Der Schild von {0} ist zerbrochen!",
                "¡El escudo de {0} se ha roto!", "{0}의\n실드가 깨졌다!", "{0}的护盾碎了！", "{0}的護盾碎了！" },
            [ResetPlayers] = new[] { "{0}は　みかたの\nのうりょくへんかを　けしさった！", "{0}は　味方の\n能力変化を　消し去った！", "{0} annule tous les changements de stats de votre camp !",
                "{0} ha annullato tutte le modifiche alle statistiche della tua squadra!", "{0} hebt alle Statusveränderungen eurer Seite auf!",
                "¡{0} ha anulado todos los cambios de características de tu bando!", "{0}은(는) 우리 편의\n능력 변화를 없앴다!", "{0}消除了\n我方所有的能力变化！", "{0}消除了\n我方所有的能力變化！" },
            [ResetBoss] = new[] { "{0}は　じぶんを　しばるものを\nすべて　ふりはらった！", "{0}は　自分を　縛るものを\nすべて　振り払った！", "{0} se débarrasse de tout ce qui l’entravait !",
                "{0} si è liberato di tutto ciò che lo ostacolava!", "{0} schüttelt alles ab, was es behindert hat!", "¡{0} se ha librado de todo lo que le estorbaba!",
                "{0}은(는) 자신을 묶던 것을\n모두 떨쳐 냈다!", "{0}摆脱了\n束缚它的一切！", "{0}擺脫了\n束縛它的一切！" },
            [DrainTera] = new[] { "{0}は　みんなの\nテラスタルの　ちからを　すいとった！", "{0}は　みんなの\nテラスタルの　力を　吸い取った！", "{0} absorbe l’énergie Téracristal de tout le monde !",
                "{0} ha assorbito l’energia Teracristal di tutti!", "{0} entzieht allen die Tera-Energie!", "¡{0} ha absorbido la energía Teracristal de todos!",
                "{0}은(는) 모두의\n테라스탈 에너지를 빼앗았다!", "{0}吸走了\n大家的太晶能量！", "{0}吸走了\n大家的太晶能量！" },
            [DrainFocus] = new[] { "{0}は　みんなの\nしゅうちゅうを　みだした！", "{0}は　みんなの\n集中を　乱した！", "{0} brise la concentration de tout le monde !", "{0} ha spezzato la concentrazione di tutti!",
                "{0} stört den Fokus von allen!", "¡{0} ha roto la concentración de todos!", "{0}은(는) 모두의\n집중을 흩트렸다!", "{0}打断了\n大家的专注！", "{0}打斷了\n大家的專注！" },
            [ExtraMove] = new[] { "{0}は　ちからを　ためて\nもういちど　うごこうとしている！", "{0}は　力を　溜めて\nもう一度　動こうとしている！", "{0} rassemble ses forces pour une autre attaque !",
                "{0} raduna le forze per un’altra mossa!", "{0} sammelt Kraft für eine weitere Attacke!", "¡{0} reúne fuerzas para otro movimiento!",
                "{0}은(는) 힘을 모아\n한 번 더 움직이려 한다!", "{0}正在积蓄力量，\n准备再次出招！", "{0}正在積蓄力量，\n準備再次出招！" },
            [CheerAttack] = new[] { "{0}の　おうえんで\nみんなの　こうげきが　つよくなった！", "{0}の　応援で\nみんなの　攻撃が　強くなった！", "{0} encourage tout le monde à attaquer !",
                "{0} incita tutti ad attaccare!", "{0} feuert alle zum Angriff an!", "¡{0} anima a todos a atacar!", "{0}의 응원으로\n모두의 공격이 강해졌다!", "{0}的声援\n让大家的攻击变强了！", "{0}的聲援\n讓大家的攻擊變強了！" },
            [CheerDefence] = new[] { "{0}の　おうえんで\nみんなの　まもりが　かたくなった！", "{0}の　応援で\nみんなの　守りが　固くなった！", "{0} encourage tout le monde à tenir bon !",
                "{0} incita tutti a resistere!", "{0} feuert alle zum Durchhalten an!", "¡{0} anima a todos a resistir!", "{0}의 응원으로\n모두의 방어가 단단해졌다!", "{0}的声援\n让大家的防守变强了！", "{0}的聲援\n讓大家的防守變強了！" },
            [CheerHeal] = new[] { "{0}の　おうえんで\nみんなが　げんきに　なった！", "{0}の　応援で\nみんなが　元気に　なった！", "Les encouragements de {0} redonnent des forces à tout le monde !",
                "L’incitamento di {0} ridà forza a tutti!", "Das Anfeuern von {0} gibt allen neue Kraft!", "¡Los ánimos de {0} dan nuevas fuerzas a todos!",
                "{0}의 응원으로\n모두 기운을 되찾았다!", "{0}的声援\n让大家恢复了力气！", "{0}的聲援\n讓大家恢復了力氣！" },
            [Lost] = new[] { "のこりの　ターンが　なくなった！\nさけめの　そとへ　おしだされる！", "残りの　ターンが　なくなった！\n裂け目の　外へ　押し出される！",
                "Il ne reste plus de tours. La faille repousse tout le monde !", "Non ci sono più turni. Lo squarcio respinge tutti!", "Es sind keine Runden mehr übrig. Der Riss drängt alle hinaus!",
                "No quedan turnos. ¡La grieta expulsa a todos!", "남은 턴이 없다!\n균열 밖으로 밀려난다!", "回合用完了！\n所有人都被推出裂缝！", "回合用完了！\n所有人都被推出裂縫！" },
            [Won] = new[] { "{0}は　つかれきっている！\nつかまえるなら　いまだ！", "{0}は　疲れ切っている！\n捕まえるなら　今だ！", "{0} est à bout de forces ! C’est le moment de l’attraper.",
                "{0} è allo stremo! È il momento di catturarlo.", "{0} ist erschöpft! Jetzt lässt es sich fangen.", "¡{0} está sin fuerzas! Es el momento de atraparlo.",
                "{0}은(는) 지쳐 있다!\n잡으려면 지금이다!", "{0}已经筋疲力尽！\n现在正是捕捉的好时机！", "{0}已經筋疲力盡！\n現在正是捕捉的好時機！" },
            [Returned] = new[] { "{0}の　ポケモンが\nレイドに　もどってきた！", "{0}の　ポケモンが\nレイドに　戻ってきた！", "Le Pokémon de {0} est de retour dans le raid !", "Il Pokémon di {0} è tornato nel raid!",
                "Das Pokémon von {0} ist zurück im Raid!", "¡El Pokémon de {0} ha vuelto a la incursión!", "{0}의 포켓몬이\n레이드에 돌아왔다!", "{0}的宝可梦\n回到了团体战！", "{0}的寶可夢\n回到了團體戰！" },
            [CrystalBroke] = new[] { "{0}の　けっしょうが\nくだけた！　いまなら　つかまる！", "{0}の　結晶が\n砕けた！　今なら　捕まる！",
                "Le cristal de {0} s’est brisé ! Vous pouvez maintenant l’attraper.", "Il cristallo di {0} si è infranto! Ora puoi catturarlo.",
                "Der Kristall von {0} ist zerbrochen! Jetzt lässt es sich fangen.", "¡El cristal de {0} se ha roto! Ahora puedes atraparlo.",
                "{0}의 결정이 깨졌다!\n이제 잡을 수 있다!", "{0}的结晶碎了！\n现在可以捕捉了！", "{0}的結晶碎了！\n現在可以捕捉了！" },
            [CrystalHolds] = new[] { "けっしょうが　くだけるまで\nつかまえられない！", "結晶が　砕けるまで\n捕まえられない！",
                "Impossible de l’attraper tant que son cristal tient !", "Non puoi catturarlo finché il suo cristallo resiste!",
                "Es lässt sich nicht fangen, solange sein Kristall hält!", "¡No puedes atraparlo mientras aguante su cristal!",
                "결정이 깨질 때까지는\n잡을 수 없다!", "结晶碎裂之前\n无法捕捉！", "結晶碎裂之前\n無法捕捉！" },
        };
    }
}
