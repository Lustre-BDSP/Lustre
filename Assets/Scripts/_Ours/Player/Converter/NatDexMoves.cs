// PC platform layer: convert Scarlet/Violet moves with local battle and AI sequences.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string, object>;
using static PcConvert.NatDexTables;

namespace PcConvert
{
    internal static class NatDexMoves
    {
        internal const int First = 827, Last = 919;
        internal const int LastAbility = 310;
        const string Table = "avalon/data/waza_array.bin", Texts = "message/dat/English/common/";

        /// <summary>The moves from 827 on that this copy of Scarlet/Violet has, values and name. One without its updates lacks some:
        /// those keep an empty row that no Pokemon learns.</summary>
        internal static HashSet<int> Present(TrinityArchive sv)
        {
            if (sv==null || !sv.Has(Table)) return new HashSet<int>();
            var names = NatDexLabels.Lines(sv,Texts+"wazaname",null);
            return new TrinityTable(sv.Read(Table)).Children(0).Where(v=>v.U8(1)!=0).Select(v=>(int)v.U16(0))
                .Where(id=>id is >=First and <=Last && names.ContainsKey((id,-1))).ToHashSet();
        }

        /// <summary>The abilities from 268 on that it has a name for.</summary>
        internal static HashSet<int> Abilities(TrinityArchive sv) =>
            NatDexLabels.Lines(sv,Texts+"tokusei",null,byLine:true).Keys.Select(k=>k.Item1).Where(id=>id is >267 and <=LastAbility).ToHashSet();

        static int Signed(int b) => unchecked((sbyte)b);

        internal static Row Read(TrinityTable v)
        {
            int id = v.U16(0);
            int flags = 0;
            for (int bit=0; bit<18; bit++)
            {
                int field = bit switch { <9 => 20+bit, <16 => 21+bit, 16 => 29, _ => 37 };
                if (v.U8(field)!=0) flags |= 1<<bit;
            }
            var r = new Row {
                ["wazaNo"]=id, ["isValid"]=1, ["type"]=v.U8(2), ["category"]=v.U8(3), ["damageType"]=v.U8(4),
                ["power"]=v.U8(5), ["hitPer"]=v.U8(6), ["basePP"]=v.U8(7), ["priority"]=Signed(v.U8(8)),
                ["hitCountMax"]=v.U8(9), ["hitCountMin"]=v.U8(10), ["sickID"]=v.U16(11), ["sickPer"]=v.U8(11,2),
                ["sickCont"]=v.U8(11,3), ["sickTurnMin"]=v.U8(11,4), ["sickTurnMax"]=v.U8(11,5),
                ["criticalRank"]=v.U8(12), ["shrinkPer"]=v.U8(13), ["damageRecoverRatio"]=Signed(v.U8(15)),
                ["hpRecoverRatio"]=Signed(v.U8(16)), ["target"]=v.U8(17), ["flags"]=flags,
                // Violet numbers the AI's move sequences as BDSP does (511 of the 512 valid moves both have agree; Sweet Scent
                // differs), so its own number is kept; one past BDSP's last (441) matches no AI script check, as a plain move.
                ["aiSeqNo"]=v.U16(14)
            };
            for (int j=0; j<3; j++)
            {
                r["rankEffType"+(j+1)] = v.U8(18,3*j);
                r["rankEffValue"+(j+1)] = Signed(v.U8(18,3*j+1));
                r["rankEffPer"+(j+1)] = v.U8(18,3*j+2);
            }
            // Effects implemented by Gen9Moves have no corresponding sick/rank enum.
            if (id==827) r["sickID"] = 65535;
            if (N(r,"sickID") is >44 and <65535) r["sickID"] = r["sickPer"] = 0;
            // Dragon Cheer has no generic rank change left after conversion.
            // Dispatch the ally boost to Gen9Moves or the engine fails before playback.
            if (id is 881 or 913) r["category"] = 13;
            if (id==913) r["rankEffType1"] = r["rankEffValue1"] = r["rankEffPer1"] = 0;
            return r;
        }

        static void Set(List<object> rows,int id,Row row)
        {
            if (id>rows.Count) throw new InvalidDataException("Missing move before "+id);
            if (id==rows.Count) rows.Add(row);
            else rows[id] = row;
        }

