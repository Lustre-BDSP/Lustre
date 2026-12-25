// PC platform layer: where the National Dex's evolution items are found in the game's own scripts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string,object>;

namespace PcConvert
{
    // The items no shop sells (the shops are
    // NatDexItems.Shops). Each piece only when its item is in the game (NatDexItems.Gives):
    //   Iron Island B2F ball ev_fld_item_130 (an Ultra Ball) -> Metal Alloy; Old Chateau balls ev_fld_item_140 / 141
    //   (Old Gateau) -> Unremarkable Teacup / Chipped Pot; Old Chateau hidden ev_hide_item_108 (Honey) -> Masterpiece Teacup.
    //   Celestic Town's old man (ev_t05_oldman1, a talk-only line until now; Scarlet/Violet: a man in Zapapico trades 10
    //   Bronzor Fragments / Sinistea Chips): a Bronzor in the party -> Auspicious Armor, a Sinistea -> Malicious Armor (one
    //   version here, so both), again whenever the bag has none. His own line stays and a hint follows it. The new lines are
    //   ours, in 10 languages; each language's Pokemon names come from its own name table.
    // The script commands copy the game's own patterns (the item fanfare and "You obtained" line of its item gifts).
    internal static class NatDexScripts
    {
        const int Bronzor = 436, Sinistea = 854, Charcadet = 935, Auspicious = 2344, Malicious = 1861;
        // EvCmdID: _END 3, _IFVAL_JUMP 32, _LDVAL 60, _TALKMSG 70, _TALK_CLOSE 81, _EASY_OBJ_MSG 84, _ME_PLAY 115,
        // _ME_WAIT 116, _TALK_OBJ_START 151, _TALK_OBJ_END 153, _FLD_ITEM_EVENT 187, _ADD_ITEM 189, _ITEM_CHK 192,
        // _ITEM_NAME 310, _PARTY_MONSNO_CHECK 696. Work 234 holds a hidden item; 246 / 247 are the scripts' scratch works.
        const int HiddenItem = 234, Work = 246, Work2 = 247;
        static readonly Dictionary<string,(int old,int item)> Swaps = new() {
            ["ev_fld_item_130"] = (2,2482), ["ev_fld_item_140"] = (54,2403), ["ev_fld_item_141"] = (54,1254),
            ["ev_hide_item_108"] = (94,2404)
        };
        const string Table = "dp_scenario2", Label = "natdex-msg_t05_oldman1_armor_", Own = "ev_t05_oldman1";
        // '\n' a new line, '\f' a new page; {B} Bronzor, {S} Sinistea, {C} Charcadet (each language's own name).
        static readonly Dictionary<string,Dictionary<string,string>> Text = new() {
            ["hint"] = new() {
                ["english"] = "This town's old tales tell of armor\nonce offered at the shrine.\fShow me a {B} or a {S},\nand I may part with some.",
                ["french"] = "Les vieux récits de la ville parlent d'armures\nautrefois offertes au sanctuaire.\fMontre-moi un {B} ou un {S},\net je t'en confierai une.",
                ["german"] = "Alte Sagen dieser Stadt erzählen von Rüstungen,\ndie einst dem Schrein geweiht wurden.\fZeig mir ein {B} oder ein {S},\ndann überlasse ich dir eine.",
                ["italian"] = "Le antiche storie del paese parlano di armature\nofferte un tempo al santuario.\fMostrami un {B} o un {S}\ne te ne darò una.",
                ["spanish"] = "Las viejas historias del pueblo hablan de armaduras\nofrecidas antaño al santuario.\fMuéstrame un {B} o un {S}\ny te daré una.",
                ["jpn"] = "この まちの むかしばなしに\nほこらに ささげられた よろいの はなしが ある。\f{B}か {S}を みせてくれたら\nひとつ わけて あげよう。",
                ["jpn_kanji"] = "この 町の 昔話に\n祠に 捧げられた 鎧の 話が ある。\f{B}か {S}を 見せてくれたら\nひとつ 分けて あげよう。",
                ["korean"] = "이 마을의 옛이야기에는\n사당에 바쳐진 갑옷 이야기가 있단다.\f{B}나 {S}를 보여 주면\n하나 나눠 주마.",
                ["simp_chinese"] = "这座小镇的古老传说里，\n有献给祠堂的铠甲的故事。\f给我看看{B}或{S}，\n我就分你一件吧。",
                ["trad_chinese"] = "這座小鎮的古老傳說裡，\n有獻給祠堂的鎧甲的故事。\f給我看看{B}或{S}，\n我就分你一件吧。",
            },
            ["bronzor"] = new() {
                ["english"] = "Oh! That {B} shines like an ancient mirror.\nTake this armor of good fortune.",
                ["french"] = "Oh ! Ce {B} brille comme un miroir antique.\nPrends cette armure porte-bonheur.",
                ["german"] = "Oh! Dein {B} glänzt wie ein alter Spiegel.\nNimm diese Glücksrüstung.",
                ["italian"] = "Oh! Il tuo {B} brilla come un antico specchio.\nPrendi questa armatura portafortuna.",
                ["spanish"] = "¡Oh! Tu {B} brilla como un espejo antiguo.\nToma esta armadura de la buena suerte.",
                ["jpn"] = "おお! その {B} こだいの かがみの ようだ。\nこの えんぎの よい よろいを もっていきなさい。",
                ["jpn_kanji"] = "おお! その {B} 古代の 鏡の ようだ。\nこの 縁起の よい 鎧を 持っていきなさい。",
                ["korean"] = "오오! 그 {B}, 고대의 거울 같구나.\n이 길한 갑옷을 가져가렴.",
                ["simp_chinese"] = "哦！这只{B}就像古代的铜镜一样。\n拿上这件吉祥的铠甲吧。",
                ["trad_chinese"] = "哦！這隻{B}就像古代的銅鏡一樣。\n拿上這件吉祥的鎧甲吧。",
            },
            ["sinistea"] = new() {
                ["english"] = "Oh! That {S} carries an old grudge...\nThis cursed armor should suit it.",
                ["french"] = "Oh ! Ce {S} porte une vieille rancune...\nCette armure maudite lui ira bien.",
                ["german"] = "Oh! Dein {S} hegt einen alten Groll ...\nDiese verfluchte Rüstung passt dazu.",
                ["italian"] = "Oh! Il tuo {S} cova un antico rancore...\nQuesta armatura maledetta fa per lui.",
                ["spanish"] = "¡Oh! Tu {S} guarda un viejo rencor...\nEsta armadura maldita le irá bien.",
                ["jpn"] = "おお! その {S} ふるい うらみを かんじる……\nこの のろいの よろいが にあうだろう。",
                ["jpn_kanji"] = "おお! その {S} 古い 恨みを 感じる……\nこの 呪いの 鎧が 似合うだろう。",
                ["korean"] = "오오! 그 {S}, 오래된 원한이 느껴지는구나……\n이 저주받은 갑옷이 어울리겠지.",
                ["simp_chinese"] = "哦！这只{S}带着古老的怨念……\n这件诅咒的铠甲很适合它。",
                ["trad_chinese"] = "哦！這隻{S}帶著古老的怨念……\n這件詛咒的鎧甲很適合牠。",
            },
            ["after"] = new() {
                ["english"] = "They say a {C} that wears it\nchanges into something remarkable.",
                ["french"] = "On dit qu'un {C} qui la porte\nse transforme de façon remarquable.",
                ["german"] = "Man sagt, ein {C}, das sie trägt,\nverwandelt sich auf erstaunliche Weise.",
                ["italian"] = "Si dice che un {C} che la indossa\nsi trasformi in modo straordinario.",
                ["spanish"] = "Dicen que un {C} que la lleva\nse transforma de forma asombrosa.",
                ["jpn"] = "{C}が それを まとうと\nすばらしい すがたに なると いう。",
                ["jpn_kanji"] = "{C}が それを まとうと\n素晴らしい 姿に なると いう。",
                ["korean"] = "{C}이 그것을 걸치면\n놀라운 모습이 된다고 하더구나.",
                ["simp_chinese"] = "据说{C}穿上它，\n会变成了不起的样子。",
                ["trad_chinese"] = "據說{C}穿上它，\n會變成了不起的樣子。",
            },
            ["have"] = new() {
                ["english"] = "You still have the armor I gave you.\nCome back once it has found its wearer.",
                ["french"] = "Tu as encore l'armure que je t'ai donnée.\nReviens quand elle aura trouvé son porteur.",
                ["german"] = "Du hast die Rüstung von mir noch.\nKomm wieder, wenn sie ihren Träger gefunden hat.",
                ["italian"] = "Hai ancora l'armatura che ti ho dato.\nTorna quando avrà trovato chi la indossi.",
                ["spanish"] = "Aún tienes la armadura que te di.\nVuelve cuando haya encontrado a quien la lleve.",
                ["jpn"] = "わしが あげた よろいを まだ もっているね。\nもちぬしが みつかったら また おいで。",
                ["jpn_kanji"] = "わしが あげた 鎧を まだ 持っているね。\n持ち主が 見つかったら また おいで。",
                ["korean"] = "내가 준 갑옷을 아직 가지고 있구나.\n주인을 찾으면 다시 오렴.",
                ["simp_chinese"] = "我给你的铠甲你还留着呢。\n等它找到主人再来吧。",
                ["trad_chinese"] = "我給你的鎧甲你還留著呢。\n等它找到主人再來吧。",
            },
        };

