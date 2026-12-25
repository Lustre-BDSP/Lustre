// PC platform layer: the two people who help with National Dex forms.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string,object>;
using static PcConvert.NatDexScripts;

namespace PcConvert
{
    // Both are additions of this port; neither is in the source games:
    //   Floaroma Town's flower shop: the clerk who trades Stickers for Berries also sells Oricorio's four Nectars (the later games
    //   have them grow among flowers). The shop is NatDexItems.NectarShop, at the item table's price.
    //   The player's mother at home trims a Furfrou, free of charge. She offers it when an ordinary visit is over (after her rest) and a
    //   Furfrou is in the party, and only once the player has met her in the Super Contest Hall, where the game first shows that she
    //   is known from the shows (work 57, set at the end of that scene). Everything else she says and does is as before. A trim stays
    //   until it is changed (in X and Y it grew out after five days).
    // The names of the trims and "buy" are the game's own lines; her new lines are ours.
    internal static class NatDexFormPeople
    {
        const int Furfrou = 676, Trims = 10, ContestScene = 57;
        const string Shop = "t03r0101", ShopMenu = "ev_t03r0101_shop_re", ShopTrade = "ev_t03r0101_shop_buy", Nectar = "ev_t03r0101_natdex_nectar";
        const string Home = "t01r0201", Visit = "ev_t01r0201_mama_heal_10", Rest = "ev_t01r0201_mama_heal", Label = "ev_t01r0201_mama_natdex_";
        const string Options = "dp_options", Quit = "dp_options%DP_options_259", Buy = "natdex_buy", Trim = "natdex_trim_";
        const string Table = "dp_scenario1", Line = "natdex-msg_t01r0201_mama_", Greeting = "23-msg_t01r0201_mama_18";
        static readonly string[] Languages = { "english", "french", "german", "italian", "spanish", "jpn", "jpn_kanji", "korean", "simp_chinese", "trad_chinese" };
        // '\n' a new line, '\f' a new page; {F} Furfrou (each language's own name). In the order of Languages.
        static readonly Dictionary<string,string[]> Text = new() {
            ["offer"] = new[] {
                "Oh, your {F} could use a trim!\nI know what looks good on a stage.\fShall I give it a new look, dear?",
                "Oh, ton {F} aurait besoin d'une coupe !\nJe sais ce qui fait de l'effet sur scène.\fJe lui fais un nouveau look, mon trésor ?",
                "Dein {F} braucht einen neuen Schnitt!\nIch weiß, was auf der Bühne gut aussieht.\fSoll ich ihm einen neuen Look geben, Schatz?",
                "Oh, il tuo {F} avrebbe bisogno di una spuntata!\nSo bene cosa fa figura sul palco.\fGli faccio un nuovo look, tesoro?",
                "¡Oh, a tu {F} le vendría bien un corte!\nSé muy bien qué luce en un escenario.\f¿Le hago un nuevo look, cielo?",
                "あら {F}の けが のびているわね。\nステージで はえる カットなら まかせて。\fおかあさんが ととのえて あげましょうか?",
                "あら {F}の 毛が 伸びているわね。\nステージで 映える カットなら 任せて。\fお母さんが 整えて あげましょうか?",
                "어머, {F}의 털이 자랐구나.\n무대에서 돋보이는 커트라면 맡겨 두렴.\f엄마가 다듬어 줄까?",
                "哎呀，{F}的毛长长了呢。\n什么造型在舞台上好看，妈妈最清楚了。\f要妈妈帮它修剪一下吗？",
                "哎呀，{F}的毛長長了呢。\n什麼造型在舞台上好看，媽媽最清楚了。\f要媽媽幫牠修剪一下嗎？",
            },
            ["which"] = new[] {
                "Which look shall it be?",
                "Quel look veux-tu ?",
                "Welcher Look soll es sein?",
                "Quale look facciamo?",
                "¿Qué look le hacemos?",
                "どの すがたに しましょうか?",
                "どの 姿に しましょうか?",
                "어떤 모습으로 할까?",
                "要哪种造型呢？",
                "要哪種造型呢？",
            },
            ["other"] = new[] {
                "That's not a {F}, dear!",
                "Ce n'est pas un {F}, mon trésor !",
                "Das ist doch kein {F}, Schatz!",
                "Ma quello non è un {F}, tesoro!",
                "¡Pero si ese no es un {F}, cielo!",
                "あら その こは {F}じゃ ないわよ。",
                "あら その子は {F}じゃ ないわよ。",
                "어머, 그 애는 {F}가 아니잖니.",
                "哎呀，那可不是{F}呀。",
                "哎呀，那可不是{F}呀。",
            },
            ["same"] = new[] {
                "But it already has that look, dear!",
                "Mais il a déjà ce look, mon trésor !",
                "Aber den Look hat es doch schon, Schatz!",
                "Ma ha già questo look, tesoro!",
                "¡Pero si ya lleva ese look, cielo!",
                "あら もう その すがたよ。",
                "あら もう その 姿よ。",
                "어머, 벌써 그 모습이잖니.",
                "哎呀，它已经是这个造型了呀。",
                "哎呀，牠已經是這個造型了呀。",
            },
            ["done"] = new[] {
                "There! Doesn't it look wonderful?",
                "Et voilà ! N'est-il pas magnifique ?",
                "So! Sieht es nicht wunderbar aus?",
                "Ecco fatto! Non è uno splendore?",
                "¡Listo! ¿A que ha quedado precioso?",
                "はい できた!\nとっても すてきに なったわね。",
                "はい できた!\nとっても 素敵に なったわね。",
                "자, 다 됐다!\n아주 멋있어졌구나.",
                "好了，完成！\n变得真漂亮呢。",
                "好了，完成！\n變得真漂亮呢。",
            },
            ["bye"] = new[] {
                "All right, dear. Just ask me any time.",
                "D'accord, mon trésor. Demande-moi quand tu veux.",
                "Na gut, Schatz. Frag mich einfach jederzeit.",
                "Va bene, tesoro. Chiedimelo quando vuoi.",
                "Muy bien, cielo. Pídemelo cuando quieras.",
                "わかったわ。\nまた いつでも いってね。",
                "わかったわ。\nまた いつでも 言ってね。",
                "그래, 알았다.\n언제든지 말하렴.",
                "好的。\n什么时候想剪都可以跟妈妈说。",
                "好的。\n什麼時候想剪都可以跟媽媽說。",
            },
        };

