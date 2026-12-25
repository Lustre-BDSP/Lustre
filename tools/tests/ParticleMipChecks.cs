// PC platform layer: synthetic move-bank mip ranges.
using System;
using System.IO;
using PcConvert;

internal static class ParticleMipChecks
{
    internal static void Run()
    {
        // A rectangular BC4 chain with unrelated colours and a nonzero bank
        // origin. The last two levels are smaller than a compression block.
        const int bank=32,header=64,table=224,first=512;
        byte[] file=new byte[first+4*512];
        void Word(int offset,int value)=>BitConverter.GetBytes(value).CopyTo(file,header+offset);
        void Offset(int level,long value)=>BitConverter.GetBytes(value-bank).CopyTo(file,table+level*8);
        Word(22,4);
        Word(28,0x1d01);
        Word(36,8);
        Word(40,4);
        Word(48,1);
        Word(52,1);
        for (int i=0;i<4;i++)
        {
            int data=first+i*512;
            Offset(i,data);
            file[data]=(byte)(20+40*i);
            file[data+8]=99;
        }
        TrinityTexture Read()=>TrinityTexture.ParticleMips(file,header,bank,table,first,file.Length);
        var image=Read();
        if (image.MipCount!=4 || image.Mip(0)!=image.Pixels || image.Pixels[16]!=99)
            throw new Exception("Top particle mip lost");
        int[] sizes={128,32,8,4};
        for (int i=0;i<4;i++)
            if (image.Mip(i).Length!=sizes[i] || image.Mip(i)[0]!=20+40*i || image.Mip(i)[3]!=255)
                throw new Exception("Particle mip offset or edge block disagrees with supplied level");
        void Reject()
        {
            try { Read(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted a malformed particle mip chain");
        }
        Offset(2,first+512);
        Reject();
        Offset(2,long.MaxValue);
        Reject();
        Offset(2,first+1024);
        Word(22,5);
        Reject();
        Word(22,1);
        if (Read().MipCount!=1) throw new Exception("Generated extra levels for a single mip");
        // Distortion maps are signed: -1, 0 and 1 in the first block's endpoints, half-way steps between them.
        Word(28,0x1d02);
        file[first]=0x81;      // -127
        file[first+1]=0x7f;    // 127: six-value mode, indices 6 and 7 are the constants -1 and 1
        for (int i=2;i<8;i++) file[first+i]=0;
        file[first+2]=0b00_111_110|0b01<<6;      // texels 6, 7, then 1
        var signed=Read();
        float At(int x)=>TrinityTexture.SignedSample(signed.Pixels[4*x]);
        if (!signed.Signed || At(0)!=-1 || At(1)!=1 || At(2)!=1 || At(3)!=-1 || TrinityTexture.SignedSample(128)!=0)
            throw new Exception("Signed distortion map read as unsigned");
        Word(28,0x1d01);
        if (Read().Signed) throw new Exception("Unsigned particle map read as signed");
    }
}