        internal static void Apply(string lumi,string output,Func<int,bool> gives)
        {
            if (gives(AdamantCrystal) && gives(LustrousGlobe)) OriginItems(lumi,output);
            bool armor = gives(Auspicious) && gives(Malicious);
            if (!armor && !Swaps.Values.Any(s=>gives(s.item))) return;
            bool oldman = false;
            MegaImport.Rewrite(Staged(lumi,output,"Dpr/ev_script"),output,"Dpr/ev_script",new[]{"fld_item","hide_item","t05"},data=>{
                foreach (string name in new[]{"fld_item","hide_item"})
                foreach (Row script in (List<object>)data[name]["Scripts"])
                {
                    if (!Swaps.TryGetValue((string)script["Label"],out var swap) || !gives(swap.item)) continue;
                    foreach (Row command in (List<object>)script["Commands"])
                    {
                        var a = (List<object>)command["Arg"];
                        if (a.Count>1 && Data(a,0)==187 && Number(a,1)==swap.old) a[1] = F(swap.item);
                        else if (a.Count>2 && Data(a,0)==60 && Type(a,1)==2 && Data(a,1)==HiddenItem && Number(a,2)==swap.old)
                            a[2] = F(swap.item);
                    }
                }
                if (armor) oldman = OldMan(data["t05"]);
            });
            if (oldman) Lines(lumi,output);
        }

