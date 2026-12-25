// Authored regression fixture: creates its own pixels; copied into an isolated editor project by run_unity_serialized.py.
using System;
using UnityEditor;
using UnityEngine;

public static class UnitySerializedFixture
{
    const string Dir = "Assets/SyntheticD7";
    static void Need(bool ok, string message) { if (!ok) throw new Exception(message); }

    static string Wraps(Texture texture) => ((int)texture.wrapModeU) + "/" + ((int)texture.wrapModeV) + "/" + ((int)texture.wrapModeW);

    static void CreateCubeControl()
    {
        string path = Dir + "/cube_control.asset";
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        bool fresh = cube == null;
        if (fresh)
        {
            cube = new Cubemap(4, TextureFormat.RGBA32, false) { name = "SyntheticCubeControl" };
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            for (int f = 0; f < 6; f++) cube.SetPixels(pixels, (CubemapFace)f);
            cube.Apply(false, false);
        }
        cube.filterMode = FilterMode.Point; cube.anisoLevel = 3; cube.mipMapBias = 0.125f;
        cube.wrapModeU = TextureWrapMode.Clamp; cube.wrapModeV = TextureWrapMode.Repeat; cube.wrapModeW = TextureWrapMode.Mirror;
        UnityEngine.Debug.Log("SERIALIZED_CUBEMAP_CONTROL_ASSIGNED requestedUVW=1/0/2 actualUVW=" + Wraps(cube));
        if (fresh) AssetDatabase.CreateAsset(cube, path);
        else EditorUtility.SetDirty(cube);
    }

    public static void CreateTemplates()
    {
        try
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "SyntheticD7");
            EditorSettings.serializationMode = SerializationMode.Mixed;
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/texture_template.asset") == null)
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { name = "SyntheticTextureTemplate" };
                texture.SetPixels32(new[] { new Color32(1, 2, 3, 255), new Color32(4, 5, 6, 255), new Color32(7, 8, 9, 255), new Color32(10, 11, 12, 255) });
                texture.Apply(false, false);
                AssetDatabase.CreateAsset(texture, Dir + "/texture_template.asset");
            }
            if (AssetDatabase.LoadAssetAtPath<Cubemap>(Dir + "/cube_template.asset") == null)
            {
                var cube = new Cubemap(2, TextureFormat.RGBA32, false) { name = "SyntheticCubeTemplate" };
                for (int f = 0; f < 6; f++) cube.SetPixels(new[] { Color.red, Color.green, Color.blue, Color.white }, (CubemapFace)f);
                cube.Apply(false, false);
                AssetDatabase.CreateAsset(cube, Dir + "/cube_template.asset");
            }
            CreateCubeControl();
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("UNITY_SERIALIZED_TEMPLATES_DONE");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static T Load<T>(string name) where T : UnityEngine.Object
    {
        string path = Dir + "/" + name;
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        Need(asset != null, "Cannot import " + path + " as " + typeof(T).Name);
        return asset;
    }

    // Cubemaps may normalize their wrap modes in the engine. Compare their effective modes with a control made via public
    // setters; Python separately requires the written raw modes to equal 1/0/2 exactly. Texture2D keeps the direct assertion.
    static void Sampler(Texture texture, Texture wrapControl = null)
    {
        string actual = Wraps(texture), expected = wrapControl == null ? "1/0/2" : Wraps(wrapControl);
        UnityEngine.Debug.Log("SERIALIZED_SAMPLER name=" + texture.name + " actualUVW=" + actual + " expectedUVW=" + expected
            + " source=" + (wrapControl == null ? "requested" : "engine-authored cube control"));
        Need(texture.filterMode == FilterMode.Point && texture.anisoLevel == 3, "Filter/aniso mismatch: " + texture.name);
        Need(Math.Abs(texture.mipMapBias - 0.125f) < 0.00001f, "Mip bias mismatch: " + texture.name);
        Need(actual == expected, "Wrap mismatch: " + texture.name + " actualUVW=" + actual + " expectedUVW=" + expected);
    }

    static void Pixel(Color32 got, int r, int g, int b, string where)
    {
        Need(got.r == r && got.g == g && got.b == b && got.a == 255,
            where + ": got " + got + ", expected (" + r + "," + g + "," + b + ",255)");
    }

    public static void Verify()
    {
        try
        {
            var texture = Load<Texture2D>("texture_rewritten.asset");
            Need(texture.width == 4 && texture.height == 2 && texture.format == TextureFormat.RGBA32 && texture.mipmapCount == 1 && texture.isReadable,
                "Texture dimensions/format/mips/readability mismatch");
            Sampler(texture);
            var pixels = texture.GetPixels32(); Need(pixels.Length == 8, "Texture data length");
            for (int y = 0; y < 2; y++) for (int x = 0; x < 4; x++)
                Pixel(pixels[y * 4 + x], 20 + x * 40, 30 + y * 60, 50 + x * 3 + y * 7, "Texture (" + x + "," + y + ")");
            var control = Load<Cubemap>("cube_control.asset");
            Need(control.width == 4 && control.format == TextureFormat.RGBA32, "Cube control dimensions/format mismatch");
            UnityEngine.Debug.Log("SERIALIZED_CUBEMAP_CONTROL_IMPORTED requestedUVW=1/0/2 actualUVW=" + Wraps(control));
            Sampler(control, control);
            var cube = Load<Cubemap>("cube_rewritten.asset");
            Need(cube.width == 4 && cube.height == 4 && cube.format == TextureFormat.RGBA32 && cube.mipmapCount == 1 && cube.isReadable,
                "Cube dimensions/format/mips/readability mismatch");
            Sampler(cube, control);
            for (int f = 0; f < 6; f++)
            {
                var face = cube.GetPixels((CubemapFace)f); Need(face.Length == 16, "Cube face data length");
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
                    Pixel((Color32)face[y * 4 + x], 10 + f * 35, 20 + x * 15, 30 + y * 20, "Cube face " + f + " (" + x + "," + y + ")");
            }
            var stage = Load<Cubemap>("cube_readonly.asset");
            Need(stage.width == 4 && stage.height == 4 && stage.format == TextureFormat.RGBA32 && stage.mipmapCount == 1 && !stage.isReadable,
                "Readonly cube dimensions/format/mips/readability mismatch");
            Sampler(stage, control);
            UnityEngine.Debug.Log("UNITY_SERIALIZED_VERIFY_DONE: Texture2D 8 texels; Cubemap 6x16 texels; readonly cube output; all dimensions/formats/samplers correct");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
