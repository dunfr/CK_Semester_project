using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// 데칼 아틀라스 굽기.
    /// 데칼은 재질이 같아야 한 번에 묶어 그려진다(인스턴싱). 지금은 텍스처마다 재질이 따로라
    /// 재질 수만큼 따로 그려진다. 이 도구는 텍스처만 다른 데칼 재질들의 텍스처를 큰 아틀라스로 합치고
    /// 아틀라스 재질을 만든다. 씬의 데칼은 건드리지 않는다: 빌드·플레이 시작 때
    /// <see cref="DecalAtlasSceneProcessor"/> 가 재질과 UV 칸을 바꿔 끼운다.
    /// 작업자는 지금처럼 텍스처별 재질로 데칼을 붙이고, 새 데칼 재질을 쓰면 이 메뉴를 한 번 다시 누르면 된다.
    /// </summary>
    public static class DecalAtlasBaker
    {
        public const string Folder = "Assets/CK_Semester_Project/Graphics/Environment/Decals";
        public const string AtlasFolder = Folder + "/Atlas";
        public const string DatabasePath = Folder + "/DecalAtlasDatabase.asset";
        public const string DecalShaderName = "Shader Graphs/Decal";
        public const string BaseMap = "Base_Map";

        private const int MaxSize = 4096;
        private const int Padding = 8;

        [MenuItem("CK/데칼/아틀라스 굽기 (열린 씬 데칼 기준)")]
        public static void BakeMenu()
        {
            string report = Bake();
            Debug.Log(report);
            EditorUtility.DisplayDialog("데칼 아틀라스", report, "확인");
        }

        /// <summary>열린 씬의 데칼 재질과 이전에 구운 재질을 모아 아틀라스를 다시 굽는다.</summary>
        public static string Bake()
        {
            var db = LoadOrCreateDatabase();

            // 1. 대상 재질 모으기: 열린 씬 데칼 + 이전에 구운 재질(다른 씬 데칼이 빠지지 않게)
            var materials = new HashSet<Material>();
            for (int s = 0; s < EditorSceneManager.sceneCount; s++)
            {
                var scene = EditorSceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var p in root.GetComponentsInChildren<DecalProjector>(true))
                    if (p.material) materials.Add(p.material);
            }
            foreach (var e in db.entries)
                if (e.source) materials.Add(e.source);

            var skipped = new List<string>();
            var eligible = new List<Material>();
            foreach (var m in materials)
            {
                string why = Ineligible(m);
                if (why == null) eligible.Add(m);
                else if (!AssetDatabase.GetAssetPath(m).StartsWith("Packages/")) skipped.Add(m.name + " (" + why + ")");
            }

            // 2. 텍스처 말고는 값이 같은 재질끼리 묶기
            var groups = eligible.GroupBy(PropertyKey).ToList();

            if (!AssetDatabase.IsValidFolder(Folder)) CreateFolders(Folder);
            if (!AssetDatabase.IsValidFolder(AtlasFolder)) CreateFolders(AtlasFolder);

            var newEntries = new List<DecalAtlasDatabase.Entry>();
            var written = new HashSet<string>();
            int pageCount = 0;
            int groupIndex = 0;

            foreach (var group in groups)
            {
                var mats = group.OrderBy(m => m.name).ToList();
                var textures = mats.Select(m => (Texture2D)m.GetTexture(BaseMap)).Distinct().ToList();
                if (mats.Count < 2) { skipped.Add(mats[0].name + " (같이 묶일 재질이 없음)"); continue; }

                // 원본 픽셀은 파일에서 그대로 읽는다(임포트 설정을 바꾸지 않으려고).
                var pixels = new Dictionary<Texture2D, Texture2D>();
                foreach (var t in textures)
                {
                    var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    raw.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(t)));
                    pixels[t] = raw;
                }

                var pages = Pack(textures.Select(t => pixels[t]).ToList(), out var placements);

                for (int pi = 0; pi < pages.Count; pi++)
                {
                    var page = pages[pi];
                    var data = new Color32[page.width * page.height];
                    for (int i = 0; i < textures.Count; i++)
                        if (placements[i].page == pi) Blit(pixels[textures[i]], data, page.width, placements[i].rect);

                    string baseName = $"DecalAtlas_{groupIndex}_{pi}";
                    string pngPath = $"{AtlasFolder}/{baseName}.png";
                    var tex = new Texture2D(page.width, page.height, TextureFormat.RGBA32, false);
                    tex.SetPixels32(data);
                    tex.Apply();
                    File.WriteAllBytes(pngPath, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
                    ConfigureImporter(pngPath);
                    written.Add(pngPath);

                    string matPath = $"{AtlasFolder}/{baseName}.mat";
                    var atlasTex = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
                    var atlasMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (!atlasMat)
                    {
                        atlasMat = new Material(mats[0]);
                        AssetDatabase.CreateAsset(atlasMat, matPath);
                    }
                    else atlasMat.CopyPropertiesFromMaterial(mats[0]);
                    atlasMat.SetTexture(BaseMap, atlasTex);
                    atlasMat.enableInstancing = true;
                    EditorUtility.SetDirty(atlasMat);
                    written.Add(matPath);
                    page.material = atlasMat;
                    pageCount++;
                }

                foreach (var m in mats)
                {
                    var t = (Texture2D)m.GetTexture(BaseMap);
                    var pl = placements[textures.IndexOf(t)];
                    var page = pages[pl.page];
                    newEntries.Add(new DecalAtlasDatabase.Entry
                    {
                        source = m,
                        atlas = page.material,
                        scale = new Vector2(pl.rect.width / (float)page.width, pl.rect.height / (float)page.height),
                        bias = new Vector2(pl.rect.x / (float)page.width, pl.rect.y / (float)page.height),
                        sourceTextureHash = TextureHash(t),
                    });
                }

                foreach (var raw in pixels.Values) Object.DestroyImmediate(raw);
                groupIndex++;
            }

            // 지난번에 굽고 이번엔 안 쓴 아틀라스 파일 정리
            foreach (var guid in AssetDatabase.FindAssets("DecalAtlas_", new[] { AtlasFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!written.Contains(path)) AssetDatabase.DeleteAsset(path);
            }

            db.entries = newEntries;
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();

            var sb = new StringBuilder();
            sb.AppendLine($"데칼 재질 {newEntries.Count}개를 아틀라스 재질 {pageCount}개로 합쳤어요.");
            sb.AppendLine("씬 파일은 그대로고, 빌드·플레이 시작 때 자동으로 바꿔 끼워요.");
            if (skipped.Count > 0)
                sb.AppendLine("따로 그려지는 재질: " + string.Join(", ", skipped));
            return sb.ToString();
        }

        /// <summary>아틀라스에 넣을 수 없는 재질이면 이유를, 넣을 수 있으면 null.</summary>
        public static string Ineligible(Material m)
        {
            if (!m || !m.shader || m.shader.name != DecalShaderName) return "데칼 셰이더 아님";
            if (AssetDatabase.GetAssetPath(m).StartsWith("Packages/")) return "기본 재질";
            var t = m.HasProperty(BaseMap) ? m.GetTexture(BaseMap) as Texture2D : null;
            if (!t) return "Base Map 없음";
            string ext = Path.GetExtension(AssetDatabase.GetAssetPath(t)).ToLowerInvariant();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") return "PNG/JPG 아님";
            if (t.width > MaxSize - Padding * 2 || t.height > MaxSize - Padding * 2) return "텍스처가 너무 큼";
            foreach (var name in m.GetTexturePropertyNames())
                if (name != BaseMap && !name.StartsWith("unity_") && m.GetTexture(name)) return name + " 텍스처 있음";
            return null;
        }

        public static string TextureHash(Texture t) =>
            AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(t)).ToString();

        // 텍스처 말고 모든 값(셰이더, 키워드, 숫자, 색)이 같아야 한 재질로 합칠 수 있다.
        private static string PropertyKey(Material m)
        {
            var sb = new StringBuilder(m.shader.name);
            sb.Append('|').Append(string.Join(",", m.shaderKeywords.OrderBy(k => k)));
            sb.Append('|').Append(m.renderQueue);
            var sh = m.shader;
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                string n = sh.GetPropertyName(i);
                switch (sh.GetPropertyType(i))
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        sb.Append('|').Append(n).Append('=').Append(m.GetFloat(n).ToString("R"));
                        break;
                    case ShaderPropertyType.Color:
                    case ShaderPropertyType.Vector:
                        sb.Append('|').Append(n).Append('=').Append(m.GetVector(n).ToString("R"));
                        break;
                }
            }
            return sb.ToString();
        }

        // ---------- 칸 나누기 (높이순 선반 채우기) ----------

        private sealed class Page
        {
            public int width, height;
            public Material material;
            public readonly List<Vector3Int> shelves = new List<Vector3Int>(); // x=used width, y=top, z=height
        }

        private struct Placement { public int page; public RectInt rect; }

        private static List<Page> Pack(List<Texture2D> items, out Placement[] placements)
        {
            placements = new Placement[items.Count];
            var order = Enumerable.Range(0, items.Count)
                .OrderByDescending(i => items[i].height).ThenByDescending(i => items[i].width).ToList();
            var pages = new List<Page>();

            foreach (int i in order)
            {
                int w = items[i].width + Padding * 2, h = items[i].height + Padding * 2;
                bool placed = false;
                for (int p = 0; p < pages.Count && !placed; p++)
                {
                    var page = pages[p];
                    // 들어갈 수 있는 선반 중 가장 낮은 것
                    int best = -1;
                    for (int s = 0; s < page.shelves.Count; s++)
                    {
                        var sh = page.shelves[s];
                        if (sh.z >= h && MaxSize - sh.x >= w && (best < 0 || sh.z < page.shelves[best].z)) best = s;
                    }
                    if (best >= 0)
                    {
                        var sh = page.shelves[best];
                        placements[i] = new Placement { page = p, rect = new RectInt(sh.x + Padding, sh.y + Padding, items[i].width, items[i].height) };
                        page.shelves[best] = new Vector3Int(sh.x + w, sh.y, sh.z);
                        placed = true;
                        break;
                    }
                    int top = page.shelves.Count == 0 ? 0 : page.shelves[page.shelves.Count - 1].y + page.shelves[page.shelves.Count - 1].z;
                    if (MaxSize - top >= h)
                    {
                        page.shelves.Add(new Vector3Int(w, top, h));
                        placements[i] = new Placement { page = p, rect = new RectInt(Padding, top + Padding, items[i].width, items[i].height) };
                        placed = true;
                    }
                }
                if (!placed)
                {
                    var page = new Page();
                    page.shelves.Add(new Vector3Int(w, 0, h));
                    pages.Add(page);
                    placements[i] = new Placement { page = pages.Count - 1, rect = new RectInt(Padding, Padding, items[i].width, items[i].height) };
                }
            }

            foreach (var page in pages)
            {
                int usedW = page.shelves.Max(s => s.x);
                int usedH = page.shelves.Max(s => s.y + s.z);
                page.width = Mathf.Min(MaxSize, Mathf.NextPowerOfTwo(usedW));
                page.height = Mathf.Min(MaxSize, Mathf.NextPowerOfTwo(usedH));
            }
            return pages;
        }

        // 여백까지 가장자리 픽셀을 늘려 채운다: 밉맵에서 옆 칸 색이 번지지 않게.
        private static void Blit(Texture2D src, Color32[] dst, int dstWidth, RectInt r)
        {
            var px = src.GetPixels32();
            int sw = src.width, sh = src.height;
            int dstHeight = dst.Length / dstWidth;
            for (int y = -Padding; y < sh + Padding; y++)
            {
                int dy = r.y + y;
                if (dy < 0 || dy >= dstHeight) continue;
                int sy = Mathf.Clamp(y, 0, sh - 1);
                for (int x = -Padding; x < sw + Padding; x++)
                {
                    int dx = r.x + x;
                    if (dx < 0 || dx >= dstWidth) continue;
                    int sx = Mathf.Clamp(x, 0, sw - 1);
                    dst[dy * dstWidth + dx] = px[sy * sw + sx];
                }
            }
        }

        private static void ConfigureImporter(string path)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = MaxSize;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var pc = ti.GetPlatformTextureSettings("Standalone");
            pc.overridden = true;
            pc.maxTextureSize = MaxSize;
            pc.format = TextureImporterFormat.BC7;
            ti.SetPlatformTextureSettings(pc);
            ti.SaveAndReimport();
        }

        private static DecalAtlasDatabase LoadOrCreateDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<DecalAtlasDatabase>(DatabasePath);
            if (db) return db;
            if (!AssetDatabase.IsValidFolder(Folder)) CreateFolders(Folder);
            db = ScriptableObject.CreateInstance<DecalAtlasDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
            return db;
        }

        private static void CreateFolders(string path)
        {
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) CreateFolders(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