        internal static string Staged(string lumi,string output,string bundle) =>
            File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",bundle)) ? output : lumi;

        // Spear Pillar: two item balls in front of the summit, once the Hall of Fame is entered - the
        // Adamant Crystal and the Lustrous Globe. The zone's own arrival script decides each time: before the Hall of Fame both
        // are hidden; after it each lies there until it is picked up, also for a save that is long past it. Event flags 3990 to
        // 3993 (named by no script, object or warp of the game or of Luminescent): hidden (2), picked up (2). THESE FLAGS ARE TAKEN.
        const int AdamantCrystal = 1777, LustrousGlobe = 1778, Hidden = 3990, Taken = 3992, GameClear = 5;
        const string Pillar = "d05r0114", Arrival = "ev_ad05r0114_flag_change", Check = "natdex_origin_items";
        static readonly (string id,int item,float x,float y)[] Origin =
            { ("NATDEX_ADAMANT_CRYSTAL",AdamantCrystal,28f,24f), ("NATDEX_LUSTROUS_GLOBE",LustrousGlobe,34f,24f) };

        static void OriginItems(string lumi,string output)
        {
            bool script = false;
            MegaImport.Rewrite(Staged(lumi,output,"Dpr/ev_script"),output,"Dpr/ev_script",new[]{"fld_item",Pillar},data=>{
                var place = data[Pillar];
                var strings = (List<object>)place["StrList"];
                Row S(string text)
                {
                    int i = strings.IndexOf(text);
                    if (i<0) { strings.Add(text); i = strings.Count-1; }
                    return Arg(5,i);
                }
                Row Flag(int flag) => Arg(3,flag);
                var scripts = (List<object>)place["Scripts"];
                var arrival = scripts.Cast<Row>().FirstOrDefault(r=>(string)r["Label"]==Arrival);
                if (arrival==null) return;
                Row New(string label,params Row[] commands) => new Row(arrival) { ["Label"]=label, ["Commands"]=commands.Cast<object>().ToList() };
                // _JUMP 24, _CALL 28, _RET 29, _FLAG_SET 41, _FLAG_RESET 43, _IF_FLAGON_JUMP 45, _IF_FLAGOFF_JUMP 46, _OBJ_ADD 146, _OBJ_DEL 147
                scripts.Add(New(Check,Cmd(41,Flag(Hidden)),Cmd(41,Flag(Hidden+1)),Cmd(46,Arg(4,GameClear),S(Check+"_hide")),Cmd(24,S(Check+"_0"))));
                for (int i=0; i<2; i++)
                    scripts.Add(New(Check+"_"+i,Cmd(45,Flag(Taken+i),S(Check+"_"+(i+1))),Cmd(43,Flag(Hidden+i)),Cmd(146,S(Origin[i].id)),Cmd(24,S(Check+"_"+(i+1)))));
                scripts.Add(New(Check+"_2",Cmd(29)));
                scripts.Add(New(Check+"_hide",Cmd(147,S(Origin[0].id)),Cmd(147,S(Origin[1].id)),Cmd(29)));
                ((List<object>)arrival["Commands"]).Insert(0,Cmd(28,S(Check)));
                var balls = (List<object>)data["fld_item"]["Scripts"];
                for (int i=0; i<2; i++)
                    balls.Add(New("ev_fld_item_"+Origin[i].id.ToLowerInvariant(),Cmd(41,Flag(Taken+i)),Cmd(187,F(Origin[i].item),F(1)),Cmd(3)));
                script = true;
            });
            if (!script) return;
            MegaImport.Rewrite(Staged(lumi,output,NatDexImport.Catalog),output,NatDexImport.Catalog,new[]{"PlaceData_D05R0114"},data=>{
                var rows = (List<object>)data["PlaceData_D05R0114"]["Data"];
                var like = rows.Cast<Row>().First(r=>(string)r["ID"]=="D05R0114_CYNTHIA");
                for (int i=0; i<2; i++)
                    rows.Add(new Row(like) { ["ID"]=Origin[i].id, ["ObjectGraphicIndex"]=500, ["Position"]=new Row { ["x"]=Origin[i].x, ["y"]=Origin[i].y },
                        ["Rotation"]=0, ["MoveCode"]=0, ["TalkLabel"]="ev_fld_item_"+Origin[i].id.ToLowerInvariant(), ["ContactLabel"]="", ["Work"]=Hidden+i });
            });
        }

