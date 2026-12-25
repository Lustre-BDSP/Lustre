// PC platform layer: Violet's Order Up fish prop materials and eye tracks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class OrderUpMaterials
    {
        const string Folder="effect/battle_ew/ew0856/";
        const string ShaderRoot="system_resource/gfx2/shader/NX64/env_titan/";
        static readonly string[] Banks={"sss","eye","eye_clear_coat"};

        internal static string Resource(int form)
        {
            string stem="ew0856_pm1056_"+(11+form).ToString(CultureInfo.InvariantCulture);
            return Folder+stem+"/"+stem+".trmdl";
        }

        // Keep the shared Dondozo timeline and unrelated prop paths out of this route.
        internal static int Form(string resource)
        {
            for (int form=0;form<3;form++)
                if (Resource(form)==resource) return form;
            return -1;
        }

        static string Asset(string directory,string path)=>
            Path.Combine(directory,TrinityArchive.Hash(path).ToString("x16",CultureInfo.InvariantCulture)+".bin");

        static string Albedo(string directory,string resource,string material)=>
            Path.ChangeExtension(Asset(directory,resource),material+".rgba");

        // Select from the material's actual passes. The original actor disables eye
        // highlights, while the props enable them on both Eye and EyeClearCoat.
        internal static string Bank(string technique)=>technique switch {
            "SSS"=>"sss", "Eye"=>"eye", "EyeClearCoat"=>"eye_clear_coat",
            _=>throw new InvalidDataException("Unknown Order Up material pass "+technique)
        };

        // Eye defaults to deferred MRT in the archive, while SSS defaults
        // to forward. Select the forward sibling without changing any other
        // material or dynamic flag, including the single-UV eye variant.
        internal static int ForwardProgram(TrinityTable shader,TrinityTable pass,byte[] bank)
        {
            int selected=TeraScene.Trainer.Program(shader,pass,bank);
            int count=BitConverter.ToInt32(bank,124);
            if (shader.Count(4)!=2*count) throw new InvalidDataException("Unexpected Order Up key width");
            ulong pair=shader.Hash(4,selected);
            int[] words={unchecked((int)pair),unchecked((int)(pair>>32))};
            foreach (var option in shader.Children(3))
            {
                if (option.Text(0)!="EnableDeferredRendering") continue;
                int word=option.U8(4),mask=option.Int(6);
                if (word>=words.Length || mask==0 || option.Child(1,0).Text(0)!="False")
                    throw new InvalidDataException("Unknown forward shader option");
                words[word]&=~mask;
            }
            return TeraScene.Trainer.FindProgram(shader.Elements(4,4),words);
        }

        internal static int Write(TrinityArchive source,string directory)
        {
            if (!Directory.Exists(directory)) return 0;
            var shaders=new Dictionary<string,(TrinityTable keys,byte[] bytes)>();
            var indices=new Dictionary<string,int>();
            for (int form=0;form<3;form++)
            {
                string resource=Resource(form);
                if (!File.Exists(Asset(directory,resource))) continue;
                byte[] Read(string extension)=>File.ReadAllBytes(Asset(directory,Path.ChangeExtension(resource,extension)));
                foreach (var material in new TrinityTable(Read("trmtr")).Children(1))
                {
                    foreach (var pass in material.Children(1))
                    {
                        string bank=Bank(pass.Text(0));
                        if (!shaders.TryGetValue(bank,out var shader))
                        {
                            string path=ShaderRoot+(bank=="sss" ? "material/" : "special/")+bank;
                            shader=(new TrinityTable(source.Read(path+".trsha")),source.Read(path+".bnsh"));
                            shaders.Add(bank,shader);
                        }
                        int program=ForwardProgram(shader.keys,pass,shader.bytes);
                        if (indices.TryGetValue(bank,out int previous) && previous!=program)
                            throw new InvalidDataException("Conflicting Order Up shader options");
                        indices[bank]=program;
                    }
                }

                // The prop has its own albedo, normal and roughness pixels even
                // when the filenames match the battler. Apply HOME's SV transform
                // in conversion, keeping the authored masks and eye layers raw.
                var model=TrinityModel.Load(Read,true);
                var colors=new Dictionary<string,TrinityTexture>();
                foreach (string name in new[]{"body_a","body_b"})
                {
                    var surface=model.Surfaces[name];
                    if (surface.Shader!="SSS" || surface.Maps.ContainsKey("LayerMaskMap"))
                        throw new InvalidDataException("Unexpected Order Up body material");
                    string path=resource.Substring(0,resource.LastIndexOf('/')+1)+surface.Maps["BaseColorMap"].File;
                    colors.Add(name,new TrinityTexture(File.ReadAllBytes(Asset(directory,path))));
                }
                TrinityHomeGrade.Apply(model,colors,("sv",978,form));
                foreach (var (material,image) in colors)
                {
                    using var writer=new BinaryWriter(File.Create(Albedo(directory,resource,material)));
                    writer.Write(image.Width);
                    writer.Write(image.Height);
                    writer.Write(image.Pixels);
                }
            }
            if (indices.Count==0) return 0;
            if (indices.Count!=Banks.Length) throw new InvalidDataException("Incomplete Order Up shader set");
            foreach (var bank in Banks)
                File.WriteAllBytes(Path.Combine(directory,"orderup_"+bank+".bnsh"),shaders[bank].bytes);
            using var programs=new BinaryWriter(File.Create(Path.Combine(directory,"orderup.programs")));
            programs.Write(indices.Count);
            foreach (var bank in Banks) { programs.Write(bank); programs.Write(indices[bank]); }
            return indices.Count;
        }

        readonly Dictionary<string,int> programs=new();
        readonly Dictionary<(string material,string slot),TrinityTexture> textures=new();
        readonly Dictionary<(string material,int layer,int axis),(float frame,float value)[]> offsets=new();
        internal int Program(string bank)=>programs[bank];
        internal TrinityTexture Texture(string material,string slot)=>textures[(material,slot)];

        // The rig can be built and its locators resolved before texture decoding
        // finishes. The visible move waits for the maps in the binding queue.
        internal static OrderUpMaterials Header(string directory,string resource)
        {
            if (Form(resource)<0) throw new InvalidDataException("Unknown Order Up prop");
            var result=new OrderUpMaterials();
            using (var reader=new BinaryReader(File.OpenRead(Path.Combine(directory,"orderup.programs"))))
            {
                if (reader.ReadInt32()!=Banks.Length) throw new InvalidDataException("Invalid Order Up program count");
                foreach (var bank in Banks)
                {
                    string name=reader.ReadString();
                    int index=reader.ReadInt32();
                    if (name!=bank || index<0) throw new InvalidDataException("Invalid Order Up program");
                    result.programs.Add(bank,index);
                }
            }
            result.ReadUV(new TrinityTable(File.ReadAllBytes(Asset(directory,Path.ChangeExtension(resource,"tracm")))));
            return result;
        }

        internal static OrderUpMaterials Load(string directory,string resource,TrinityModel model,bool shiny)
        {
            // The move resources have no rare material or colour switch. Only the
            // companion battler has a shiny palette. Leave its material untouched.
            _=shiny;
            var result=Header(directory,resource);
            var maps=new Dictionary<string,TrinityTexture>();
            string folder=resource.Substring(0,resource.LastIndexOf('/')+1);
            foreach (var (name,surface) in model.Surfaces)
            {
                foreach (var (slot,map) in surface.Maps)
                {
                    TrinityTexture image;
                    if (slot=="BaseColorMap" && name is "body_a" or "body_b")
                    {
                        using var reader=new BinaryReader(File.OpenRead(Albedo(directory,resource,name)));
                        int w=reader.ReadInt32(),h=reader.ReadInt32();
                        if (w<1 || h<1 || w>4096 || h>4096 || reader.BaseStream.Length!=8+4*w*h)
                            throw new InvalidDataException("Invalid Order Up albedo");
                        image=new TrinityTexture(w,h,reader.ReadBytes(4*w*h));
                    }
                    else if (!maps.TryGetValue(map.File,out image))
                    {
                        image=new TrinityTexture(File.ReadAllBytes(Asset(directory,folder+map.File)));
                        maps.Add(map.File,image);
                    }
                    result.textures.Add((name,slot),image);
                }
            }
            return result;
        }

        // Unlike a flipbook, the pupils slide between keys. Both normal layers
        // use the mesh's single UV pair, with separate offsets from the clip.
        void ReadUV(TrinityTable clip)
        {
            foreach (var shape in clip.Children(1))
            {
                if (!shape.Has(4)) continue;
                foreach (var material in shape.Table(4).Children(2))
                foreach (var vector in material.Children(2))
                {
                    int layer=vector.Text(0) switch { "UVScaleOffset"=>0,"UVScaleOffset1"=>1,_=>-1 };
                    if (layer<0) continue;
                    var uv=vector.Table(1);
                    for (int axis=0;axis<2;axis++)
                    {
                        var keys=new List<(float frame,float value)>();
                        foreach (var key in uv.Table(axis+2).Children(0))
                        {
                            float frame=BitConverter.Int32BitsToSingle(key.Int(0));
                            float value=BitConverter.Int32BitsToSingle(key.Int(1));
                            if (!(frame>=0 && frame<=100000 && Math.Abs(value)<=10000) || key.U8(4)!=1 ||
                                keys.Count!=0 && keys[keys.Count-1].frame>=frame)
                                throw new InvalidDataException("Invalid Order Up eye key");
                            keys.Add((frame,value));
                        }
                        if (keys.Count>0) offsets.Add((material.Text(0),layer,axis),keys.ToArray());
                    }
                }
            }
        }

        internal (float u,float v) UV(string material,int layer,float frame)
        {
            float Sample(int axis)=>offsets.TryGetValue((material,layer,axis),out var keys)
                ? TrinityBattleModel.MaterialClip.Interpolate(keys,frame) : 0;
            return (Sample(0),Sample(1));
        }
    }
}
