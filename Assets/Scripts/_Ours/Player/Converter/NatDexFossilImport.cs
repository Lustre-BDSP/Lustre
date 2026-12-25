// PC platform layer: opt in only fossils whose species were installed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string,object>;
using static PcConvert.NatDexTables;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class NatDexFossilImport
    {
        static readonly string[] Suffixes = { "", "_acc", "_classified", "_acc_classified", "_plural", "_plural_classified" };

        internal static void Apply(string lumi,string output,string dir,string swsh,NatDexTables tables,Row underground,Action<string> say=null)
        {
            var deposits = new HashSet<int>();
            var extra = new Dictionary<int,int>();
            var ug = (List<object>)underground["table"];
            foreach (var (id,item,species) in new[]{(70,572,564),(71,573,566),(72,711,698),(73,710,696),
                (990,1105,880),(991,1106,883),(992,1107,882),(993,1108,881)})
            {
                if (!tables.Enabled.Contains((species,0))) continue;
                if (id<990) { deposits.Add(id); continue; }
                if (string.IsNullOrEmpty(swsh)) continue;
                string path = Path.Combine(swsh,"romfs/bin/appli/icon_item",$"item_{item:D4}.bntx");
                if (!File.Exists(path)) continue;
                if (ug.Cast<Row>().Any(r=>N(r,"UgItemID")==id && N(r,"ItemTableID")!=item))
                    throw new InvalidDataException("Occupied Underground item slot "+id);
                if (NatDexItems.Picture("digging for Galar's fossils",SourceFiles.Place(path),()=>File.ReadAllBytes(path),say) is not { } icon) continue;
                string icons = Path.Combine(dir,"icons");
                Directory.CreateDirectory(icons);
                NatDexItems.Png(Path.Combine(icons,$"dig_dep_{id}_0.png"),Art(icon,true));
                NatDexItems.Png(Path.Combine(icons,$"dig_item_{id}.png"),Art(icon,false));
                extra[id] = item;
                if (!ug.Cast<Row>().Any(r=>N(r,"UgItemID")==id))
                    ug.Add(new Row { ["UgItemID"]=id, ["ItemTableID"]=item, ["TamatableID"]=-1,
                        ["PedestaltableID"]=-1, ["StonestatueeffectID"]=-1 });
            }
            if (deposits.Count+extra.Count==0) return;
            MegaImport.Rewrite(lumi,output,"DigFossil/dig/digfossilcontroller",new[]{"DepositItemRawData"},data=>{
                var list = (List<object>)data["DepositItemRawData"]["Deposit"];
                var by = list.Cast<Row>().ToDictionary(r=>N(r,"itemId"));
                foreach (int id in deposits)
                {
                    var r = by[id];
                    if (N(r,"ratio3")==0 && N(r,"ratio6")==0) r["ratio3"] = r["ratio6"] = 10;
                }
                foreach (int id in extra.Keys)
                {
                    if (by.ContainsKey(id)) throw new InvalidDataException("Occupied fossil deposit "+id);
                    list.Add(new Row(by[70]) { ["itemId"]=id, ["MSLabelId"]=id, ["shape"]="oxxo.xxxx.xxxx.oxxo.",
                        ["turn"]=0, ["bIsOnly"]=false, ["bIsRare"]=false, ["ratio1"]=0, ["ratio2"]=0,
                        ["ratio3"]=10, ["ratio4"]=0, ["ratio5"]=0, ["ratio6"]=10 });
                }
            });
            if (extra.Count==0) return;
            foreach (var lang in MegaMessages.Languages)
            {
                string path = "Message/"+lang.destination;
                string source = File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",path)) ? output : lumi;
                string target = lang.destination+"_dp_underground_name", basis = lang.destination+"_ss_itemname";
                var names = Suffixes.SelectMany(s=>new[]{target+s,basis+s});
                MegaImport.Rewrite(source,output,path,names,data=>{
                    foreach (string suffix in Suffixes)
                    {
                        var list = (List<object>)data[target+suffix]["labelDataArray"];
                        var items = (List<object>)data[basis+suffix]["labelDataArray"];
                        string name = (string)((Row)list[1])["labelName"];
                        string prefix = name.Substring(0,name.LastIndexOf('_')+1);
                        double width = MegaMessages.AverageWidth(list.Cast<Row>());
                        while (list.Count<=extra.Keys.Max())
                        {
                            int id = list.Count;
                            string text = extra.TryGetValue(id,out int item)
                                ? string.Concat(((List<object>)((Row)items[item])["wordDataArray"]).Cast<Row>().Select(w=>w["str"])) : "";
                            list.Add(MegaMessages.ConvertLine(text.Select(c=>(ushort)c).ToArray(),prefix+id.ToString("D3"),
                                id,(Row)list[^1],width,plain:true));
                        }
                    }
                });
            }
        }

        // The digging UI expects 200px icons. Leave room for a pale outline on
        // the wall and a dark one over the results panel.
        static TrinityTexture Art(TrinityTexture src,bool wall)
        {
            const int size = 200;
            int margin = wall ? 6 : 12;
            byte[] dst = new byte[size*size*4];
            for (int y=margin;y<size-margin;y++)
            for (int x=margin;x<size-margin;x++)
            {
                int a = (y-margin)*src.Height/(size-2*margin), b = (x-margin)*src.Width/(size-2*margin);
                int from = (a*src.Width+b)*4, to = (y*size+x)*4;
                if (src.Pixels[from+3]<128) continue;
                for (int c=0;c<3;c++) dst[to+c] = wall ? (byte)(24+src.Pixels[from+c]*4/5) : src.Pixels[from+c];
                dst[to+3]=255;
            }
            int radius = wall ? 3 : 5;
            var copy = (byte[])dst.Clone();
            for (int y=margin;y<size-margin;y++)
            for (int x=margin;x<size-margin;x++)
            {
                if (copy[(y*size+x)*4+3]==0) continue;
                for (int j=-radius;j<=radius;j++)
                for (int i=-radius;i<=radius;i++)
                {
                    int p = ((y+j)*size+x+i)*4;
                    if (i*i+j*j>radius*radius || dst[p+3]!=0) continue;
                    dst[p]=dst[p+1]=dst[p+2]=(byte)(wall ? 210 : 28);
                    dst[p+3]=255;
                }
            }
            return new TrinityTexture(size,size,dst);
        }
    }
}
