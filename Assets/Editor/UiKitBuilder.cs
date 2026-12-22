using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools → 介面 → 重新產生介面圖形
/// Draws the small white pictures every screen shares (UiKit) into Assets/Resources/UIKit. Only writes those files.
/// </summary>
public static class UiKitBuilder
{
    const string Dir = "Assets/Resources/UIKit";
    const float R = UiKit.SpriteRadius;

    [MenuItem("Tools/介面/重新產生介面圖形")]
    static void Menu() => Debug.Log(Build());

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行。");
        Directory.CreateDirectory(Dir);
        var slice = Vector4.one * (R + 4);
        Draw("Panel", 64, 64, p => RoundBox(p, 32, 32, 32, 32, R), slice);
        Draw("Outline", 64, 64, p => Shell(RoundBox(p, 32, 32, 32, 32, R), 5), slice);
        Draw("Disc", 256, 256, p => Circle(p, 128, 128, 127));
        Draw("Ring", 256, 256, p => Shell(Circle(p, 128, 128, 127), 18));
        Draw("RingThick", 128, 128, p => Shell(Circle(p, 64, 64, 63), 15));
        Draw("Zigzag", 20, 14, p => 1.5f + 11.5f * Mathf.Abs(p.x - 10) / 10 - p.y, repeat: true);
        Draw("Dash", 20, 4, p => Mathf.Abs(p.x - 10) - 4, repeat: true);   // 8 on, 12 off = 4 m : 6 m
        Draw("Hazard", 32, 32, p => Mathf.Abs(Mathf.Repeat(p.x + p.y, 32) - 16) - 8, repeat: true);

        // icons, 96 × 96, y up
        Draw("IconMeal", 96, 96, p => Mathf.Min(
            Cut(RoundBox(p, 48, 32, 38, 22, 10), Box(p, 48, 38, 7, 7)),
            Mathf.Min(RoundBox(p, 48, 64, 42, 7, 5), Shell(RoundBox(p, 48, 76, 15, 11, 7), 6))));
        Draw("IconGift", 96, 96, p => Mathf.Min(
            Cut(Mathf.Min(RoundBox(p, 48, 30, 32, 22, 5), RoundBox(p, 48, 61, 39, 8, 4)), Box(p, 48, 40, 5, 34)),
            Mathf.Min(Shell(Circle(p, 36, 79, 11), 6), Shell(Circle(p, 60, 79, 11), 6))));
        Draw("IconPin", 96, 96, p => Cut(
            Mathf.Min(Circle(p, 48, 60, 28), Triangle(p, new(48, 6), new(72.5f, 46.5f), new(23.5f, 46.5f))), Circle(p, 48, 60, 11)));
        Draw("IconClock", 96, 96, p => Mathf.Min(Shell(Circle(p, 48, 48, 42), 9),
            Mathf.Min(Segment(p, new(48, 48), new(48, 71), 4.5f), Segment(p, new(48, 48), new(64, 48), 4.5f))));
        Draw("IconShield", 96, 96, p => Mathf.Max(Mathf.Max(
            Mathf.Max(Circle(p, 14, 62, 72), Circle(p, 82, 62, 72)), p.y - 84), Mathf.Abs(p.x - 48) - 35));
        Draw("IconCheck", 96, 96, p => Mathf.Min(Segment(p, new(18, 48), new(39, 26), 8), Segment(p, new(39, 26), new(78, 71), 8)));
        Draw("IconCross", 96, 96, p => Mathf.Min(Segment(p, new(22, 22), new(74, 74), 8), Segment(p, new(22, 74), new(74, 22), 8)));
        AssetDatabase.SaveAssets();
        return "介面圖形：已寫入 " + Dir + "。";
    }

    // signed distances in pixels, negative inside
    static float Circle(Vector2 p, float x, float y, float r) => (p - new Vector2(x, y)).magnitude - r;
    static float Box(Vector2 p, float x, float y, float hw, float hh) => Mathf.Max(Mathf.Abs(p.x - x) - hw, Mathf.Abs(p.y - y) - hh);
    static float RoundBox(Vector2 p, float x, float y, float hw, float hh, float r)
    {
        float dx = Mathf.Abs(p.x - x) - hw + r, dy = Mathf.Abs(p.y - y) - hh + r;
        return new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - r;
    }
    static float Shell(float d, float width) => Mathf.Max(d, -d - width);
    static float Cut(float d, float hole) => Mathf.Max(d, -hole);
    static float Segment(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        var ab = b - a;
        return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude - r;
    }
    static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)   // counter-clockwise
    {
        static float Side(Vector2 p, Vector2 u, Vector2 v) { var e = (v - u).normalized; return e.y * (p.x - u.x) - e.x * (p.y - u.y); }
        return Mathf.Max(Side(p, a, b), Mathf.Max(Side(p, b, c), Side(p, c, a)));
    }
    static void Draw(string name, int w, int h, Func<Vector2, float> distance, Vector4 border = default, bool repeat = false)
    {
        const int ss = 4;
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float a = 0;
            for (int j = 0; j < ss; j++) for (int i = 0; i < ss; i++)
                a += Mathf.Clamp01(.5f - distance(new Vector2(x + (i + .5f) / ss, y + (j + .5f) / ss)));
            pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255 / (ss * ss)));
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        string path = $"{Dir}/{name}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spriteBorder = border;
        ti.spritePixelsPerUnit = 100;
        ti.mipmapEnabled = !repeat && border == default && w == h;   // discs, rings and icons are shown much smaller than drawn
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.wrapModeU = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        ti.wrapModeV = repeat && w == h ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;   // strips tile in x only
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        var settings = new TextureImporterSettings();
        ti.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;   // needed for tiled and sliced images
        ti.SetTextureSettings(settings);
        ti.SaveAndReimport();
    }
}
