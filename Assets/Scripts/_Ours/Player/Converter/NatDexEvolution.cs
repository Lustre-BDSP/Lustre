// PC platform layer: add trade choices alongside Luminescent's replacements.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string,object>;
using static PcConvert.NatDexTables;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class NatDexEvolution
    {
        readonly Dictionary<(int,int),List<(int method,int arg,int target,int form)>> trades = new();

        void Add(int s,int f,int method,int arg,int target,int form)
        {
            if (method is not (5 or 6 or 7)) return;
            if (!trades.TryGetValue((s,f),out var entries)) trades.Add((s,f),entries=new());
            var route = (method,arg,target,form);
            if (!entries.Contains(route)) entries.Add(route);
        }

        // vanilla: the folder with BDSP's own AssetAssistant. Every import has it, the menu's and an update's too, which know no dump of BDSP.
        void Sinnoh(string vanilla)
        {
            var data = OfficialRow.Tables(vanilla);
            if (!data.TryGetValue("Personal",out var personal) || !data.TryGetValue("Evolve",out var evolutions)) return;
            for (int i=1;i<Math.Min(personal.Count,evolutions.Count);i++)
            {
                int s = N((Row)personal[i],"monsno");
                if (s<=0 || s>=personal.Count) continue;
                int f = s==i ? 0 : i-N((Row)personal[s],"form_index")+1;
                var ar = (IList)((Row)evolutions[i])["ar"];
                for (int j=0;j+4<ar.Count;j+=5)
                    Add(s,f,Convert.ToInt32(ar[j]),Convert.ToInt32(ar[j+1]),Convert.ToInt32(ar[j+2]),Convert.ToInt32(ar[j+3]));
            }
        }

        void Galar(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            for (int s=494;s<=898;s++)
            {
                string path = Path.Combine(root,"romfs/bin/pml/evolution",$"evo_{s:D3}.bin");
                if (!File.Exists(path)) continue;
                byte[] b = File.ReadAllBytes(path);
                for (int j=0;j+8<=b.Length;j+=8)
                    Add(s,0,BitConverter.ToUInt16(b,j),BitConverter.ToUInt16(b,j+2),BitConverter.ToUInt16(b,j+4),
                        b[j+6]<128 ? b[j+6] : 0);
            }
        }

        internal void Write(string dir,NatDexTables tables,Row itemTable,string vanilla,string swsh)
        {
            Sinnoh(vanilla);
            Galar(swsh);
            foreach (var pair in tables.Violet)
            foreach (var r in tables.Routes(pair.Value))
                Add(pair.Key.species,pair.Key.form,r.method,r.arg,r.target,r.form);
            var items = ((List<object>)itemTable["Item"]).Cast<Row>().Select(r=>N(r,"no")).ToHashSet();
            var trade = new List<string>();
            var player = new List<string>();
            for (int s=1;s<=tables.Last;s++)
            for (int f=0;f<Math.Max(1,N(tables.Personal(s),"form_max"));f++)
            {
                int i = tables.Index(s,f);
                if (i<0 || N(tables.Personal(i),"valid_flag")==0) continue;
                var row = (Row)tables.Evolutions[i];
                var ar = ((IList)row["ar"]).Cast<object>().Select(x=>Convert.ToInt32(x)).ToList();
                if (s==963 && f==0)
                {
                    var routes = Enumerable.Range(0,ar.Count/5).Where(k=>ar[k*5+2]==964).ToList();
                    if (routes.Count>0) player.Add("\"963/0\":["+string.Join(",",routes)+"]");
                }
                bool inherit = !trades.TryGetValue((s,f),out var choices);
                if (inherit && (f==0 || !trades.TryGetValue((s,0),out choices))) continue;
                var originals = new HashSet<int>();
                var substitute = new HashSet<int>();
                foreach (var (method,arg,target,form) in choices)
                {
                    if (method==6 && !items.Contains(arg)) continue;
                    int dest = form;
                    var matches = new List<int>();
                    for (int j=0;j+4<ar.Count;j+=5)
                    {
                        if (ar[j+2]!=target || (!inherit && ar[j+3]!=form)) continue;
                        if (method==6 ? ar[j] is 8 or 19 or 20 && ar[j+1]==arg : ar[j]==4)
                        {
                            matches.Add(j/5);
                            if (inherit) dest=ar[j+3];
                        }
                    }
                    if (inherit && matches.Count==0) continue;
                    int n = tables.Index(target,dest);
                    if (n<0 || N(tables.Personal(n),"valid_flag")==0) continue;
                    substitute.UnionWith(matches);
                    int index=0;
                    while (index+4<ar.Count && !(ar[index]==method && ar[index+1]==arg &&
                        ar[index+2]==target && ar[index+3]==dest)) index+=5;
                    if (index==ar.Count) ar.AddRange(new[]{method,arg,target,dest,0});
                    originals.Add(index/5);
                }
                if (originals.Count==0) continue;
                row["ar"] = ar;
                trade.Add($"\"{s}/{f}\":{{\"trade\":[{string.Join(",",originals)}],\"subst\":[{string.Join(",",substitute)}]}}");
            }
            File.WriteAllText(Path.Combine(dir,"evolve_options.json"),
                "{\"format\":1,\"trade\":{"+string.Join(",",trade)+"},\"player\":{"+string.Join(",",player)+
                "},\"partner\":{\"588\":616,\"616\":588}}");
        }
    }
}
