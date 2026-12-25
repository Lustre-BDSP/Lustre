// Imported Pokémon whose female has a model of her own (SexLooks): every such entry of a game's model table gets a place, on made-up tables.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;

static class SexLooksChecks
{
    static void Expect(bool ok,string what) { if (!ok) throw new Exception("Females: "+what); }

    internal static void Run()
    {
        // A Switch game's table: species, form, sex, files. Normal and shiny rows name the same files.
        var table=new (int species,int form,int sex,string folder)[]{
            (668,0,0,"pm0705_00_00"),(668,0,0,"pm0705_00_00"),(668,0,1,"pm0705_01_00"),(668,0,1,"pm0705_01_00"),(668,1,0,"pm0705_51_00"),(668,1,1,"pm0705_51_00"),
            (215,0,0,"pm0215_00_00"),(215,0,1,"pm0215_01_00"),(215,1,0,"pm0215_00_41"),(215,1,1,"pm0215_01_41"),
            (678,0,0,"pm0734_00_00"),(678,1,1,"pm0734_01_00"),(916,0,0,"pm0988_00_00"),(916,0,1,"pm0988_00_00"),(25,0,0,"pm0025_00_00"),(25,0,1,"pm0025_01_00")};
        var folders=new Dictionary<(int,int),string>();
        foreach (var row in table) SexLooks.Add(folders,row.species,row.form,row.sex,row.folder);
        foreach (var row in table.Where(r=>NatDexImport.Target(r.species,r.form)))
        {
            int look=row.sex==1 && folders.ContainsKey((row.species,row.form+SexLooks.Female)) ? row.form+SexLooks.Female : row.form;
            Expect(folders[(row.species,look)]==row.folder && SexLooks.Form(look)==row.form,row.folder+" has no place");
        }
        Expect(folders.Keys.Where(k=>k.Item2>=SexLooks.Female).OrderBy(k=>k).SequenceEqual(new[]{(215,65),(668,64)}),"only imported ones with other files are looks of their own");
        Expect(folders[(25,0)]=="pm0025_00_00","BDSP's own species keep one entry");
        foreach (var (species,form) in SexLooks.All) Expect(NatDexImport.Target(species,form),species+" is not imported");

        // Pikachu's caps are other numbers in Luminescent, whose first six forms are its cosplay Pikachu.
        SexLooks.Add(folders,25,1,0,"pm0025_18_00");
        SexLooks.Add(folders,25,9,0,"pm0025_25_00");
        Expect(folders[(25,7)]=="pm0025_18_00" && folders[(25,14)]=="pm0025_25_00" && !folders.ContainsKey((25,1)) && !NatDexImport.Target(25,1) && NatDexImport.Target(25,7),"cap Pikachu");
        Expect(Enumerable.Range(0,10).All(f=>SourceForms.Source(25,SourceForms.Own(25,f))==f) && SourceForms.Source(25,3)==0 && SourceForms.Own(26,1)==1,"form numbers and back");

        // Form names and icons Luminescent keeps under other numbers than the games.
        bool Other(string ours,string theirs)
        {
            Dictionary<int,string> By(string all) => all.Split(',').Select((n,i)=>(n,i)).ToDictionary(x=>x.i,x=>x.n);
            return NatDexLabels.OtherNumbers(By(ours),By(theirs));
        }
        Expect(Other("meadow,polar,icysnow","icysnow,polar,meadow") && Other("vanillacream,vanillacream,rubycream","vanillacream,rubycream,matchacream")
            && Other("50%forme,10%forme,completeforme,coreforme,cellforme","50%forme,10%forme,10%forme,50%forme,completeforme"),"names of other forms");
        Expect(!Other(",shockdrivegenesect,burndrivegenesect","genesect,genesect,genesect") && !Other("standardmode,zenmode,galarianstandardmode,galarianzenmode","standardmode,zenmode,galarianform,zenmode")
            && !Other(",",",male") && !Other("familyofthree,familyoffour","familyofthree,familyoffour"),"the same forms in other words");
        Expect(NatDexLabels.IconForm(869,8)==56 && NatDexLabels.IconForm(925,0)==1 && NatDexLabels.IconForm(999,1)==0 && NatDexLabels.IconForm(666,6)==6,"icon numbers");

        // Meowstic's female is form 1 and Mega Evolves into form 3: a row for her there, as for the male's.
        {
            Dictionary<string,object> Entry(int form,int sex) => new() { ["UniqueID"]=6780000+form*100+sex*10, ["FormNo"]=form, ["Sex"]=sex };
            var catalog=new List<object>{Entry(0,0),Entry(1,1)};
            var info=new Dictionary<string,object>{["Catalog"]=catalog,["Trearuki"]=new List<object>{"walk","walk"}};
            MegaImport.Catalog(info,new List<MegaRule>{new() { Species=678, From=0, To=2 },new() { Species=678, From=1, To=3 }});
            var rows=((List<object>)info["Catalog"]).Cast<Dictionary<string,object>>().ToDictionary(r=>(int)r["UniqueID"]);
            Expect(rows.ContainsKey(6780200) && rows.TryGetValue(6780310,out var hers) && (int)hers["Sex"]==1 && (int)hers["FormNo"]==3,"a Mega Evolution of a female form");
        }

        // A 3DS game's table (four bytes a species: first model, models, flags) at the head of its model archive.
        var index=new byte[4*807];
        void Species(int s,int first,int models,bool female) { int i=(s-1)*4; index[i]=(byte)first; index[i+1]=(byte)(first>>8); index[i+2]=(byte)models; index[i+3]=(byte)(female ? 2 : 0); }
        for (int s=1;s<=807;s++) Species(s,s,1,false);
        Species(521,1000,2,true); Species(678,1010,2,true); Species(25,1020,2,true); Species(669,1030,5,false);
        string file=Path.Combine(Path.GetTempPath(),"lustre-females-"+Guid.NewGuid().ToString("N"));
        try
        {
            using (var w=new BinaryWriter(File.Create(file)))
            {
                foreach (uint v in new uint[]{0x47415243,28,0,0,28+12+28,0,0, 0x4641544f,12,0, 0x46415442,28,1,1,0,(uint)index.Length,(uint)index.Length}) w.Write(v);
                w.Write(index);
            }
            using var archive=new AlolaArchive(file,true);
            string At(int model)=>(1+9*model).ToString();
            Expect(archive.Models[(521,0)]==At(1000) && archive.Models[(521,SexLooks.Female)]==At(1001),"a 3DS female");
            Expect(archive.Models[(678,0)]==At(1010) && archive.Models[(678,1)]==At(1011) && !archive.Models.ContainsKey((678,SexLooks.Female)),"Meowstic's sexes are forms");
            Expect(archive.Models[(25,0)]==At(1020) && !archive.Models.ContainsKey((25,SexLooks.Female)) && !archive.Models.ContainsKey((668,SexLooks.Female)),"no others");
            Expect(archive.Models[(669,4)]==At(1034),"forms keep their models");
        }
        finally { File.Delete(file); }

        // A female without colours or framing of her own takes the male's.
        Expect(TrinityColorFits.Select("sv",215,1+SexLooks.Female)==TrinityColorFits.Select("sv",215,1) &&
               TrinityColorFits.Shiny("sv",215,1+SexLooks.Female)==TrinityColorFits.Shiny("sv",215,1) && TrinityColorFits.Shiny("sv",215,1).matrix!=null,"colours");
        Expect(TrinityViewFits.TryGet(900,0,true,5,out float her,out _) && TrinityViewFits.TryGet(900,0,false,5,out float his,out _) && her==his,"framing");
        Expect(TrinityModel.FormFrame(931,2+SexLooks.Female)==2,"layer colours");
    }
}
