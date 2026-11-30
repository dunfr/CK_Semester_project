using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Procedural textures and meshes for the reference orb effect (no shaders involved).</summary>
public static class OrbRefAssets
{
    public static bool Force;
    public const string Dir = "Assets/CK_Semester_Project/Cinematics/FuchsiaUlt/OrbCollection/Reference/";

    static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
    static float VNoise(float x, float y, int s)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

    public static Texture2D Tex(string name, int w, int h, Func<float, float, Color> f, bool repeat = false)
    {
        Directory.CreateDirectory(Dir);
        if (!Force && File.Exists(Dir + name + ".png")) return AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + name + ".png");
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = f((x + .5f) / w, (y + .5f) / h);
        t.SetPixels(px); t.Apply();
        var path = Dir + name + ".png";
        File.WriteAllBytes(path, t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Default; imp.alphaIsTransparency = true; imp.sRGBTexture = true;
        imp.mipmapEnabled = true; imp.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static Texture2D CrossStar() => Tex("T_Ref_CrossStar", 256, 256, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r2 = x * x + y * y;
        float core = Mathf.Exp(-r2 * 55f) + .45f * Mathf.Exp(-r2 * 7f);
        float hs = Mathf.Exp(-Mathf.Abs(y) * 70f) * Mathf.Pow(Mathf.Max(0, 1 - Mathf.Abs(x)), 2.4f);
        float vs = Mathf.Exp(-Mathf.Abs(x) * 70f) * Mathf.Pow(Mathf.Max(0, 1 - Mathf.Abs(y)), 2.4f);
        float a = Mathf.Clamp01(core + hs + vs);
        return new Color(1f, 1f - .22f * (1 - a), 1f - .12f * (1 - a), a);
    });