        internal static int Type(List<object> a,int i) => Convert.ToInt32(((Row)a[i])["argType"]);
        internal static int Data(List<object> a,int i) => Convert.ToInt32(((Row)a[i])["data"]);
        static float? Number(List<object> a,int i) => Type(a,i)==1 ? BitConverter.Int32BitsToSingle(Data(a,i)) : null;
        internal static Row Arg(int type,int data) => new Row { ["argType"]=type, ["data"]=data };
        internal static Row F(float value) => Arg(1,BitConverter.SingleToInt32Bits(value));
        internal static Row W(int work) => Arg(2,work);
        internal static Row Cmd(int id,params Row[] args) => new Row { ["Arg"]=new List<object>{Arg(0,id)}.Concat(args).ToList() };

        // False when his script is not the talk-only one this expects (nothing is changed then).
        static bool OldMan(Row t05)
        {
            var strings = (List<object>)t05["StrList"];
            Row S(string text)
            {
                int i = strings.IndexOf(text);
                if (i<0) { strings.Add(text); i = strings.Count-1; }
                return Arg(5,i);
            }
            var scripts = (List<object>)t05["Scripts"];
            var main = scripts.Cast<Row>().FirstOrDefault(s=>(string)s["Label"]==Own);
            var own = main==null ? null : ((List<object>)main["Commands"]).Cast<Row>().Select(c=>(List<object>)c["Arg"])
                .FirstOrDefault(a=>a.Count>1 && Data(a,0)==84 && Type(a,1)==5);
            if (own==null) return false;
            Row Msg(string key) => S(Table+"%"+Label+key);
            Row[] End() => new[]{Cmd(81),Cmd(153),Cmd(3)};
            List<object> Give(int item,string key,string owned="_natdex_have") => new Row[] {
                Cmd(192,F(item),F(1),W(Work2)),                                  // already one in the bag?
                Cmd(32,W(Work2),S("EQ"),F(1),S(Own+owned)),
                Cmd(70,Msg(key)),
                Cmd(189,F(item),F(1),W(Work)),
                Cmd(310,F(0),F(item),F(1)),
                Cmd(115,S("M_FI013")),
                Cmd(70,S("dp_scenario3%91-msg_event_item_get_01"),F(1)),
                Cmd(116),
                Cmd(70,Msg("after"),F(1)),
            }.Concat(End()).Cast<object>().ToList();
            main["Commands"] = new Row[] {
                Cmd(151),
                Cmd(696,F(Bronzor),W(Work)),
                Cmd(32,W(Work),S("EQ"),F(1),S(Own+"_natdex_bronzor")),
                Cmd(696,F(Sinistea),W(Work)),
                Cmd(32,W(Work),S("EQ"),F(1),S(Own+"_natdex_sinistea")),
                Cmd(70,(Row)own[1]),                                             // his own line
                Cmd(70,Msg("hint"),F(1)),
            }.Concat(End()).Cast<object>().ToList();
            foreach (var (label,commands) in new[] {
                (Own+"_natdex_bronzor",Give(Auspicious,"bronzor","_natdex_other")), (Own+"_natdex_sinistea",Give(Malicious,"sinistea")),
                (Own+"_natdex_other",new Row[]{
                    Cmd(696,F(Sinistea),W(Work)),
                    Cmd(32,W(Work),S("EQ"),F(1),S(Own+"_natdex_sinistea")),
                    Cmd(70,Msg("have"))
                }.Concat(End()).Cast<object>().ToList()),
                (Own+"_natdex_have",new Row[]{Cmd(70,Msg("have"))}.Concat(End()).Cast<object>().ToList()) })
            {
                var script = scripts.Cast<Row>().FirstOrDefault(s=>(string)s["Label"]==label);
                if (script!=null) script["Commands"] = commands;
                else scripts.Add(new Row { ["Label"]=label, ["Commands"]=commands });
            }
            return true;
        }

