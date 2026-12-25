// PC platform layer: the HOME colour fits.
// The numbers are data the player carries, StreamingAssets/Lustre/colours/home-fits.tsv, which describes its own format: as array
// literals here they made each Unity compile of this assembly take minutes. They are least-squares RGB transforms fitted by
// Lustre's own scripts. Base and alternate forms have independent fits, and so do normal and shiny looks.
using System;
using System.Collections.Generic;
using System.IO;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal static class TrinityColorFits
    {
        internal const string FileName="home-fits.tsv";
        // The folder of the file, set by the player at start-up (PcShipped) and by the offline checks.
        internal static Func<string> Folder;

        sealed class Table
        {
            // species and form are -1 in the record of the game's own fit
            internal readonly Dictionary<(string game,bool shiny,int species,int form),(double[] matrix,short[] residuals)> Forms=new();
            internal readonly Dictionary<(string game,bool shiny,int species,int form),(string material,double[] matrix,short[] residuals)[]> Parts=new();
        }

        static Table table;
        static readonly object gate=new();

        static Table Data
        {
            get
            {
                if (table!=null) return table;
                lock (gate)
                {
                    if (table!=null) return table;
                    string path=Path.Combine(Folder?.Invoke() ?? "",FileName);
                    if (!File.Exists(path))
                        throw new FileNotFoundException("This player is incomplete: StreamingAssets/Lustre/colours/"+FileName+" is missing.",path);
                    return table=Read(File.ReadAllBytes(path));
                }
            }
        }

        // A female without fits of her own takes the male's: Hisuian Sneasel's two share their pictures.
        static int Look(string game,int species,int look,bool shiny)
        {
            var key=(game,shiny,species,look);
            return look<SexLooks.Female || Data.Forms.ContainsKey(key) || Data.Parts.ContainsKey(key) ? look : SexLooks.Form(look);
        }

        /// <summary>A game's fit of a form; the game's own where the form has none.</summary>
        internal static (double[] matrix,short[] residuals) Select(string game,int species,int form)
        {
            form=Look(game,species,form,false);
            var forms=Data.Forms;
            if (!forms.TryGetValue((game,false,-1,-1),out var common))
                throw new ArgumentException("Unknown color source",nameof(game));
            return forms.TryGetValue((game,false,species,form),out var own) ? own : common;
        }

        /// <summary>A shiny's fit, or nulls. A normal palette fit can clip a rare palette to an unrelated hue, so without a reliable
        /// match the source keeps its palette.</summary>
        internal static (double[] matrix,short[] residuals) Shiny(string game,int species,int form)
        {
            // Violet forms HOME has no shiny model of (the Teal Mask and Indigo Disk species, Bloodmoon Ursaluna) share one map, fitted on
            // Violet's other shinies. On species left out of that fit it brings the median distance to HOME from 12.4 to 8.1.
            if (game=="sv" && ((species,form)==(901,1) || species is >=1011 and <=1025)) return Data.Forms[("sv",true,-1,-1)];
            return Data.Forms.GetValueOrDefault((game,true,species,Look(game,species,form,true)));
        }

        /// <summary>Fits of single materials, for the forms whose materials share a source colour that HOME splits. The form's own
        /// fit serves every other material.</summary>
        internal static (string material,double[] matrix,short[] residuals)[] Parts(string game,int species,int form,bool shiny) =>
            Data.Parts.GetValueOrDefault((game,shiny,species,Look(game,species,form,shiny))) ?? Array.Empty<(string,double[],short[])>();

        /// <summary>The number of forms and of materials with a fit of their own (the offline checks).</summary>
        internal static (int forms,int materials) Count(byte[] file)
        {
            var read=Read(file);
            int materials=0;
            foreach (var list in read.Parts.Values) materials+=list.Length;
            return (read.Forms.Count,materials);
        }

        static Table Read(byte[] file)
        {
            var result=new Table();
            var parts=new Dictionary<(string,bool,int,int),List<(string,double[],short[])>>();
            var games=new Dictionary<string,string>(StringComparer.Ordinal);
            var residuals=new List<short>();
            int at=0,line=0;
            InvalidDataException Bad(string what)=>new($"{FileName}, line {line}: {what}");
            string Word()
            {
                int start=at;
                while (at<file.Length && file[at]!='\t' && file[at]!='\n') at++;
                string text=System.Text.Encoding.ASCII.GetString(file,start,at-start);
                if (at>=file.Length || file[at]!='\t') throw Bad("a column is missing");
                at++;
                return text;
            }
            // Digits are read as an integer over a power of ten. Both are exact, so the quotient is the double nearest to the decimal,
            // the same on every runtime.
            double Number()
            {
                bool negative=at<file.Length && file[at]=='-';
                if (negative) at++;
                long digits=0,scale=1;
                int count=0;
                bool fraction=false;
                for (;at<file.Length;at++)
                {
                    int c=file[at];
                    if (c=='.' && !fraction) { fraction=true; continue; }
                    if (c<'0' || c>'9') break;
                    if (++count>15) throw Bad("a number is too long");
                    digits=digits*10+c-'0';
                    if (fraction) scale*=10;
                }
                if (count==0) throw Bad("a number is missing");
                double value=(double)digits/scale;
                return negative ? -value : value;
            }
            int Whole(string text)
            {
                if (text=="*") return -1;
                if (int.TryParse(text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int n)) return n;
                throw Bad("a species or form is not a number");
            }
            while (at<file.Length)
            {
                line++;
                if (file[at]=='#' || file[at]=='\n' || file[at]=='\r')
                {
                    while (at<file.Length && file[at]!='\n') at++;
                    at++;
                    continue;
                }
                string game=Word(),look=Word();
                if (!games.TryGetValue(game,out var shared)) games.Add(game,shared=game);
                if (look!="normal" && look!="shiny") throw Bad("the look is neither normal nor shiny");
                var key=(shared,look=="shiny",Whole(Word()),Whole(Word()));
                string material=Word();
                var matrix=new double[12];
                for (int i=0;i<12;i++)
                {
                    matrix[i]=Number();
                    if (at>=file.Length || file[at]!=(i<11 ? ' ' : '\t')) throw Bad("a matrix has 12 numbers");
                    at++;
                }
                short[] shifts=null;
                if (at+1<file.Length && file[at]=='-' && (file[at+1]=='\n' || file[at+1]=='\r')) at++;
                else
                {
                    residuals.Clear();
                    while (true)
                    {
                        double n=Number();
                        if (n!=(short)n) throw Bad("a residual is no 16 bit integer");
                        residuals.Add((short)n);
                        if (at>=file.Length || file[at]!=' ') break;
                        at++;
                    }
                    shifts=residuals.ToArray();
                }
                if (at<file.Length && file[at]=='\r') at++;     // (a checkout with Windows line ends)
                if (at<file.Length && file[at]!='\n') throw Bad("text after the last column");
                at++;
                if (material=="-")
                {
                    if (!result.Forms.TryAdd(key,(matrix,shifts))) throw Bad("a second fit of one form");
                    continue;
                }
                if (!parts.TryGetValue(key,out var list)) parts.Add(key,list=new());
                list.Add((material,matrix,shifts));
            }
            foreach (var pair in parts) result.Parts.Add(pair.Key,pair.Value.ToArray());
            return result;
        }
    }
}
