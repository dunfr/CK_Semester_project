using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// 빌드와 플레이 시작 때 씬의 데칼 프로젝터를 아틀라스 재질로 바꿔 끼운다.
    /// 처리되는 것은 그때 만들어지는 씬 사본이라 저장된 씬 파일은 바뀌지 않는다.
    /// </summary>
    public sealed class DecalAtlasSceneProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            var db = AssetDatabase.LoadAssetAtPath<DecalAtlasDatabase>(DecalAtlasBaker.DatabasePath);
            if (!db) return;

            var result = Apply(scene, db);
            if (result.swapped == 0 && result.missing.Count == 0 && result.stale.Count == 0) return;

            string msg = $"[데칼 아틀라스] {scene.name}: 데칼 {result.swapped}개를 아틀라스 재질로 묶음.";
            if (result.missing.Count > 0 || result.stale.Count > 0)
            {
                if (result.missing.Count > 0) msg += "\n아틀라스에 없는 재질: " + string.Join(", ", result.missing);
                if (result.stale.Count > 0) msg += "\n텍스처가 바뀐 재질: " + string.Join(", ", result.stale);
                msg += "\n→ 메뉴 CK/데칼/아틀라스 굽기 를 한 번 누르면 같이 묶여요. (안 눌러도 따로 그려질 뿐 보이긴 해요)";
                Debug.LogWarning(msg);
            }
            else Debug.Log(msg);
        }

        public struct Result
        {
            public int swapped;
            public List<string> missing;
            public List<string> stale;
        }

        public static Result Apply(Scene scene, DecalAtlasDatabase db)
        {
            var map = new Dictionary<Material, DecalAtlasDatabase.Entry>();
            foreach (var e in db.entries)
                if (e.source && e.atlas) map[e.source] = e;

            var hashOk = new Dictionary<Material, bool>();
            var missing = new HashSet<string>();
            var stale = new HashSet<string>();
            int swapped = 0;

            foreach (var root in scene.GetRootGameObjects())
            foreach (var p in root.GetComponentsInChildren<DecalProjector>(true))
            {
                var m = p.material;
                if (!m) continue;
                if (!map.TryGetValue(m, out var e))
                {
                    if (DecalAtlasBaker.Ineligible(m) == null) missing.Add(m.name);
                    continue;
                }
                if (!hashOk.TryGetValue(m, out bool ok))
                {
                    var t = m.GetTexture(DecalAtlasBaker.BaseMap);
                    ok = t && DecalAtlasBaker.TextureHash(t) == e.sourceTextureHash;
                    hashOk[m] = ok;
                }
                if (!ok) { stale.Add(m.name); continue; }

                // 타일링(UV가 0~1 밖으로 나감)하는 데칼은 아틀라스에서 옆 칸을 읽으니 그대로 둔다.
                Vector2 s = p.uvScale, b = p.uvBias;
                float minX = Mathf.Min(b.x, b.x + s.x), maxX = Mathf.Max(b.x, b.x + s.x);
                float minY = Mathf.Min(b.y, b.y + s.y), maxY = Mathf.Max(b.y, b.y + s.y);
                const float eps = 1e-4f;
                if (minX < -eps || minY < -eps || maxX > 1 + eps || maxY > 1 + eps) continue;

                p.material = e.atlas;
                p.uvScale = Vector2.Scale(e.scale, s);
                p.uvBias = e.bias + Vector2.Scale(e.scale, b);
                swapped++;
            }

            return new Result { swapped = swapped, missing = new List<string>(missing), stale = new List<string>(stale) };
        }
    }
}