        static void Lines(string lumi,string output)
        {
            string Source(string path) => File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",path)) ? output : lumi;
            var names = new Dictionary<string,Dictionary<int,string>>();
            foreach (var row in NatDexEncounters.Read(Source("Message/common_msbt"),"Message/common_msbt"))
            {
                var lang = MegaMessages.Languages.FirstOrDefault(l=>row.TryGetValue("m_Name",out var n) && (string)n==l.destination+"_ss_monsname");
                if (lang.destination==null) continue;
                var found = names[lang.destination] = new Dictionary<int,string>();
                foreach (Row entry in (List<object>)row["labelDataArray"])
                foreach (int species in new[]{Bronzor,Sinistea,Charcadet})
                    if ((string)entry["labelName"]=="MONSNAME_"+species.ToString("D3"))
                        found[species] = string.Concat(((List<object>)entry["wordDataArray"]).Cast<Row>().Select(w=>(string)w["str"]));
            }
            foreach (var lang in MegaMessages.Languages)
            {
                if (!names.TryGetValue(lang.destination,out var name) || name.Count!=3)
                    throw new InvalidDataException("Missing Pokemon names for "+lang.destination);
                string path = "Message/"+lang.destination, table = lang.destination+"_"+Table;
                MegaImport.Rewrite(Source(path),output,path,new[]{table},data=>{
                    var rows = (List<object>)data[table]["labelDataArray"];
                    double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                    var template = rows.Cast<Row>().First(r=>((List<object>)r["wordDataArray"]).Count>0);
                    int top = rows.Cast<Row>().Max(r=>Convert.ToInt32(r["labelIndex"]));
                    foreach (var (key,text) in Text)
                    {
                        string line = text[lang.destination].Replace("{B}",name[Bronzor]).Replace("{S}",name[Sinistea])
                            .Replace("{C}",name[Charcadet]);
                        int at = rows.FindIndex(r=>(string)((Row)r)["labelName"]==Label+key);
                        var entry = Entry(template,at<0 ? ++top : Convert.ToInt32(((Row)rows[at])["labelIndex"]),Label+key,line,width);
                        entry["arrayIndex"] = at<0 ? rows.Count : at;
                        if (at<0) rows.Add(entry); else rows[at] = entry;
                    }
                });
            }
        }

        // A line as the game's own: each line a word, its event a new line (1), a new page (3) or the end (7).
        internal static Row Entry(Row template,int index,string label,string text,double width)
        {
            var words = new List<object>();
            var pages = text.Split('\f');
            for (int p=0; p<pages.Length; p++)
            {
                var lines = pages[p].Split('\n');
                for (int l=0; l<lines.Length; l++)
                {
                    bool last = l==lines.Length-1, end = last && p==pages.Length-1;
                    words.Add(new Row { ["patternID"]=end ? 0 : 7, ["eventID"]=end ? 7 : last ? 3 : 1, ["tagIndex"]=-1,
                        ["tagValue"]=0f, ["str"]=lines[l], ["strWidth"]=Math.Round(width*lines[l].Length,3) });
                }
            }
            return new Row(template) { ["labelIndex"]=index, ["labelName"]=label, ["wordDataArray"]=words,
                ["tagDataArray"]=new List<object>() };
        }
    }
}