        internal static void Apply(string lumi,string output,bool nectar,bool furfrou)
        {
            if (!nectar && !furfrou) return;
            MegaImport.Rewrite(Staged(lumi,output,"Dpr/ev_script"),output,"Dpr/ev_script",new[]{Shop,Home},data=>{
                nectar = nectar && FlowerShop(new Script(data[Shop]));
                furfrou = furfrou && Mother(new Script(data[Home]));
            });
            if (nectar || furfrou) Lines(lumi,output,furfrou);
            if (furfrou)            // (her name on the window: a list of the lines each speaker says)
                MegaImport.Rewrite(Staged(lumi,output,NatDexImport.Catalog),output,NatDexImport.Catalog,new[]{"MsgWindowData"},data=>{
                    foreach (var sheet in data["MsgWindowData"].Values.OfType<List<object>>())
                    {
                        var hers = sheet.OfType<Row>().FirstOrDefault(r=>r.TryGetValue("label",out var l) && (string)l==Greeting);
                        if (hers==null) continue;
                        foreach (string key in Text.Keys)
                            if (!sheet.Cast<Row>().Any(r=>(string)r["label"]==Line+key)) sheet.Add(new Row(hers) { ["label"]=Line+key });
                    }
                });
        }

        sealed class Script
        {
            readonly List<object> strings, scripts;
            internal Script(Row place) { strings = (List<object>)place["StrList"]; scripts = (List<object>)place["Scripts"]; }
            internal Row S(string text)
            {
                int i = strings.IndexOf(text);
                if (i<0) { strings.Add(text); i = strings.Count-1; }
                return Arg(5,i);
            }
            internal string Read(object command,int i) => (List<object>)((Row)command)["Arg"] is var args && i<args.Count && Type(args,i)==5
                ? (string)strings[Data(args,i)] : null;
            internal List<object> this[string label] => (List<object>)scripts.Cast<Row>().FirstOrDefault(s=>(string)s["Label"]==label)?["Commands"];
            internal void Add(string label,IEnumerable<Row> commands) =>
                scripts.Add(new Row { ["Label"]=label, ["Commands"]=commands.Cast<object>().ToList() });
        }

