// PC platform layer: read field-scale and camera-scale inputs from the user's Shield resources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class GalarScale
    {
        internal const string FileName="field-scale.bin";
        const int Classes=6, PoseBytes=7*4, GridBytes=Classes*Classes*PoseBytes;
        const int MarksBytes=6*Classes*16;
        internal const int MaxBytes=8+13*65536+2*GridBytes+MarksBytes;

        // Shield reads config field 9 in cm.
        // For ordinary battles it takes the second store:
        // both factors start equal. Only the override can split them.
        internal static (float effect,float camera) Factors(float metres,float effect=-1,float camera=-1)
        {
            float normal=1+(metres-1)*.5f;
            if (effect==-1) effect=normal;
            if (camera==-1) camera=normal;
            if (!(metres>0 && float.IsFinite(metres) && Valid(effect) && Valid(camera)))
                throw new InvalidDataException("Invalid Shield field scale");
            return (effect,camera);
        }
        static bool Valid(float value)=>value>0 && value<1000;

        // Shield's CameraRotateTrg
        // orbits the captured eye about a fixed aim. The scene X axis
        // has already been reflected, so positive yaw turns Z towards X.
        internal static (float x,float z) Orbit(float x,float z,int degrees,int easing,float progress)
        {
            float angle=degrees*(MathF.PI/180)*NatDexMoveMedia.ScriptEase(easing,Math.Clamp(progress,0f,1f));
            float sin=MathF.Sin(angle),cos=MathF.Cos(angle);
            return (x*cos+z*sin,z*cos-x*sin);
        }

        // Shield chooses the nearest yaw to the
        // target node first, then adds the authored turn. In the reflected
        // scene a positive source revolution runs in the negative direction.
        internal static float FaceNode(float from,float x,float z,float extra)
        {
            float yaw=x==0 && z==0 ? 0 : MathF.Atan2(x,z)*(180/MathF.PI);
            float delta=(yaw-from)%360;
            if (delta>180) delta-=360;
            if (delta< -180) delta+=360;
            return from+delta-extra;
        }

        // Shield's PokemonRotateNode mirrors all components of a
        // relative turn on the player's side. Shield keeps the named
        // pivot fixed using a separate translation channel. The pivot
        // already includes actor scale and the scene's X reflection.
        internal static (Quaternion rotation,Vector3 shift) NodeTurn(Vector3 from,Vector3 degrees,
            bool relative,bool mirror,Vector3 pivot,float t)
        {
            var target=new Vector3(degrees.X,-degrees.Y,-degrees.Z);
            if (relative) target=from+(mirror ? -target : target);
            var radians=Vector3.Lerp(from,target,t)*(MathF.PI/180);
            var rotation=Quaternion.CreateFromYawPitchRoll(radians.Y,radians.X,radians.Z);
            return (rotation,pivot-Vector3.Transform(pivot,rotation));
        }

        // poke_data.prmb indexes its value table through a node tree. Find
        // the six-column override schema by name rather than by row number.
        internal static Dictionary<(int,int),(float effect,float camera)> Overrides(byte[] data)
        {
            var result=new Dictionary<(int,int),(float,float)>();
            var root=new TrinityTable(data);
            var fields=new[]{"monsno","formno","sex","gType","adjustScale","camAdjustScale"}
                .Select(TrinityArchive.Hash).ToArray();
            if (root.Count(2)>1024 || root.Count(0)>1000000 || root.Count(1)>1000000)
                throw new InvalidDataException("Oversized Shield field table");
            int schema=-1;
            for (int i=0;i<root.Count(2);i++)
            {
                var row=root.Child(2,i);
                if (row.Count(1)==fields.Length && row.Children(1).Select(c=>c.U64(0)).SequenceEqual(fields))
                {
                    schema=i;
                    break;
                }
            }
            if (schema<0) return result;
            foreach (var node in root.Children(0))
            {
                if (node.Int(3)!=schema) continue;
                if (node.Count(1)!=fields.Length) throw new InvalidDataException("Invalid Shield scale row");
                var indices=node.Elements(1,4);
                TrinityTable Cell(int column,int kind)
                {
                    int idx=BitConverter.ToInt32(indices,column*4);
                    if ((uint)idx>=root.Count(0)) throw new InvalidDataException("Invalid Shield scale index");
                    int n=root.Child(0,idx).Int(2);
                    if ((uint)n>=root.Count(1)) throw new InvalidDataException("Invalid Shield scale cell");
                    var value=root.Child(1,n);
                    if (value.U8(0)!=kind) throw new InvalidDataException("Unexpected Shield scale type");
                    return value.Table(1);
                }
                // Type 0 is the regular form, sex 0 is the
                // common row. All supplied non-Max overrides are common.
                if (Cell(2,1).Int(0)!=0 || Cell(3,1).Int(0)!=0) continue;
                result.Add((Cell(0,1).Int(0),Cell(1,1).Int(0)),
                    ((float)Cell(4,2).Floats(0,1)[0],(float)Cell(5,2).Floats(0,1)[0]));
            }
            return result;
        }

        internal static void Export(string root,string dir,IKrakenDecoder decoder,Action<string> report,Func<bool> cancelled)
        {
            string bin=Path.Combine(root,"romfs/bin");
            if (!File.Exists(Path.Combine(bin,"pokemon/table/poke_resource_table.gfbpmcatalog")) ||
                !Directory.Exists(Path.Combine(bin,"archive/pokemon"))) return;
            using var source=new NatDexImport.Source(root,"Sword/Shield",decoder);
            string table=Path.Combine(bin,"battle/data_table/poke_data.prmb");
            var overrides=new Dictionary<(int,int),(float effect,float camera)>();
            if (File.Exists(table))
            {
                try
                {
                    if (File.Length(table)>32<<20) throw new InvalidDataException("Oversized Shield parameters");
                    overrides=Overrides(File.ReadAllBytes(table));
                }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
                {
                    report("Shield field scale overrides unavailable: "+SourceFiles.Why(ex));
                    return;
                }
            }
            using var buffer=new MemoryStream();
            using var writer=new BinaryWriter(buffer);
            writer.Write(1);
            writer.Write(0);
            var sizes=new List<byte>();
            int count=0,errors=0,locators=0,rigErrors=0;
            foreach (var entry in source.Folders)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                var (species,form)=entry.Key;
                if (species<=0) continue;
                try
                {
                    var pack=new GfPack(Path.Combine(bin,"archive/pokemon",entry.Value+".gfpak"),decoder);
                    string config=pack.Stem+".gfbpokecfg";
                    if (!pack.Has(config)) continue;
                    var cfg=pack.Read(config);
                    float height=NatDexMoveMedia.GalarBattleHeight(cfg);
                    // Shield stores this class separately
                    // from the height used to scale relative camera offsets.
                    byte size=(byte)new TrinityTable(cfg).U8(7);
                    var scale=overrides.TryGetValue(entry.Key,out var custom)
                        ? Factors(height,custom.effect,custom.camera) : Factors(height);
                    writer.Write(checked((ushort)species));
                    writer.Write(checked((ushort)form));
                    writer.Write(scale.effect);
                    writer.Write(scale.camera);
                    sizes.Add(size);
                    count++;
                    // A damaged model must not discard valid scale records.
                    string model=pack.Stem+".gfbmdl";
                    if (!pack.Has(model)) continue;
                    try
                    {
                        var rig=GalarLocators.FromModel(pack.Read(model),cfg);
                        string path=GalarLocators.FileName(dir,species,form);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path,rig.Encode());
                        locators++;
                    }
                    catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException))
                    {
                        if (rigErrors++==0) report($"Shield locator rig missing for {species}/{form}: "+SourceFiles.Why(ex));
                    }
                }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
                {
                    if (errors++==0) report($"Shield field scale missing for {species}/{form}: "+SourceFiles.Why(ex));
                }
            }
            if (count==0) return;
            if (buffer.Length>MaxBytes) throw new InvalidDataException("Oversized Shield field scales");
            buffer.Position=4;
            writer.Write(count);
            Directory.CreateDirectory(dir);
            byte[] packet=buffer.ToArray();
            string placement=Path.Combine(bin,"battle/default_placement/battle_default_placement_data.bin");
            if (File.Exists(placement))
            {
                try
                {
                    if (File.Length(placement)>1<<20) throw new InvalidDataException("Oversized Shield placement");
                    var scene=File.ReadAllBytes(placement);
                    packet=WithResetViews(packet,sizes.ToArray(),scene);
                    packet=WithBattleMarks(packet,scene);
                }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException))
                {
                    SourceFiles.Skipped(report,"Incomplete Shield placement: "+SourceFiles.Why(ex));
                }
            }
            File.WriteAllBytes(Path.Combine(dir,FileName),packet);
            report($"Shield locator rigs for {locators} forms, {rigErrors} unreadable rigs.");
            report($"Shield field scales for {count} forms, {errors} unreadable packs.");
        }

        // Shield selects [rule][near class][far class].
        // Append per-form class bytes and both regular battle grids to
        // the old records. Convert both points to the same axes and metres as
        // CameraMovePosition. No placement asset is needed during playback.
        internal static byte[] WithResetViews(byte[] packet,byte[] sizes,byte[] placement)
        {
            if (RecordCount(packet)!=sizes.Length || BitConverter.ToInt32(packet,0)!=1)
                throw new InvalidDataException("Shield placement form count mismatch");
            var root=new TrinityTable(placement);
            if (root.Count(2)<2) throw new InvalidDataException("Missing Shield battle placement");
            using var output=new MemoryStream();
            using var writer=new BinaryWriter(output);
            writer.Write(3);
            writer.Write(packet,4,packet.Length-4);
            writer.Write(sizes);
            TrinityTable Row(TrinityTable grid,int field,int near)
            {
                if (grid.Count(field)!=Classes) throw new InvalidDataException("Invalid Shield placement grid");
                var row=grid.Child(field,near);
                if (row.Count(0)!=Classes) throw new InvalidDataException("Invalid Shield placement row");
                return row;
            }
            void Point(TrinityTable table)
            {
                for (int axis=0;axis<3;axis++)
                    writer.Write((float)table.Floats(axis,1)[0]*(axis==0 ? -.01f : .01f));
            }
            for (int rule=0;rule<2;rule++)
            for (int near=0;near<Classes;near++)
            {
                var grid=root.Child(2,rule);
                var eyes=Row(grid,0,near);
                var aims=Row(grid,1,near);
                var lenses=Row(grid,2,near).Elements(0,4);
                for (int far=0;far<Classes;far++)
                {
                    Point(eyes.Child(0,far));
                    Point(aims.Child(0,far));
                    writer.Write(BitConverter.ToSingle(lenses,4*far));
                }
            }
            return output.ToArray();
        }

        // Shield uses the same rule as the wait
        // camera, but each battler indexes its own slot by its own class.
        // Positions are in centimetres. Yaw is an integer in degrees.
        internal static byte[] WithBattleMarks(byte[] packet,byte[] placement)
        {
            if (RecordCount(packet)<0 || BitConverter.ToInt32(packet,0)!=3)
                throw new InvalidDataException("Missing Shield placement cameras");
            var root=new TrinityTable(placement);
            if (root.Count(0)<2) throw new InvalidDataException("Missing Shield placement rules");
            using var output=new MemoryStream();
            using var writer=new BinaryWriter(output);
            writer.Write(4);
            writer.Write(packet,4,packet.Length-4);
            for (int rule=0;rule<2;rule++)
            {
                var battle=root.Child(0,rule);
                int count=rule==0 ? 2 : 4;
                if (battle.Count(0)!=count || battle.Count(1)!=count)
                    throw new InvalidDataException("Missing Shield battle slots");
                var angles=battle.Elements(1,4);
                for (int slot=0;slot<count;slot++)
                {
                    var row=battle.Child(0,slot);
                    if (row.Count(0)!=Classes) throw new InvalidDataException("Invalid Shield battle placement");
                    foreach (var point in row.Children(0))
                    {
                        for (int axis=0;axis<3;axis++)
                        {
                            float coordinate=(float)point.Floats(axis,1)[0];
                            if (!float.IsFinite(coordinate)) throw new InvalidDataException("Invalid Shield battler position");
                            writer.Write(coordinate*(axis==0 ? -.01f : .01f));
                        }
                        writer.Write(-(float)BitConverter.ToInt32(angles,slot*4));
                    }
                }
            }
            return output.ToArray();
        }

        internal static (Vector3 position,float yaw)? BattleMark(byte[] data,int species,int form,int slot,bool doubles)
        {
            int n=RecordCount(data);
            if (n<=0 || BitConverter.ToInt32(data,0)!=4) return null;
            int i=Match(data,n,species,form);
            if (i<0) return null;
            int size=data[8+12*n+i];
            if (size>=Classes) return null;
            if ((uint)slot>=(doubles ? 4u : 2u)) return null;
            int at=data.Length-MarksBytes+(((doubles ? 2 : 0)+slot)*Classes+size)*16;
            float F(int index)=>BitConverter.ToSingle(data,at+4*index);
            var point=new Vector3(F(0),F(1),F(2));
            float yaw=F(3);
            if (!float.IsFinite(point.LengthSquared()) || !float.IsFinite(yaw)) return null;
            return (point,yaw);
        }

        static int RecordCount(byte[] data)
        {
            if (data==null || data.Length<8 || data.Length>MaxBytes) return -1;
            int n=BitConverter.ToInt32(data,4);
            if ((uint)n>65536) return -1;
            return BitConverter.ToInt32(data,0) switch {
                1 when data.Length==8+n*12=>n,
                2 when data.Length==8+n*13+GridBytes=>n,
                3 when data.Length==8+n*13+2*GridBytes=>n,
                4 when data.Length==8+n*13+2*GridBytes+MarksBytes=>n,
                _=>-1
            };
        }

        static int Match(byte[] data,int count,int species,int form)
        {
            for (int i=0;i<count;i++)
                if (BitConverter.ToUInt16(data,8+12*i)==species && BitConverter.ToUInt16(data,10+12*i)==form)
                    return i;
            return -1;
        }

        internal static (float effect,float camera)? Find(byte[] data,int species,int form)
        {
            int index=Match(data,RecordCount(data),species,form);
            if (index<0) return null;
            float effect=BitConverter.ToSingle(data,12+index*12),camera=BitConverter.ToSingle(data,16+index*12);
            return Valid(effect) && Valid(camera) ? (effect,camera) : null;
        }

        // Shield leaves the last lens in place for an instant
        // zero-lens cut. Both stage cameras begin with the placement lens
        // even when no CameraReset precedes it.
        internal static float CutLens(float requested,float prior,bool hasShot,float? initial)=>
            requested>0 ? requested : hasShot ? prior : initial ?? prior;

        // Alternating near/far slots. The surviving partner can be in
        // the second slot after a faint without changing battle rules.
        internal static (Vector3 eye,Vector3 aim,float lens)? DoublesView(byte[] data,(int species,int form)[] slots)
        {
            if (slots?.Length!=4 || slots[1].species==0 && slots[3].species==0) return null;
            var first=slots[0].species==0 ? slots[2] : slots[0];
            var second=slots[2].species==0 ? first : slots[2];
            if (first.species==0) return null;
            return ResetView(data,first.species,first.form,second.species,second.form,true,new[]{slots[1],slots[3]});
        }

        internal static (Vector3 eye,Vector3 aim,float lens)? ResetView(byte[] data,int user,int form,int target,int targetForm,
            bool local,(int species,int form)[] opponents=null)
        {
            int n=RecordCount(data);
            if (n<=0 || BitConverter.ToInt32(data,0)<(opponents==null ? 2 : 3)) return null;
            int Size(int species,int variant)
            {
                int i=Match(data,n,species,variant);
                return i<0 ? -1 : data[8+12*n+i];
            }
            int first=Size(user,form),second=Size(target,targetForm);
            if (first<0 || second<0) return null;
            if (opponents!=null)
            {
                // Coaching targets the partner. Shield takes the maximum
                // of visible slots on each side, or class 1 for an empty side.
                if (opponents.Length!=2) return null;
                first=Math.Max(first,second);
                second=-1;
                foreach (var (species,variant) in opponents)
                {
                    if (species==0) continue;
                    int size=Size(species,variant);
                    if (size<0) return null;
                    second=Math.Max(second,size);
                }
                if (second<0) second=1;
            }
            int near=local ? first : second,far=local ? second : first;
            if (near>=Classes || far>=Classes) return null;
            int at=8+13*n+(opponents==null ? 0 : GridBytes)+(near*Classes+far)*PoseBytes;
            float F(int i)=>BitConverter.ToSingle(data,at+4*i);
            var eye=new Vector3(F(0),F(1),F(2));
            var aim=new Vector3(F(3),F(4),F(5));
            float lens=F(6),distance=(eye-aim).LengthSquared();
            if (!(lens>0 && lens<180 && distance>1e-8f && float.IsFinite(distance))) return null;
            return (eye,aim,lens);
        }
    }
}