        internal static void Apply(string lumi,string output,TrinityArchive sv,Row table,NatDexItems items,HashSet<int> present,HashSet<int> abilities)
        {
            const int limit=Last;
            var source = new TrinityTable(sv.Read(Table)).Children(0)
                .Where(v=>present.Contains(v.U16(0))).ToDictionary(v=>v.U16(0),Read);
            var moves = (List<object>)table["Waza"];
            var old = moves.Cast<Row>().Where(r=>N(r,"wazaNo") is >0 and <First && N(r,"isValid")!=0).ToList();
            var analogs = new Dictionary<int,int>();
            for (int id=First;id<=limit;id++)
            {
                if (!source.TryGetValue(id,out var row))
                {
                    // (the tables are read by place, so the row is there, but no valid move)
                    analogs.Add(id,1);
                    Set(moves,id,new Row(old[0]) { ["wazaNo"]=id, ["isValid"]=0 });
                    continue;
                }
                // An unavailable animation can stall battle. Use the closest
                // destination move with a known sequence and its contest data (a fit: Violet has no contests; the AI
                // sequence is Violet's own, from Read).
                var basis = old.Where(w=>N(w,"damageType")==N(row,"damageType"))
                    .OrderBy(w=>N(w,"type")!=N(row,"type")).ThenBy(w=>Math.Abs(N(w,"power")-N(row,"power")))
                    .ThenBy(w=>(Convert.ToUInt32(w["flags"])^Convert.ToUInt32(row["flags"]))&1)
                    .ThenBy(w=>N(w,"target")!=N(row,"target")).ThenBy(w=>N(w,"wazaNo")).First();
                analogs.Add(id,N(basis,"wazaNo"));
                var copy = new Row(basis);
                foreach (var p in row) copy[p.Key] = p.Value;
                Set(moves,id,copy);
            }
            MegaImport.Rewrite(lumi,output,"Battle/battle_masterdatas",new[]{"BattleDataTable"},data=>{
                var battle = (List<object>)data["BattleDataTable"]["BattleWazaData"];
                var by = battle.Cast<Row>().GroupBy(r=>N(r,"WazaNo")).ToDictionary(g=>g.Key,g=>g.Last());
                for (int id=First;id<=limit;id++) Set(battle,id,new Row(by[analogs[id]]) { ["WazaNo"]=id });
            });
            foreach (var lang in MegaMessages.Languages)
            {
                string prefix = lang.destination+"_ss_";
                string[] types = {"wazaname","wazainfo","tokusei","tokuseiinfo"};
                MegaImport.Rewrite(lumi,output,"Message/"+lang.destination,types.Append("btl_attack").Concat(MegaMessages.ExtraTables.Where(t=>t.StartsWith("item",StringComparison.Ordinal))).Select(t=>prefix+t),data=>{
                    foreach (var type in types)
                    {
                        var list = (List<object>)data[prefix+type]["labelDataArray"];
                        string path = "message/dat/"+lang.source+"/common/"+type;
                        var lines = NatDexLabels.Lines(sv,path,null,byLine:type.StartsWith("tokusei",StringComparison.Ordinal));
                        double width = MegaMessages.AverageWidth(list.Cast<Row>());
                        int last = type.StartsWith("waza",StringComparison.Ordinal) ? limit : LastAbility;
                        Extend(list,type,last,(id,label,model)=>{
                            if (!lines.TryGetValue((id,-1),out var line))
                            {
                                if (!type.EndsWith("info",StringComparison.Ordinal) && (last==LastAbility ? abilities : present).Contains(id)) throw new InvalidDataException(path+" missing "+label);
                                line = Array.Empty<ushort>();
                            }
                            return MegaMessages.ConvertLine(line,label,id,model,width,plain:true);
                        });
                    }
                    items.Messages(data,prefix,sv,lang.source);
                    Attack((List<object>)data[prefix+"btl_attack"]["labelDataArray"],
                        (List<object>)data[prefix+"wazaname"]["labelDataArray"],limit);
                });
            }
        }

        /// <summary>Adds the rows of a name table up to number last; the game reads them by their place. Luminescent's move names end with a
        /// row of its own that is no move (WAZANAME_CANCEL, on the place of move 827): such rows go behind the new ones.</summary>
        internal static void Extend(List<object> list,string type,int last,Func<int,string,Row,Row> make)
        {
            string stem = type.ToUpperInvariant()+"_";
            int own = list.Count;
            while (own>0 && (string)((Row)list[own-1])["labelName"] is { Length: >0 } name &&
                !(name.StartsWith(stem,StringComparison.Ordinal) && int.TryParse(name[stem.Length..],out _))) own--;
            var others = list.GetRange(own,list.Count-own);
            list.RemoveRange(own,others.Count);
            for (int id=list.Count;id<=last;id++) list.Add(make(id,stem+id.ToString("D3"),(Row)list[^1]));
            foreach (Row row in others)
            {
                row["labelIndex"] = row["arrayIndex"] = list.Count;
                list.Add(row);
            }
        }

        static void Attack(List<object> attack,List<object> names,int limit)
        {
            List<object> Words(Row r) => (List<object>)r["wordDataArray"];
            string Name(int id) => string.Concat(Words((Row)names[id]).Cast<Row>().Select(w=>(string)w["str"]));
            string old = Name(1);
            if (old.Length==0 || attack.Count%4!=0) throw new InvalidDataException("Invalid move announcement table");
            var by = attack.Cast<Row>().ToDictionary(r=>(string)r["labelName"]);
            for (int id=attack.Count/4;id<=limit;id++)
            foreach (char side in "MYET")
            {
                string stem = $"ATKMSG_{side}_";
                var template = by[stem+"001"];
                var words = new List<object>();
                foreach (Row w in Words(template))
                {
                    var copy = new Row(w);
                    string before = (string)w["str"];
                    if (before.Contains(old))
                    {
                        string after = before.Replace(old,Name(id));
                        copy["str"] = after;
                        double width = Convert.ToDouble(w["strWidth"]);
                        if (width>0) copy["strWidth"] = Math.Round(width*after.Length/before.Length,3);
                    }
                    words.Add(copy);
                }
                attack.Add(new Row(template) { ["labelIndex"]=attack.Count, ["arrayIndex"]=attack.Count,
                    ["labelName"]=stem+id.ToString("D3"), ["wordDataArray"]=words });
            }
        }
    }
}
