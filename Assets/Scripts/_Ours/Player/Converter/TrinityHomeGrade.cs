// PC platform layer: match the builder's HOME color fit during model conversion.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PcConvert
{
    internal static class TrinityHomeGrade
    {
        static readonly Regex Face = new(@"eye|mouth|tongue|teeth|fang|kuchi|_me\b|iris|pupil|highlight",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Z-A, Violet and Arceus model the eyeballs on their own, without skin around them. A body's grade tints them (Tepig's
        // black eyes turned orange), so they keep their colours. Older games' panels hold skin and are blended below.
        static readonly Regex Eyeball = new(@"^(?:[lr]_?)?eye",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Eyes painted in the body's own colours, where the grade is closer to HOME (Gimmighoul's coins, Melmetal's nut).
        static readonly HashSet<(int species,int form)> PaintedEyes = new()
        {
            (26,2), (79,1), (80,2), (94,1), (199,1), (212,1), (303,1), (354,1), (428,1), (510,0), (604,1), (613,0), (653,0),
            (654,0), (655,0), (692,0), (721,0), (748,0), (782,0), (809,0), (854,0), (854,1), (855,0), (855,1), (863,0), (900,0),
            (912,0), (932,0), (975,0), (999,0), (999,1), (1000,0), (1012,0), (1012,1),
        };

        // Field and battle prefabs share the common colour bundles. Classify by
        // bundle, not the embedded texture number (shared across some forms).
        static readonly Regex Common = new(@"(?:^|/)pokemons/common/pm([0-9]{4})_([0-9]{2})_0([01])$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static (int species,int form,bool shiny)? CommonModel(string path)
        {
            var m = Common.Match(path.Replace('\\','/'));
            if (!m.Success) return null;
            int species = int.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
            if (species < 1 || species > 493) return null;
            return (species,int.Parse(m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture),m.Groups[3].Value=="1");
        }

        // Luminescent repacks some species (Charizard, Raichu, Lucario): both variants' maps in one bundle, told apart by the
        // texture's name. The game's own bundles of this name hold meshes and no colour map.
        static readonly Regex Packed = new(@"(?:^|/)pokemons/common/pm([0-9]{4})_([0-9]{2})$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static (int species,int form)? PackedModel(string path)
        {
            var m = Packed.Match(path.Replace('\\','/'));
            if (!m.Success) return null;
            int species = int.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
            return species < 1 || species > 493 ? null : (species,int.Parse(m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>The bundle may have a copy in HOME's colours.</summary>
        internal static bool MayGrade(string path) => CommonModel(path).HasValue || PackedModel(path).HasValue;

        internal static bool IsAlbedo(string name) =>
            name.EndsWith("_col",StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("_col_rare",StringComparison.OrdinalIgnoreCase);

        // Light drawn over the body: Slugma's and Magcargo's glow, Magby's flame, Palkia's pearls, Cresselia's aurora. HOME keeps
        // their colours. The other light sheets (Marill's tail, Manaphy's antennae) are plain black, see Dark.
        static readonly Regex Light = new(@"^pm(?:0218_00_00_BodyB|0219_00_00_BodyC|0239_00_00_BodyB|0484_00_00_BodyC|0488_00_00_BodyC)_col",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The light itself comes from other maps. Lifting the black underneath would lay a haze over it.
        static bool Dark(TrinityTexture image)
        {
            var p = image.Pixels;
            for (int i = 0; i < p.Length; i++) if (i%4 != 3 && p[i] > 2) return false;
            return true;
        }

        // The two wing layers share an emission tint in both variants.
        // Fit the secondary stripe after emission compositing, otherwise the
        // common tint buries the colour contrast in the supplied reference.
        internal static void WingContrast(TrinityTexture color,byte[] layers)
        {
            if (layers==null) return;
            var pixels=color.Pixels;
            for (int i=0;i<pixels.Length;i+=4)
            {
                double weight=layers[i+1]/255d;
                if (weight==0) continue;
                pixels[i]=(byte)Math.Round(pixels[i]*(1-.0962*weight));
                pixels[i+1]=(byte)Math.Round(pixels[i+1]*(1-.3826*weight));
                pixels[i+2]=(byte)Math.Round(pixels[i+2]*(1-.8*weight));
            }
        }

        internal static void ApplyCommon((int species,int form,bool shiny) model, Dictionary<string,TrinityTexture> maps)
        {
            var body = new HashSet<string>();
            var face = new HashSet<string>();
            foreach (string name in maps.Keys)
                if (!Light.IsMatch(name)) (Face.IsMatch(name) ? face : body).Add(name);
            ApplyMaps(maps,body,face,("bdsp",model.species,model.form),model.shiny);
        }

        internal static void ApplyPacked((int species,int form) model, Dictionary<string,TrinityTexture> maps)
        {
            foreach (bool shiny in new[]{false,true})
            {
                var variant = new Dictionary<string,TrinityTexture>();
                foreach (var map in maps)
                    if (map.Key.EndsWith("_rare",StringComparison.OrdinalIgnoreCase) == shiny) variant.Add(map.Key,map.Value);
                if (variant.Count != 0) ApplyCommon((model.species,model.form,shiny),variant);
            }
        }

        static int Cell(byte[] p, int i) => (p[i] >> 3)*1024 + (p[i+1] >> 3)*32 + (p[i+2] >> 3);

        internal static void Apply(TrinityModel model, Dictionary<string,TrinityTexture> maps,
            (string game,int species,int form) source = default, bool shiny = false)
        {
            var body = new HashSet<string>();
            var face = new HashSet<string>();
            foreach (var part in model.Parts)
            {
                // The fits compare shaded body colours. A self-lit sheet (flames, stars) takes no light, and its hues lie
                // far outside them: Galarian Moltres' pink fire came out teal.
                if (model.Surfaces.TryGetValue(part.Material,out var surface) && surface.SelfLit) continue;
                if (Face.IsMatch(part.Material) || Face.IsMatch(part.Shape ?? "")) face.Add(part.Material);
                else body.Add(part.Material);
            }
            face.ExceptWith(body);
            if (source.game is "za" or "sv" or "la" && !PaintedEyes.Contains((source.species,source.form)))
                face.RemoveWhere(name => Eyeball.IsMatch(name));
            // A lid picture is skin, unless it has the colour of an eyeball (Froakie's, around its narrow pupils).
            foreach (var (name,surface) in model.Surfaces)
                if (maps.ContainsKey(TrinityBattleModel.LidOf+name) && surface.OneLid(out _,out string tint,out _) &&
                    !(surface.Colors.TryGetValue(tint,out var lid) && lid.Take(3).Any(v => v<1) && model.Surfaces.Values.Any(s =>
                        s.Colors.TryGetValue("BaseColorLayer1",out var ball) && ball.Take(3).SequenceEqual(lid.Take(3)))))
                    face.Add(TrinityBattleModel.LidOf+name);
            ApplyMaps(maps,body,face,source,shiny);
        }

        static void ApplyMaps(Dictionary<string,TrinityTexture> maps, HashSet<string> body, HashSet<string> face,
            (string game,int species,int form) source,bool shiny)
        {
            var fit = shiny ? TrinityColorFits.Shiny(source.game,source.species,source.form)
                : TrinityColorFits.Select(source.game ?? "za",source.species,source.form);
            // A few forms give one source colour two HOME colours on different materials. Those materials have their own fit, as do
            // eye panels the body's grade does not suit. BDSP's are named by the end of the texture's name ("Eye_col").
            var parts = new Dictionary<string,(double[] matrix,short[] residuals)>();
            foreach (var part in TrinityColorFits.Parts(source.game ?? "za",source.species,source.form,shiny))
            foreach (string name in maps.Keys)
                if ((body.Contains(name) || face.Contains(name)) && (name == part.material || source.game == "bdsp" &&
                    (name.EndsWith("_"+part.material,StringComparison.Ordinal) || name.EndsWith("_"+part.material+"_rare",StringComparison.Ordinal))))
                    parts[name] = (part.matrix,part.residuals);
            if (fit.matrix == null && parts.Count == 0) return;
            // A face panel may include skin around the mouth or eyes. Fade
            // the correction with Manhattan distance to the opaque body palette.
            var distance = new byte[32768];
            var pending = new Queue<int>();
            Array.Fill(distance,(byte)4);
            foreach (string name in body)
            {
                if (parts.ContainsKey(name) || !maps.TryGetValue(name,out var image)) continue;
                var p = image.Pixels;
                for (int i = 0; i < p.Length; i += 4)
                {
                    if (p[i+3] < 128) continue;
                    int cell = Cell(p,i);
                    if (distance[cell] == 0) continue;
                    distance[cell] = 0;
                    pending.Enqueue(cell);
                }
            }
            while (pending.Count != 0)
            {
                int c = pending.Dequeue();
                byte next = (byte)(distance[c]+1);
                if (next >= 4) continue;
                void Visit(int cell)
                {
                    if (distance[cell] <= next) return;
                    distance[cell] = next;
                    pending.Enqueue(cell);
                }
                for (int step = 1; step <= 1024; step *= 32)
                {
                    int axis = c/step % 32;
                    if (axis != 0) Visit(c-step);
                    if (axis != 31) Visit(c+step);
                }
            }
            var shared = new Dictionary<int,int>();
            foreach (var item in maps)
            {
                bool keyed = face.Contains(item.Key);
                if (!keyed && !body.Contains(item.Key) || Dark(item.Value)) continue;
                bool own = parts.TryGetValue(item.Key,out var used);
                if (!own) used = fit;
                if (used.matrix == null) continue;
                var cache = own ? new Dictionary<int,int>() : shared;
                var p = item.Value.Pixels;
                for (int i = 0; i < p.Length; i += 4)
                {
                    int blend = keyed && !own ? Math.Min(3,4-distance[Cell(p,i)]) : 3;
                    if (blend == 0) continue;
                    int key = p[i] | p[i+1]<<8 | p[i+2]<<16;
                    if (!cache.TryGetValue(key,out int rgb))
                    {
                        rgb = Correct(p[i],p[i+1],p[i+2],used);
                        if (cache.Count < 65536) cache.Add(key,rgb);
                    }
                    for (int channel = 0; channel < 3; channel++, rgb >>= 8)
                        p[i+channel] = (byte)(((3-blend)*p[i+channel]+blend*(rgb&255)+1)/3);
                }
            }
        }

        const int Grid = 17*17*17*3;

        // Two kinds of residuals follow the matrix. The full grid is a game's fallback. A form's own fit has a few anchors
        // instead: the Gaussian width in 0.001, then each anchor's source colour (0-255) and its shift (0.001). They bend
        // the matrix near the palette's own colours, where parts change hue in different ways, and fade out away from them.
        internal static int Correct(byte red, byte green, byte blue, (double[] matrix,short[] residuals) fit)
        {
            var (Fit,Residuals) = fit;
            double r = red/255d, g = green/255d, b = blue/255d;
            Span<double> rgb = stackalloc double[3];
            for (int c = 0; c < 3; c++)
            {
                int row = c*4;
                rgb[c] = Fit[row]*r+Fit[row+1]*g+Fit[row+2]*b+Fit[row+3];
            }
            if (Residuals != null && Residuals.Length == Grid)
            {
                int x = Math.Min(15,(int)(r*16)), y = Math.Min(15,(int)(g*16)), z = Math.Min(15,(int)(b*16));
                double u = r*16-x, v = g*16-y, w = b*16-z;
                for (int i = 0; i <= 1; i++)
                for (int j = 0; j <= 1; j++)
                for (int k = 0; k <= 1; k++)
                {
                    int index = ((x+i)*17+y+j)*17+z+k;
                    double weight = (i == 0 ? 1-u : u)*(j == 0 ? 1-v : v)*(k == 0 ? 1-w : w);
                    for (int c = 0; c < 3; c++) rgb[c] += weight*(Residuals[index*3+c]/1000d);
                }
            }
            else if (Residuals != null)
            {
                double width = Residuals[0]/1000d, falloff = -.5/(width*width), total = Background;
                Span<double> shift = stackalloc double[3];
                shift.Clear();
                for (int i = 1; i+5 < Residuals.Length; i += 6)
                {
                    double dr = r-Residuals[i]/255d, dg = g-Residuals[i+1]/255d, db = b-Residuals[i+2]/255d;
                    double weight = Math.Exp(falloff*(dr*dr+dg*dg+db*db));
                    total += weight;
                    for (int c = 0; c < 3; c++) shift[c] += weight*(Residuals[i+3+c]/1000d);
                }
                for (int c = 0; c < 3; c++) rgb[c] += shift[c]/total;
            }
            int result = 0;
            for (int c = 0; c < 3; c++) result |= Math.Min(255,Math.Max(0,(int)(rgb[c]*255+.5))) << (8*c);
            return result;
        }

        // The matrix alone counts this much against the anchors' weights.
        const double Background = .05;
    }
}
