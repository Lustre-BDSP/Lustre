// PC platform layer: sound sequences from the user's Ultra Sun archive.
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static partial class UltraEffects
    {
        // The wave data is channel-local, high nibble first. A loop resumes at
        // a sample index, which need not be on an ADPCM frame boundary.
        internal static short[] DspSamples(byte[] data,int start,int count,int parameters)
        {
            if (count<1 || count>384000 || parameters<0 || parameters>data.Length-38 ||
                start<0 || start>data.Length-8*((count+13)/14)) throw Invalid();
            int first=BitConverter.ToInt16(data,parameters+34),second=BitConverter.ToInt16(data,parameters+36);
            var pcm=new short[count];
            for (int i=0;i<count;)
            {
                int header=data[start++];
                if (header>=128) throw Invalid();
                int p=parameters+4*(header>>4);
                int a=BitConverter.ToInt16(data,p),b=BitConverter.ToInt16(data,p+2);
                for (int j=0;j<14 && i<count;j++)
                {
                    int n=(data[start+j/2]>>(j%2==0 ? 4 : 0))&15;
                    if (n>=8) n-=16;
                    long sample=(n<<(header&15))+(((long)a*first+(long)b*second+1024)>>11);
                    second=first;
                    first=(int)Math.Clamp(sample,-32768,32767);
                    pcm[i++]=(short)first;
                }
                start+=7;
            }
            return pcm;
        }

        // An extracted effects-only installation need not include the audio
        // folder. A full dump can supply the same archive through RomFS.
        internal static string ZSoundName(int move,int variant=0) =>
            variant!=0 ? $"zsound{move}_{variant}.bin" :
            move is 646 or 647 ? "zelectric.bin" : "zsound"+(move<=657 ? move&~1 : move)+".bin";

        // The same stereo mix backs status and damaging moves. Predecode
        // only its gesture, bounded to ten seconds per offered crystal. The
        // player streams any remainder from this exact stereo frame.
        internal static float[] ReadZGestureAudio(Stream source,int ticks,int startTick=0)
        {
            if (startTick<0 || ticks<=startTick) throw Invalid();
            int first=checked(ZRate*startTick)/30;
            int frames=Math.Min(checked(ZRate*ticks)/30-first,ZRate*10);
            if (startTick!=0) source.Position=first*4L;
            var samples=new float[frames*2];
            ReadZSamples(source,samples);
            return samples;
        }

        // The private soundtrack is interleaved signed 16-bit stereo. Read a
        // bounded block so starting a long cut won't allocate three full mixes.
        internal static void ReadZSamples(Stream source,Span<float> samples)
        {
            if ((samples.Length&1)!=0) throw new InvalidDataException("Incomplete stereo frame");
            Span<byte> buffer=stackalloc byte[8192];
            while (!samples.IsEmpty)
            {
                int count=Math.Min(samples.Length,buffer.Length/2);
                source.ReadExactly(buffer.Slice(0,count*2));
                for (int i=0;i<count;i++)
                    samples[i]=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(buffer.Slice(i*2,2))/32768f;
                samples=samples.Slice(count);
            }
        }

        internal static void PrepareZSounds(string game,string output)
        {
            bool folder=Directory.Exists(game);
            string path=folder ? Path.Combine(game,"data","sound","niji_sound.bcsar") : game;
            if (!File.Exists(path)) return;
            using var reader=new BinaryReader(File.OpenRead(path));
            using var input=new BinaryReader(File.OpenRead(Path.Combine(output,"zscenes.bin")));
            var bank=new SoundBank(reader,folder ? 0 : Locate(reader,sound:true));
            // Physical and special IDs share one choreography and sound mix.
            foreach (var (move,variant) in PlayableZCuts()) WriteMix(move,variant);
            WriteMix(723,0);

            void WriteMix(int move,int variant)
            {
                input.BaseStream.Position=0;
                var scene=new ZScene(input,move,variant);
                var samples=Mix(bank,new ZTimeline(scene.Trainer,scene.Attack),move==723);
                var bytes=new byte[samples.Length*2];
                Buffer.BlockCopy(samples,0,bytes,0,bytes.Length);
                File.WriteAllBytes(Path.Combine(output,ZSoundName(move,variant)),bytes);
            }
        }

        // Light That Burns the Sky retimes sequences 1010 and 1011 through
        // ZFrame. Start and stop cues at the first tick reaching their frame,
        // even in the accelerated pose. The sounds keep their original speed.
        internal const int GestureFrames=1396;
        internal static int ZTick(int frame)
        {
            if ((uint)frame>GestureFrames) throw Invalid();
            if (frame<ZSettleStart) return frame;
            if (frame>=ZAttackStart) return ZAttackTick+frame-ZAttackStart;
            return ZSettleStart+(frame-ZSettleStart+2)/3;
        }

        sealed class SoundBank
        {
            readonly BinaryReader input;
            readonly long files;
            readonly byte[] info;
            readonly int battle;
            readonly Dictionary<int,byte[]> resources=new();

            int Entry(int table,int index)
            {
                int at=checked(8+Word(info,12+8*table));
                if ((uint)index>=Word(info,at) || index>16384) throw Invalid();
                return checked(at+Word(info,at+8+index*8));
            }
            byte[] Resource(int index)
            {
                if (resources.TryGetValue(index,out var bytes)) return bytes;
                int at=Entry(6,index);
                if (Word(info,at)!=0x220c) throw Invalid();
                int size=Word(info,at+20);
                if (size<40 || size>4<<20) throw Invalid();
                bytes=Read(input,files+Word(info,at+16),size);
                resources[index]=bytes;
                return bytes;
            }

            internal SoundBank(BinaryReader reader,long start)
            {
                input=reader;
                var h=Read(reader,start,64);
                if (Word(h,0)!=0x52415343 || Word(h,32)!=0x2001 || Word(h,44)!=0x2002) throw Invalid();
                info=Read(reader,start+Word(h,36),Word(h,40));
                files=start+Word(h,48)+8;
                // SESD group 12 is zero-based. The battle sequences follow
                // the system sounds. Find the boundary in the local labels.
                for (int i=0;i<1024;i++)
                {
                    int entry=Entry(0,i);
                    if (Word(info,entry+12)!=0x2203) continue;
                    var seq=Resource(Word(info,entry));
                    int label=Word(seq,36);
                    if (label<0 || label>seq.Length-8 || Word(seq,label)!=0x4c42414c) throw Invalid();
                    if (!Encoding.ASCII.GetString(seq,label,seq.Length-label).Contains("SE_BT_001")) continue;
                    battle=i;
                    resources.Clear();
                    return;
                }
                throw Invalid();
            }

            internal (byte[] track,Voice[,] voices,float volume) Sound(int id)
            {
                if (id>>16!=12) throw Invalid();
                int at=Entry(0,battle+(id&65535));
                if (Word(info,at+12)!=0x2203) throw Invalid();
                float volume=(Word(info,at+8)&255)/127f;
                var seq=Resource(Word(info,at));
                int details=checked(at+Word(info,at+16));
                int banks=checked(details+Word(info,details+4));
                int bankId=Word(info,banks+4);
                if (Word(info,banks)!=1 || bankId>>24!=3 || Word(seq,0)!=0x51455343) throw Invalid();
                var bank=Resource(Word(info,Entry(2,bankId&0xffffff)));
                if (Word(bank,0)!=0x4b4e4243) throw Invalid();
                int root=checked(Word(bank,24)+8);
                int instruments=checked(root+Word(bank,root+12)),waves=checked(root+Word(bank,root+4));
                int count=Word(bank,instruments);
                if (count<1 || count>16) throw Invalid();
                int Follow(int pos,int tag)
                {
                    if (Word(bank,pos)!=tag) throw Invalid();
                    return checked(pos+Word(bank,pos+4));
                }
                Voice Instrument(int pos)
                {
                    pos=Follow(Follow(pos,0x6000),0x5902);
                    int index=Word(bank,pos);
                    if ((uint)index>=Word(bank,waves) || index>64) throw Invalid();
                    int archive=Word(bank,waves+4+8*index),slot=Word(bank,waves+8+8*index);
                    if (archive>>24!=5) throw Invalid();
                    var war=Resource(Word(info,Entry(3,archive&0xffffff)));
                    int table=checked(Word(war,24)+8);
                    if (Word(war,0)!=0x52415743 || (uint)slot>=Word(war,table) || slot>1024) throw Invalid();
                    int offset=checked(Word(war,36)+8+Word(war,table+8+slot*12));
                    return new Voice(war,offset,Word(bank,pos+8)&255);
                }
                var result=new Voice[count,128];
                for (int i=0;i<count;i++)
                {
                    int pos=checked(instruments+Word(bank,instruments+8+8*i));
                    if (Word(bank,pos)==0x6000)
                    {
                        var single=Instrument(Follow(Follow(pos,0x6000),0x5901));
                        for (int key=0;key<128;key++) result[i,key]=single;
                        continue;
                    }
                    // Region upper bounds are inclusive MIDI keys. Offsets
                    // after the padded key list refer to the region table.
                    int table=Follow(pos,0x6001),regions=Word(bank,table);
                    if (regions<1 || regions>128) throw Invalid();
                    int refs=table+4+((regions+3)&~3),first=0;
                    for (int j=0;j<regions;j++)
                    {
                        if (Word(bank,refs+8*j)!=0x5901) throw Invalid();
                        int last=bank[table+4+j];
                        if (last<first || last>127) throw Invalid();
                        var sound=Instrument(checked(table+Word(bank,refs+8*j+4)));
                        for (;first<=last;first++) result[i,first]=sound;
                    }
                }
                int begin=checked(Word(seq,24)+8),end=Word(seq,36);
                if (begin<0 || begin>=end || end>seq.Length || end-begin>4096) throw Invalid();
                return (seq.AsSpan(begin,end-begin).ToArray(),result,volume);
            }
        }

        sealed class Voice
        {
            internal readonly short[] Samples;
            internal readonly int Rate,Loop,Key;
            internal Voice(byte[] data,int start,int key)
            {
                if (Word(data,start)!=0x56415743 || key>127) throw Invalid();
                Key=key;
                int info=checked(start+Word(data,start+24)+8);
                int format=Word(data,info);
                Rate=Word(data,info+4);
                Loop=(format&256)==0 ? -1 : Word(data,info+8);
                int count=Word(data,info+12);
                if (format is not (2 or 258) || Rate<8000 || Rate>96000 || Loop< -1 || Loop>=count ||
                    Word(data,info+20)!=1) throw Invalid();
                int ch=checked(info+20+Word(data,info+28));
                int source=checked(start+Word(data,start+36)+8+Word(data,ch+4));
                Samples=DspSamples(data,source,count,checked(ch+Word(data,ch+12)));
            }
        }
        // Interpolate CSEQ controller moves on the sequence clock, including
        // while a voice is sustaining or revisiting its wave loop.
        struct Control
        {
            internal int Tick,Length;
            internal double From,To;
            internal double Value(double tick)=>Length==0 ? To : From+(To-From)*Math.Clamp((tick-Tick)/Length,0,1);
        }

        internal const int ZRate=32000;

        sealed class Note
        {
            internal Voice Wave;
            internal int Key,Velocity,End,Pan,Attack,Release,Start;
            internal double Envelope=1;
            internal int Step=-1;

            // CSEQ envelope controls are clocked independently of note tempo.
            internal double Level(int sample,bool released)
            {
                if (released && Release==127) return 0;
                if (Attack==127 && !released) return 1;
                int step=(sample-Start)*192/ZRate;
                if (Step!=step)
                {
                    Step=step;
                    if (released)
                        Envelope*=Math.Pow(10,-(0x1e00/(126-Release))/256.0/200);
                    else
                    {
                        double coefficient=(Attack==127 ? 0 : 255-Attack)/256.0;
                        Envelope=Math.Pow(10,-36.15*Math.Pow(coefficient,step+1));
                    }
                }
                return Envelope;
            }
            internal double Cursor;
        }

        static void Sequence(byte[] code,Voice[,] instruments,float[] stereo,int origin,int stop,int fade,float gain)
        {
            int at=0,budget=4096;
            int Byte()=>at>=0 && at<code.Length ? code[at++] : throw Invalid();
            int Number()
            {
                int value=0;
                for (int i=0;i<3;i++)
                {
                    int b=Byte();
                    value=(value<<7)|(b&127);
                    if (b<128) return value;
                }
                throw Invalid();
            }
            // A multi-track sequence allocates its tracks (0xfe mask) and opens them (0x88 track, offset); the main
            // track 0 then goes on after the open commands, unless one of them names track 0 itself. 19 of the 75
            // multi-track sounds the Z cuts play keep notes of their own on track 0 (e.g. SE_W011, SE_W065).
            // The sound table's start offset (3 on these) only skips the 0xfe command; its track mask is the same.
            var starts=new List<int>();
            if (Byte()==0xfe)
            {
                Byte(); Byte();
                bool main=false;
                while (at<code.Length && code[at]==0x88)
                {
                    Byte();
                    main|=Byte()==0;
                    starts.Add(Byte()<<16 | Byte()<<8 | Byte());
                }
                if (!main) starts.Insert(0,at);
            }
            else starts.Add(0);
            if (starts.Count is <1 or >16) throw Invalid();
            int resolution=48,tempo=120;
            foreach (var start in starts)
            {
                at=start;
                int tick=0,channel=0,repeat=0,loopStart=-1,sample=0;
                bool wait=true;
                var notes=new List<Note>();
                // Resolve random operands once per command, including each
                // loop iteration. Keep reimports reproducible.
                var random=new Random(origin^start);
                int SignedShort()=>unchecked((short)(Byte()<<8 | Byte()));
                var controls=new Control[256];
                controls[0xc0].To=controls[0xdc].To=64;
                controls[0xd0].To=controls[0xd3].To=127;
                controls[0xcb].To=16;
                controls[0xcd].To=1;
                controls[0xc1].To=controls[0xd5].To=127;
                controls[0xc5].To=2;
                void Advance(int duration)
                {
                    tick=checked(tick+duration);
                    if (tick>1<<20) throw Invalid();
                    int end=(int)Math.Min(stop-origin,(long)tick*ZRate*60/(resolution*tempo));
                    while (sample<end && notes.Count!=0)
                    {
                        double time=(double)sample*(resolution*tempo)/(60*ZRate);
                        double bend=controls[0xc4].Value(time)*controls[0xc5].Value(time)/128;
                        double pan=controls[0xc0].Value(time)-64;
                        double depth=controls[0xca].To;
                        if (depth>0)
                            bend+=depth*controls[0xcd].To/128*Math.Sin(2*Math.PI*sample/ZRate*192*controls[0xcb].To/1024);
                        double volume=gain*controls[0xc1].Value(time)*controls[0xd5].Value(time)/(127*127);
                        if (fade>0 && sample+origin>stop-fade) volume*=(double)(stop-origin-sample)/fade;
                        double left=0,right=0;
                        for (int i=notes.Count-1;i>=0;i--)
                        {
                            var note=notes[i];
                            var voice=note.Wave;
                            var data=voice.Samples;
                            bool released=time>=note.End;
                            double level=note.Level(sample,released);
                            if (released && level<0.0001 || note.Cursor>=data.Length && voice.Loop<0)
                            {
                                notes.RemoveAt(i);
                                continue;
                            }
                            if (note.Cursor>=data.Length)
                                note.Cursor=voice.Loop+(note.Cursor-voice.Loop)%(data.Length-voice.Loop);
                            int j=(int)note.Cursor,k=j+1<data.Length ? j+1 : voice.Loop<0 ? j : voice.Loop;
                            double value=(data[j]+(data[k]-data[j])*(note.Cursor-j))*note.Velocity*level/127;
                            double side=Math.Clamp((pan+note.Pan)/63,-1,1);
                            left+=value*Math.Sqrt((1-side)*.5);
                            right+=value*Math.Sqrt((1+side)*.5);
                            note.Cursor+=voice.Rate*Math.Pow(2,(note.Key-voice.Key+bend)/12)/ZRate;
                        }
                        int output=(origin+sample++)*2;
                        stereo[output]+=(float)(left*volume);
                        stereo[output+1]+=(float)(right*volume);
                    }
                    sample=end;
                }
                while (sample<stop-origin)
                {
                    if (--budget<0) throw Invalid();
                    int command=Byte();
                    if (command<128)
                    {
                        int velocity=Byte(),length=Number();
                        if (velocity>127 || notes.Count>=32) throw Invalid();
                        // Unassigned programs are silent but still consume
                        // their event duration on a note-wait track.
                        if (channel<instruments.GetLength(0) && instruments[channel,command] is Voice voice)
                            notes.Add(new Note { Wave=voice,Key=command,Velocity=velocity,
                            Start=sample,Pan=(int)controls[0xdc].To-64,
                            Attack=(int)controls[0xd0].To,Release=(int)controls[0xd3].To,
                            End=length==0 ? int.MaxValue : checked(tick+length) });
                        if (wait) Advance(length);
                    }
                    else if (command==0x80) Advance(Number());
                    else if (command==0x81) channel=Number();
                    else if (command==0xb0)
                    {
                        resolution=Byte();
                        if (resolution<1 || tick!=0) throw Invalid();
                    }
                    else if (command==0xe1)
                    {
                        tempo=SignedShort();
                        if (tempo<1 || tempo>600 || tick!=0) throw Invalid();
                    }
                    // Priority only matters on hardware with voice stealing.
                    else if (command==0xc6) Byte();
                    else if (command==0xc7) wait=Byte()!=0;
                    else if (command==0xd4)
                    {
                        repeat=Byte(); loopStart=at;
                        if (repeat==0) throw Invalid();
                    }
                    else if (command==0xfc)
                    {
                        if (repeat<=0 || loopStart<0) throw Invalid();
                        if (--repeat>0) at=loopStart;
                    }
                    else if (command==0xff)
                    {
                        notes.RemoveAll(n=>n.Wave.Loop>=0 && n.End==int.MaxValue);
                        Advance(resolution*tempo*((stop-origin)/ZRate+1)/60+1);
                        break;
                    }
                    else
                    {
                        bool ramp=command==0xa3;
                        bool range=command==0xa0;
                        int control=ramp || range ? Byte() : command;
                        if (control is not (0xc0 or 0xc1 or 0xc3 or 0xc4 or 0xc5 or 0xca or 0xcb or 0xcd or 0xd0 or 0xd3 or 0xdc or 0xd5)) throw Invalid();
                        int value;
                        if (range)
                        {
                            int min=SignedShort(),max=SignedShort();
                            if (min>max) throw Invalid();
                            value=random.Next(min,max+1);
                        }
                        else value=control==0xc4 ? unchecked((sbyte)Byte()) : Byte();
                        if (value>127 || value<(control==0xc4 ? -128 : 0) ||
                            control==0xc3 && value!=0 || control==0xd3 && value==126) throw Invalid();
                        int length=ramp ? Byte()<<8 | Byte() : 0;
                        controls[control]=new Control { From=controls[control].Value(tick),To=value,Tick=tick,Length=length };
                    }
                }
            }
        }

        static short[] Mix(SoundBank bank,ZTimeline clock,bool gesture)
        {
            if (clock.Duration<1 || clock.Duration>(gesture ? GestureFrames : 1200)) throw Invalid();
            int Tick(int frame) => gesture ? ZTick(frame) : frame;
            int duration=gesture ? ZTick(GestureFrames) : clock.Duration;
            var stereo=new float[2*(ZRate*duration/30)];
            int count=0;
            foreach (var cue in clock.Events)
            {
                if (cue.Code is not (96 or 104)) continue;
                if (++count>64 || (uint)cue.Args[2]>255) throw Invalid();
                // Only group 12 has a known base (SE_BT_001). Groups 9 and 15 are ordinary battle groups too (15 plays in 164 battle
                // sequences, Marshadow's seq 984 frame 123 among them), but their base in the sound table is not mapped yet, so
                // their cues are skipped rather than read as a group-12 index.
                if ((cue.Args[0]>>16) is 9 or 15) continue;
                var (track,voices,volume)=bank.Sound(cue.Args[0]);
                int stop=duration*ZRate/30,fade=0;
                foreach (var end in clock.Events)
                {
                    if (end.AttackScript!=cue.AttackScript || end.Start<=cue.Start || end.Group!=cue.Group || end.Code is not (104 or 105)) continue;
                    if (end.Code==105 && cue.Code==104)
                    {
                        if ((uint)end.Args[0]>5000) throw Invalid();
                        fade=end.Args[0]*ZRate/1000;
                        stop=Math.Min(stop,Tick(end.Start)*ZRate/30+fade);
                    }
                    break;
                }
                Sequence(track,voices,stereo,Tick(cue.Start)*ZRate/30,stop,fade,volume*cue.Args[2]/100);
            }
            double peak=32768;
            foreach (float v in stereo) peak=Math.Max(peak,Math.Abs(v));
            return Array.ConvertAll(stereo,v=>(short)Math.Round(v*32767/peak));
        }
    }
}