        static int Id(object command) => Data((List<object>)((Row)command)["Arg"],0);

        // Her menu gets "buy" between "Trade" and "Quit". False when it is not the menu this expects (nothing is changed then).
        static bool FlowerShop(Script at)
        {
            // _CASE_JUMP 37 (answer, script), _ADD_CUSTUM_WIN_LABEL 821 (text, answer), _SHOP_OPEN_FIXED 921 (shop), _SHOP_OPEN_FLOWER 924
            var menu = at[ShopMenu]; var trade = at[ShopTrade];
            if (menu==null || trade==null || at[Nectar]!=null) return false;
            int first = menu.FindIndex(c=>Id(c)==821), jump = menu.FindIndex(c=>Id(c)==37);
            if (first<0 || jump<first || !trade.Any(c=>Id(c)==924)) return false;
            menu.Insert(jump,Cmd(37,F(3),at.S(Nectar)));
            menu.Insert(first+1,Cmd(821,at.S(Options+"%"+Buy),F(3)));
            at.Add(Nectar,trade.Cast<Row>().Select(c=>Id(c)==924 ? Cmd(921,F(NatDexItems.NectarShop)) : new Row(c)));
            return true;
        }

        // The ordinary visit is: rest (_CALL 28), _TALK_OBJ_END 153, _END 3. The offer goes between the rest and the end. False when it
        // is anything else (nothing is changed then).
        static bool Mother(Script at)
        {
            var visit = at[Visit];
            if (visit is not { Count: 3 } || Id(visit[0])!=28 || at.Read(visit[0],1)!=Rest || Id(visit[1])!=153 || Id(visit[2])!=3) return false;
            // The scripts' scratch works: the Pokemon's slot and Box (-1: the party), an answer.
            Row slot = W(238), box = W(239), answer = W(246), other = W(247);
            // _JUMP 24, _IFVAL_JUMP 32, _LDVAL 60, _TALKMSG 70, _TALK_CLOSE 81, _YES_NO_WIN 96, _POKELIST_SET_PROC 264,
            // _POKELIST_GET_RESULT 267, the fade 283 / 284 and its wait 784, _ADD_CUSTUM_WIN_LABEL 821, _OPEN_CUSTUM_WIN 822,
            // _TEMOTI_BOX_MONSNO 995, _TEMOTI_POKE_CHK_NUM 1041, _TEMOTI_POKE_CHK_GET_POS 1141; Luminescent's own 1237 (form of) and
            // 1248 (change form)
            Row Say(string key) => Cmd(70,at.S(Table+"%"+Line+key));
            Row If(Row work,string test,Row value,string label) => Cmd(32,work,at.S(test),value,at.S(Label+label));
            Row Go(string label) => Cmd(24,at.S(Label+label));
            void Add(string label,params Row[] commands) => at.Add(Label+label,commands);
            visit.InsertRange(1,new object[]{ If(W(ContestScene),"EQ",F(0),"end"), Cmd(1141,slot,F(Furfrou)), If(slot,"NE",F(-1),"offer") });
            Add("offer",Say("offer"),Cmd(96,answer),If(answer,"NE",F(0),"bye"),
                Cmd(60,box,F(-1)),Cmd(1041,answer,F(Furfrou)),If(answer,"EQ",F(1),"which"),
                Cmd(81),Cmd(264,F(2)),Cmd(267,slot,box),If(slot,"EQ",F(-1),"bye"),
                Cmd(995,slot,box,answer),If(answer,"NE",F(Furfrou),"other"),Go("which"));
            Add("which",new[]{Say("which")}.Concat(Enumerable.Range(1,Trims-1).Append(0).Select(f=>Cmd(821,at.S(Options+"%"+Trim+f),F(f))))
                .Concat(new[]{ Cmd(821,at.S(Quit),F(Trims)), Cmd(822,answer), If(answer,"EQ",F(Trims),"bye"),
                    Cmd(1237,slot,box,other), If(answer,"EQ",other,"same"), Cmd(81),
                    Cmd(283,at.S("SCR_WIPE_DIV"),F(3)), Cmd(784), Cmd(1248,slot,box,answer), Cmd(284,at.S("SCR_WIPE_DIV"),F(3)), Cmd(784),
                    Say("done"), Go("close") }).ToArray());
            foreach (string key in new[]{"other","same","bye"}) Add(key,Say(key),Go("close"));
            Add("close",Cmd(78),Cmd(81),Go("end"));             // _LAST_KEYWAIT 78
            Add("end",Cmd(153),Cmd(3));
            return true;
        }