    public static Texture2D SoftDot() => Tex("T_Ref_SoftDot", 128, 128, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r2 = x * x + y * y;
        float a = Mathf.Clamp01(Mathf.Exp(-r2 * 7f) * 1.1f - .02f) * Smooth(1f, .8f, Mathf.Sqrt(r2));
        return new Color(1f, 1f, 1f, a);
    });

    public static Texture2D FlashDisc() => Tex("T_Ref_FlashDisc", 256, 256, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r = Mathf.Sqrt(x * x + y * y);
        float a = Smooth(1f, .4f, r) * Smooth(-.02f, .05f, y);
        var c = Color.Lerp(new Color(1f, .55f, .28f), Color.white, Smooth(.95f, .3f, r));
        c.a = a; return c;
    });

    public static Texture2D Bolt() => Tex("T_Ref_ForkedBolt", 128, 512, (u, v) => BoltPx(u, v), false);
    static Vector2[] boltMain, boltBranch1, boltBranch2;
    static Color BoltPx(float u, float v)
    {
        if (boltMain == null)
        {
            var rnd = new System.Random(7);
            Vector2[] Walk(Vector2 start, Vector2 end, int n, float amp)
            {
                var p = new Vector2[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n; var pt = Vector2.Lerp(start, end, t);
                    float env = Mathf.Sin(t * Mathf.PI);
                    pt.x += (float)(rnd.NextDouble() * 2 - 1) * amp * env;
                    p[i] = pt;
                }
                return p;
            }
            boltMain = Walk(new Vector2(.5f, 0), new Vector2(.5f, 1), 22, .17f);
            boltBranch1 = Walk(boltMain[8], new Vector2(.12f, boltMain[8].y + .3f), 7, .06f);
            boltBranch2 = Walk(boltMain[14], new Vector2(.9f, boltMain[14].y + .22f), 6, .06f);
        }
        float d = 9e9f;
        float Dist(Vector2[] pts)
        {
            float best = 9e9f;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = new Vector2(pts[i].x * 128f, pts[i].y * 512f); var b = new Vector2(pts[i + 1].x * 128f, pts[i + 1].y * 512f);
                var p = new Vector2(u * 128f, v * 512f); var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (p - (a + ab * t)).magnitude);
            }
            return best;
        }
        d = Mathf.Min(Dist(boltMain), Dist(boltBranch1) * 1.4f, Dist(boltBranch2) * 1.4f);
        float core = Mathf.Exp(-d * d / 2.4f), glow = .6f * Mathf.Exp(-d * d / 55f);
        float a2 = Mathf.Clamp01(core + glow);
        var col = Color.Lerp(new Color(.35f, .55f, 1f), Color.white, Mathf.Clamp01(core * 1.3f));
        col.a = a2; return col;
    }

    // Two-tone swoosh band: slate upper face and pale pink underside with ragged cut ends.
    public static Texture2D RibbonBand() => Tex("T_Ref_RibbonBand", 512, 128, (u, v) =>
    {
        float jag = VNoise(v * 9f, 3f, 11);
        float endA = Smooth(0f, .05f + jag * .10f, u) * Smooth(1f, .95f - VNoise(v * 7f, 9f, 5) * .12f, u);
        float edge = Smooth(0f, .05f + VNoise(u * 40f, 1f, 3) * .03f, v) * Smooth(1f, .95f - VNoise(u * 40f, 8f, 4) * .03f, v);
        bool top = v > .53f;
        Color c = top ? new Color(.30f, .32f, .44f) : new Color(.96f, .84f, .83f);
        float streak = VNoise(u * 60f, v * 3f, 2);
        c *= top ? Mathf.Lerp(.8f, 1.1f, streak) : Mathf.Lerp(.9f, 1.04f, streak);
        if (!top && VNoise(u * 120f, v * 6f, 8) > .83f) c *= .7f;
        c.a = endA * edge;
        return c;
    }, true);

    public static Texture2D SemiRing() => Tex("T_Ref_SemiRing", 512, 512, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r = Mathf.Sqrt(x * x + y * y);
        float core = Mathf.Exp(-Mathf.Pow((r - .9f) / .012f, 2));
        float halo = Mathf.Exp(-Mathf.Pow((r - .9f) / .06f, 2)) * .5f;
        float cut = Smooth(-.02f, .02f, y);
        var col = Color.Lerp(new Color(1f, .5f, .12f), new Color(1f, .93f, .8f), Mathf.Clamp01(core));
        col.a = Mathf.Clamp01(core + halo) * cut; return col;
    });

    public static Texture2D CrackRing() => Tex("T_Ref_CrackRing", 512, 512, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r = Mathf.Sqrt(x * x + y * y), th = Mathf.Atan2(y, x);
        float band = Smooth(.45f, .52f, r) * (1 - Smooth(.9f, .98f, r));
        float n = VNoise(th * 5f + 20f, r * 14f, 21) + .5f * VNoise(th * 12f, r * 30f, 22);
        float crack = 1 - Smooth(0f, .07f, Mathf.Abs(n * .66f - .5f));
        float rimHot = Mathf.Exp(-Mathf.Pow((r - .5f) / .018f, 2));
        float rimOut = Mathf.Exp(-Mathf.Pow((r - (.88f + .05f * VNoise(th * 8f, 0, 4))) / .02f, 2)) * .6f;
        float dots = VNoise(th * 40f, r * 60f, 33) > .86f ? 1f : 0f;
        float a = Mathf.Clamp01(band * (.18f + crack * 1.0f) + rimHot + rimOut + dots * band * .8f);
        var col = Color.Lerp(new Color(1f, .35f, .06f), new Color(1f, .85f, .5f), Mathf.Clamp01(crack * .7f + rimHot));
        col.a = a; return col;
    });

    public static Texture2D Scorch() => Tex("T_Ref_Scorch", 512, 512, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r = Mathf.Sqrt(x * x + y * y), th = Mathf.Atan2(y, x);
        float R = .72f + .2f * VNoise(th * 6f + 9f, 1f, 41) + .08f * Hash(Mathf.FloorToInt((th + 3.1416f) * 14f), 3, 42);
        float a = (1 - Smooth(R - .12f, R, r)) * .92f;
        return new Color(.05f, .025f, .03f, a);
    });

    public static Texture2D ImpactFan() => Tex("T_Ref_ImpactFan", 512, 512, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2, r = Mathf.Sqrt(x * x + y * y), th = Mathf.Atan2(y, x);
        float bins = Hash(Mathf.FloorToInt((th + 3.1416f) / 6.2832f * 120f), 5, 51);
        float L = .45f + .5f * Mathf.Pow(VNoise(th * 9f, 2f, 52), 1.3f) + bins * .12f;
        L *= Mathf.Lerp(.75f, 1.12f, Mathf.Clamp01(y * .5f + .5f)); // taller towards the top
        float a = (1 - Smooth(L - .25f, L, r)) * Smooth(0f, .08f, r);
        float streak = Mathf.Lerp(.55f, 1f, Hash(Mathf.FloorToInt((th + 3.1416f) / 6.2832f * 260f), 7, 53));
        var col = new Color(1f, .08f + .1f * (1 - r), .06f, a * streak);
        return col;
    });

    public static Texture2D InkSlit() => Tex("T_Ref_InkSlit", 256, 512, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2;
        float wob = (VNoise(y * 6f + 3f, 1f, 61) - .5f) * .25f + (VNoise(y * 20f, 4f, 62) - .5f) * .08f;
        float hw = .5f * Mathf.Pow(Mathf.Max(0, 1 - y * y), .6f) + wob;
        float a = 1 - Smooth(hw - .08f, hw, Mathf.Abs(x));
        return new Color(.03f, .01f, .015f, a * .98f);
    });

    public static Texture2D Blade() => Tex("T_Ref_SmokeBlade", 256, 256, (u, v) =>
    {
        float x = (u - .5f) * 2, y = (v - .5f) * 2;
        float d1 = Mathf.Sqrt(x * x + y * y) - .92f;
        float d2 = Mathf.Sqrt(x * x + (y - .5f) * (y - .5f)) - .85f;
        float shape = Mathf.Clamp01(Smooth(.02f, -.06f, d1) * Smooth(-.02f, .06f, d2));
        shape *= Mathf.Lerp(.7f, 1f, VNoise(u * 12f, v * 12f, 71));
        var col = Color.Lerp(new Color(.62f, .6f, .66f), new Color(.95f, .93f, .96f), Smooth(.0f, .5f, y + .2f));
        col.a = shape; return col;
    });

    public static Texture2D PillarFlame() => Tex("T_Ref_PillarFlame", 256, 512, (u, v) =>
    {
        float w = VNoise(v * 4f, 2f, 91);
        float s1 = .5f + .5f * Mathf.Sin(6.2832f * (5f * u + .9f * w + v * .6f));
        float s2 = .5f + .5f * Mathf.Sin(6.2832f * (9f * u - 1.3f * VNoise(v * 6f, 7f, 92) + v * 1.1f));
        float streak = Mathf.Clamp01(Mathf.Pow(s1 * .65f + s2 * .35f, 2.2f) * 1.5f);
        float gap = VNoise(u * 8f, v * 5f, 93) > .72f ? .25f : 1f;
        var c = Color.Lerp(new Color(.95f, .22f, .05f), new Color(1f, .93f, .62f), streak);
        float rim = Smooth(.0f, .06f, Mathf.Min(u, 1 - u) * 6f) ;
        c.a = Mathf.Clamp01(.4f + .6f * streak) * gap * Smooth(0f, .04f, v) * (1 - Smooth(.93f, 1f, v));
        return c;
    }, true);

    public static Mesh PillarCone()
    {
        var path = Dir + "Ref_PillarCone.asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (m == null) { m = new Mesh { name = "Ref_PillarCone" }; AssetDatabase.CreateAsset(m, path); }
        int S = 28, R = 8; float r0 = .5f, r1 = .41f;
        var vs = new Vector3[(S + 1) * (R + 1)]; var uvs = new Vector2[vs.Length]; var ns = new Vector3[vs.Length]; var tris = new int[S * R * 6];
        for (int j = 0; j <= R; j++)
            for (int i = 0; i <= S; i++)
            {
                float v = j / (float)R, a = i / (float)S * 6.2832f, rad = Mathf.Lerp(r0, r1, v), k = j * (S + 1) + i;
                vs[(int)k] = new Vector3(Mathf.Cos(a) * rad, v, Mathf.Sin(a) * rad); uvs[(int)k] = new Vector2(i / (float)S, v);
                ns[(int)k] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            }
        int t = 0;
        for (int j = 0; j < R; j++)
            for (int i = 0; i < S; i++)
            {
                int a = j * (S + 1) + i, b = a + 1, c = a + S + 1, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b; tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
        m.Clear(); m.vertices = vs; m.uv = uvs; m.normals = ns; m.triangles = tris; m.RecalculateBounds();
        EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        return m;
    }

    // Flat helical band, unit radius, axis = +Y. Material is two-sided.
    public static Mesh BandMesh()
    {
        var path = Dir + "Ref_RibbonBand.asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (m == null) { m = new Mesh { name = "Ref_RibbonBand" }; AssetDatabase.CreateAsset(m, path); }
        int N = 56; float arc = 5.1f, w = .26f;
        var vs = new Vector3[(N + 1) * 2]; var uvs = new Vector2[vs.Length]; var ns = new Vector3[vs.Length]; var tris = new int[N * 6];
        for (int i = 0; i <= N; i++)
        {
            float t = i / (float)N, ang = t * arc, rad = 1f + .1f * t, y = (t - .5f) * .22f + .03f * Mathf.Sin(t * 9f);
            float wi = w * (.55f + .45f * Mathf.Sin(Mathf.Clamp01(t * 1.1f) * Mathf.PI * .9f + .2f));
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            vs[i * 2] = dir * (rad + wi * .5f) + Vector3.up * y;
            vs[i * 2 + 1] = dir * (rad - wi * .5f) + Vector3.up * (y - .02f);
            uvs[i * 2] = new Vector2(t, 1); uvs[i * 2 + 1] = new Vector2(t, 0);
            ns[i * 2] = ns[i * 2 + 1] = Vector3.up;
        }
        for (int i = 0; i < N; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3, k = i * 6;
            tris[k] = a; tris[k + 1] = c; tris[k + 2] = b; tris[k + 3] = b; tris[k + 4] = c; tris[k + 5] = d;
        }
        m.Clear(); m.vertices = vs; m.uv = uvs; m.normals = ns; m.triangles = tris; m.RecalculateBounds();
        EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        return m;
    }
}
