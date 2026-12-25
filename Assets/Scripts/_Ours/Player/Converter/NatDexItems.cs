// PC platform layer: local evolution items, shops and icons.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Row = System.Collections.Generic.Dictionary<string,object>;
using static PcConvert.NatDexTables;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class NatDexItems
    {
        const int Coin = 2137;
        const string PathInArchive = "world/data/item/itemdata/itemdata_array.bin";
        static readonly (int item,int argument)[] Routes = {
            (Coin,0), (1861,86), (2344,85), (2402,96), (2403,94), (2404,95), (2482,119)
        };
        static readonly int[] Market = {2402,1117,1116,1109,1110,1111,1112,1113,1114,1115};
        static readonly int[] Counter = {2403,1253,2404,1254};
        // Items of form changes and fusions that are in the table but switched off (flags0 bit 31). Bag = used from the Bag: key
        // items there (the Nectars, which are used up, stay with the other tools), Held = held by the Pokemon.
        static readonly int[] KeyForms = {628,629,943,944,945,946,1590,1591,638,765,847}, Nectars = {853,854,855,856};
        static readonly int[] HeldForms = Enumerable.Range(116,4).Concat(Enumerable.Range(904,17)).Concat(new[]{1103,1104}).ToArray();
        // Items with no row, or a nameless one (Dialga's and Palkia's Origin items and Ogerpon's masks): made from the row of `like`, an
        // Orb, with Violet's name, text, icon and values.
        static readonly (int item,int like)[] Held = { (1777,135), (1778,136), (2406,112), (2407,112), (2408,112) };
        readonly HashSet<int> have = new();
        readonly HashSet<int> added = new(), loose = new();
        internal bool Coins => added.Contains(Coin);
        // The item is in the table and turned on (the Violet items were added): scripts may hand it out (NatDexScripts).
        internal bool Gives(int id) => id is 1777 or 1778 ? added.Contains(id) || loose.Contains(id) : added.Count>0 && have.Contains(id);
        internal void Map(Dictionary<int,int> items)
        {
            foreach (var (id,arg) in Routes)
                if (arg!=0 && added.Contains(id)) items[arg] = id;
        }

        internal void Apply(Row table,TrinityArchive sv,TrinityArchive za,string la,string swsh,string dir,Action<string> say=null)
        {
            bool Icon(int id,string place,Func<byte[]> read)
            {
                if (Picture("icons of new items",place,read,say) is not { } image) return false;
                Directory.CreateDirectory(Path.Combine(dir,"icons"));
                Png(Path.Combine(dir,"icons",$"item_{id:D4}.png"),image);
                return true;
            }
            var rows = (List<object>)table["Item"];
            var by = rows.Cast<Row>().ToDictionary(r=>N(r,"no"));
            have.UnionWith(by.Keys);
            foreach (int id in KeyForms.Concat(Nectars).Concat(HeldForms))
                if (by.TryGetValue(id,out var row))
                {
                    row["flags0"] = Convert.ToUInt32(row["flags0"]) & 0x7fffffffu;
                    if (N(row,"fld_pocket")==9) row["fld_pocket"] = Array.IndexOf(Nectars,id)>=0 ? 4 : 8;
                    if (Array.IndexOf(KeyForms,id)>=0 && N(row,"field_func")!=17) row["field_func"] = 15;
                }
            // The Reins of Unity show another item's icon in the table (1279): their own, from Violet or Sword and Shield.
            foreach (int id in new[]{1590,1591})
            {
                string key = $"appli/tex/icon_item/item_{id:D4}/item_{id:D4}.bntx";
                string file = swsh==null ? null : Path.Combine(swsh,"romfs","bin","appli","icon_item",$"item_{id:D4}.bntx");
                bool violet = sv!=null && sv.Has(key);
                if (!violet && (file==null || !File.Exists(file)) || !by.TryGetValue(id,out var row)) continue;
                if (Icon(id,violet ? "Scarlet/Violet: "+key : SourceFiles.Place(file),()=>violet ? sv.Read(key) : File.ReadAllBytes(file)))
                    row["iconid"] = id;
            }
            if (sv==null || !sv.Has(PathInArchive)) { Origin(by,la,Icon,say); return; }
            var source = new TrinityTable(sv.Read(PathInArchive)).Children(0).GroupBy(v=>v.Int(0)).ToDictionary(g=>g.Key,g=>g.First());
            foreach (var (id,_) in Routes)
            {
                if (!source.TryGetValue(id,out var data)) continue;
                if (!have.Contains(id))
                {
                    var r = new Row(by[id==Coin ? 92 : 1117]) { ["no"]=id, ["iconid"]=id };
                    int price = data.Int(3);
                    if (price>0) r["price"] = id==Coin ? price/2 : price;
                    rows.Add(r);
                    by.Add(id,r);
                    have.Add(id);
                }
                Take(id);
            }
            foreach (var (id,like) in Held)
            {
                if (!source.TryGetValue(id,out var data) || !by.TryGetValue(like,out var model)) continue;
                var r = by.TryGetValue(id,out var old) ? old : null;
                if (r==null) { r = new Row(model); rows.Add(r); by.Add(id,r); have.Add(id); }
                else foreach (var kv in model) r[kv.Key] = kv.Value;
                r["no"] = id;
                r["iconid"] = id;
                r["price"] = data.Int(3);
                r["eqp"] = data.Int(5);
                r["atc"] = data.Int(6);
                r["nage_atc"] = data.Int(7);
                r["sort"] = data.Int(13);
                r["flags0"] = Convert.ToUInt32(r["flags0"]) & 0x7fffffffu;
                Take(id);
            }
            void Take(int id)
            {
                added.Add(id);
                string key = $"appli/tex/icon_item/item_{id:D4}/item_{id:D4}.bntx";
                const string gold = "ui/tex/icon_item/item_1956/item_1956.bntx";
                if (id==Coin && za!=null && za.Has(gold)) Icon(id,"Legends Z-A: "+gold,()=>za.Read(gold));
                else if (sv.Has(key)) Icon(id,"Scarlet/Violet: "+key,()=>sv.Read(key));
            }
            foreach (int id in Market.Concat(Counter).Concat(new[]{2482,2344,1861,646,647}))
                if (by.TryGetValue(id,out var row)) row["flags0"] = Convert.ToUInt32(row["flags0"]) & 0x7fffffffu;
            if (by.TryGetValue(2482,out var alloy)) alloy["bp_price"] = 5;
        }

        // Without Violet, Legends Arceus gives the names, texts and icons of its two Origin items; the values are Violet's rule for
        // them (the Orb's strength, no throwing).
        // Only with a name in every language: a nameless row stops the game at the party menu (see Name).
        void Origin(Dictionary<int,Row> by,string la,Func<int,string,Func<byte[]>,bool> draw,Action<string> say)
        {
            if (la==null) return;
            bool named = false;
            try
            {
                var game = NatDexLabels.Loose(la);
                named = MegaMessages.Languages.Select(l=>NatDexLabels.Lines(game,l.source,"itemname")).All(n=>n.ContainsKey((1777,-1)) && n.ContainsKey((1778,-1)));
                if (!named) SourceFiles.Skipped(say,"No Origin items of Dialga and Palkia: Legends Arceus' texts lack their names.");
            }
            catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e)) { SourceFiles.Left(say,"the Origin items of Dialga and Palkia",e); }
            if (!named) return;
            foreach (var (id,like) in Held)
            {
                string icon = Path.Combine(la,"romfs","bin","appli","res_item","icon_item",$"item_{id:D4}.bntx");
                if (id>1778 || !File.Exists(icon) || !by.TryGetValue(id,out var r) || !by.TryGetValue(like,out var model)) continue;
                foreach (var kv in model) r[kv.Key] = kv.Value;
                r["no"] = r["iconid"] = id;
                r["price"] = r["eqp"] = r["nage_atc"] = 0;
                r["flags0"] = Convert.ToUInt32(r["flags0"]) & 0x7fffffffu;
                loose.Add(id);
                draw(id,SourceFiles.Place(icon),()=>File.ReadAllBytes(icon));
            }
        }

        internal void LooseMessages(string lumi,string stage,string la)
        {
            if (loose.Count==0) return;
            var game = NatDexLabels.Loose(la);
            var types = MegaMessages.ExtraTables.Where(t=>t.StartsWith("item",StringComparison.Ordinal)).ToArray();
            foreach (var lang in MegaMessages.Languages)
            {
                string bundle = "Message/"+lang.destination, prefix = lang.destination+"_ss_";
                string from = File.Exists(Path.Combine(stage,NatDexImport.Assets,"AssetAssistant",bundle)) ? stage : lumi;
                MegaImport.Rewrite(from,stage,bundle,types.Select(t=>prefix+t),data=>{
                    foreach (string type in types)
                        Name((List<object>)data[prefix+type]["labelDataArray"],type,loose,NatDexLabels.Lines(game,lang.source,type));
                });
            }
        }

        // The rows the game's own table has without a name. A nameless row has no grammar values either, which the game reads with every
        // item name (it stopped at the party menu without them): they come from the row of the Orb, the item's model.
        static void Name(List<object> rows,string type,ICollection<int> ids,Dictionary<(int,int),ushort[]> lines)
        {
            double width = MegaMessages.AverageWidth(rows.Cast<Row>());
            string stem = type=="iteminfo" ? "ITEMINFO_" : "ITEMNAME_";
            foreach (var (id,like) in Held)
                if (ids.Contains(id) && id<rows.Count && lines.TryGetValue((id,-1),out var named))
                {
                    rows[id] = MegaMessages.ConvertLine(named,stem+id,id,(Row)rows[like],width,plain:true);
                    ((Row)rows[id])["arrayIndex"] = id;         // (0 in a nameless row)
                }
        }

        /// <summary>The fixed shop with Oricorio's Nectars (NatDexFormPeople opens it in Floaroma's flower shop), and whether it is there.</summary>
        internal const int NectarShop = 741;
        internal bool SellsNectar { get; private set; }

        internal void Shops(Row shop,bool oricorio)
        {
            // (the price is the item table's: 300)
            foreach (int id in Nectars) if (oricorio) Offer("FixedShop","ShopID",NectarShop,id);
            SellsNectar = oricorio && Nectars.All(have.Contains);
            if (added.Count==0) return;
            void Offer(string sheet,string key,int location,int id)
            {
                var rows = (List<object>)shop[sheet];
                if (!have.Contains(id) || rows.Cast<Row>().Any(r=>N(r,key)==location && N(r,"ItemNo")==id)) return;
                int last = rows.FindLastIndex(o=>N((Row)o,key)==location);
                var entry = new Row { [key]=location, ["ItemNo"]=id, ["BadgeNum"]=0 };
                rows.Insert(last<0 || sheet=="FS" ? rows.Count : last+1,entry);
            }
            foreach (int id in Market) Offer("FS","ZoneID",439,id);
            foreach (int id in Counter) Offer("FixedShop","ShopID",7,id);
            Offer("BPShop","NPCID",0,2482);
        }

        internal void Messages(Dictionary<string,Row> data,string prefix,TrinityArchive sv,string language)
        {
            if (added.Count==0) return;
            foreach (string type in MegaMessages.ExtraTables.Where(t=>t.StartsWith("item",StringComparison.Ordinal)))
            {
                var rows = (List<object>)data[prefix+type]["labelDataArray"];
                var lines = NatDexLabels.Lines(sv,"message/dat/"+language+"/common/"+type,null);
                double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                string stem = type=="iteminfo" ? "ITEMINFO_" : "ITEMNAME_";
                int top = added.Max();
                Name(rows,type,Held.Select(h=>h.item).Where(added.Contains).ToList(),lines);
                while (rows.Count<=top)
                {
                    int id = rows.Count;
                    var line = added.Contains(id) ? lines.GetValueOrDefault((id,-1)) : null;
                    rows.Add(MegaMessages.ConvertLine(line ?? Array.Empty<ushort>(),stem+id,id,(Row)rows[^1],width,plain:true));
                }
            }
        }

        /// <summary>A picture of a game; null when it cannot be read, which the import tells and does without.</summary>
        internal static TrinityTexture Picture(string what,string place,Func<byte[]> read,Action<string> say)
        {
            try
            {
                var bytes = read();
                try { return new TrinityTexture(bytes); }
                catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(place,e); }
            }
            catch (Exception e) when (SourceFiles.IsFile(e)) { SourceFiles.Left(say,what,e); return null; }
        }

        // The mod's icon loader expects a PNG. Keep conversion independent of
        // Unity's main-thread texture API in headless mode.
        internal static void Png(string path,TrinityTexture image)
        {
            using var output = new BinaryWriter(File.Create(path));
            output.Write(new byte[]{137,80,78,71,13,10,26,10});
            void Chunk(string type,byte[] data)
            {
                output.Write(BinaryPrimitives.ReverseEndianness(data.Length));
                uint crc = uint.MaxValue;
                foreach (var bytes in new[]{Encoding.ASCII.GetBytes(type),data})
                {
                    output.Write(bytes);
                    foreach (byte b in bytes)
                    {
                        crc ^= b;
                        for (int j=0;j<8;j++) crc = (crc>>1)^((crc&1)==0 ? 0u : 0xedb88320u);
                    }
                }
                output.Write(BinaryPrimitives.ReverseEndianness(~crc));
            }
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header,image.Width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),image.Height);
            header[8] = 8;
            header[9] = 6;
            Chunk("IHDR",header);
            using var buffer = new MemoryStream();
            using (var zip = new ZLibStream(buffer,CompressionLevel.Fastest,true))
                for (int y=0;y<image.Height;y++)
                {
                    zip.WriteByte(0);
                    zip.Write(image.Pixels,y*image.Width*4,image.Width*4);
                }
            Chunk("IDAT",buffer.ToArray());
            Chunk("IEND",Array.Empty<byte>());
        }
    }
}