        static void Lines(string lumi,string output,bool furfrou)
        {
            string Source(string path) => File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",path)) ? output : lumi;
            static string Words(Row entry) => string.Concat(((List<object>)entry["wordDataArray"]).Cast<Row>().Select(w=>(string)w["str"]));
            var species = new Dictionary<string,string>();
            var trims = new Dictionary<string,Row[]>();
            if (furfrou)
                foreach (var row in NatDexEncounters.Read(Source("Message/common_msbt"),"Message/common_msbt"))
                {
                    if (!row.TryGetValue("m_Name",out var n) || Languages.FirstOrDefault(l=>((string)n).StartsWith(l+"_ss_",StringComparison.Ordinal)) is not { } language) continue;
                    var rows = ((List<object>)row.GetValueOrDefault("labelDataArray") ?? new()).Cast<Row>();
                    if ((string)n==language+"_ss_monsname") species[language] = Words(rows.First(r=>(string)r["labelName"]=="MONSNAME_"+Furfrou));
                    if ((string)n==language+"_ss_zkn_form")
                    {
                        var by = rows.GroupBy(r=>(string)r["labelName"]).ToDictionary(g=>g.Key,g=>g.First());
                        trims[language] = Enumerable.Range(0,Trims).Select(f=>by[$"ZKN_FORM_{Furfrou}_{f:D3}"]).ToArray();
                    }
                }
            for (int l=0; l<Languages.Length; l++)
            {
                string language = Languages[l], path = "Message/"+language, prefix = language+"_";
                MegaImport.Rewrite(Source(path),output,path,new[]{prefix+Table,prefix+Options,prefix+"ss_fld_shop"},data=>{
                    List<object> Rows(string table) => (List<object>)data[prefix+table]["labelDataArray"];
                    // (a new row at the end; or in place of the one an earlier import wrote)
                    static void Put(List<object> rows,string label,Row like)
                    {
                        int at = rows.FindIndex(r=>(string)((Row)r)["labelName"]==label);
                        int index = at<0 ? rows.Cast<Row>().Max(r=>Convert.ToInt32(r["labelIndex"]))+1 : Convert.ToInt32(((Row)rows[at])["labelIndex"]);
                        var entry = new Row(like) { ["labelName"]=label, ["labelIndex"]=index, ["arrayIndex"]=at<0 ? rows.Count : at };
                        if (at<0) rows.Add(entry); else rows[at] = entry;
                    }
                    Put(Rows(Options),Buy,Rows("ss_fld_shop").Cast<Row>().First(r=>(string)r["labelName"]=="SS_fld_shop_197"));
                    if (!furfrou) return;
                    for (int f=0; f<Trims; f++) Put(Rows(Options),Trim+f,trims[language][f]);
                    var talk = Rows(Table);
                    double width = MegaMessages.AverageWidth(talk.Cast<Row>());
                    // (her own greeting, for the window's size and her name on it)
                    var template = talk.Cast<Row>().First(r=>(string)r["labelName"]==Greeting);
                    foreach (var (key,text) in Text) Put(talk,Line+key,Entry(template,0,Line+key,text[l].Replace("{F}",species[language]),width));
                });
            }
        }
    }
}
