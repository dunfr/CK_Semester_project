using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// 움직이는 배경(엘리베이터 카, 문짝, 무너지는 덕트)에 붙인 데칼이 같이 따라가게 한다.
    /// 데칼 프로젝터는 상자 안의 표면에 그림을 찍을 뿐이라, 표면이 움직여도 데칼은 제자리에 남아
    /// 그림이 미끄러지거나 허공에 뜬다. 빌드·플레이 시작 때 씬 사본에서 데칼마다 실제로 찍히는 표면을
    /// 계산해서, 대부분이 움직이는 부품 위에 찍히면 데칼을 그 부품의 자식으로 옮긴다.
    /// 저장된 씬 파일과 '데칼' 정리 계층은 바뀌지 않는다. 작업자는 데칼을 평소처럼 붙이면 된다.
    /// 움직이는 부품 목록은 ElevatorRide·LevelDoor·DuctCollapse 의 인스펙터 칸을 그대로 읽는다.
    /// </summary>
    public sealed class DecalMoverSceneProcessor : IProcessSceneWithReport
    {
        /// <summary>움직이는 부품을 담은 스크립트와 그 필드. 스크립트에 새 이동 대상 칸이 생기면 여기에 더한다.</summary>
        private static readonly Dictionary<string, string[]> MoverFields = new Dictionary<string, string[]>
        {
            { "ElevatorRide", new[] { "_carParts" } },
            { "LevelDoor", new[] { "_panel", "_sinkingParts" } },
            { "DuctCollapse", new[] { "_ductParts" } },
        };

        /// <summary>
        /// LevelDoor 는 엘리베이터에 실려 문 전체가 함께 내려가기도 한다(출발 문). 문 루트도 부품으로 본다.
        /// 문짝·더미 문 쪽이 더 가까운 부모라 그쪽이 먼저 잡힌다.
        /// </summary>
        private static readonly HashSet<string> MoverSelfIsPart = new HashSet<string> { "LevelDoor" };

        private const uint SunCoverRenderingLayer = 128;

        public int callbackOrder => 1;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            var result = Apply(scene);
            if (result.Count == 0) return;
            Debug.Log($"[움직이는 데칼] {scene.name}: 데칼 {result.Count}개를 움직이는 부품에 붙임.\n" + string.Join("\n", result));
        }

        /// <summary>씬의 데칼 중 움직이는 부품 위에 찍히는 것을 그 부품 자식으로 옮기고, "데칼 → 부품" 목록을 돌려준다.</summary>
        public static List<string> Apply(Scene scene)
        {
            var moved = new List<string>();
            var parts = CollectMoverParts(scene);
            if (parts.Count == 0) return moved;

            var surfaces = CollectSurfaces(scene, parts);
            var decals = new List<DecalProjector>();
            foreach (var root in scene.GetRootGameObjects())
                decals.AddRange(root.GetComponentsInChildren<DecalProjector>(true));

            // 판정을 먼저 다 하고 옮긴다. 데칼 오브젝트가 다른 데칼들의 정리용 부모이기도 해서,
            // 옮기는 데칼의 자식은 원래 부모 자리에 남겨 둔다(각 자식은 자기 판정대로 따로 옮겨진다).
            var plan = new List<KeyValuePair<Transform, Transform>>();
            foreach (var decal in decals)
            {
                var owner = FindOwner(decal, surfaces);
                if (owner == null || decal.transform.IsChildOf(owner)) continue;
                plan.Add(new KeyValuePair<Transform, Transform>(decal.transform, owner));
            }
            foreach (var kv in plan)
            {
                var decal = kv.Key;
                for (int i = decal.childCount - 1; i >= 0; i--)
                    decal.GetChild(i).SetParent(decal.parent, true);
                decal.SetParent(kv.Value, true);
                moved.Add($"{decal.name} → {kv.Value.name}");
            }
            return moved;
        }

        private sealed class Surface
        {
            public Renderer renderer;
            public Mesh mesh; // null = 읽을 수 없는 메시, 렌더러의 월드 경계 상자로 어림한다
            public Transform part; // null = 움직이지 않는 배경
        }

        private static HashSet<Transform> CollectMoverParts(Scene scene)
        {
            var parts = new HashSet<Transform>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour == null || !MoverFields.TryGetValue(behaviour.GetType().Name, out var fields)) continue;
                    if (MoverSelfIsPart.Contains(behaviour.GetType().Name)) parts.Add(behaviour.transform);

                    var so = new SerializedObject(behaviour);
                    foreach (var field in fields)
                    {
                        var prop = so.FindProperty(field);
                        if (prop == null) continue;
                        if (prop.isArray)
                        {
                            for (int i = 0; i < prop.arraySize; i++)
                                AddPart(parts, prop.GetArrayElementAtIndex(i).objectReferenceValue);
                        }
                        else AddPart(parts, prop.objectReferenceValue);
                    }
                }
            }
            return parts;
        }

        private static void AddPart(HashSet<Transform> parts, Object value)
        {
            if (value is Transform t) parts.Add(t);
            else if (value is Component c) parts.Add(c.transform);
        }

        private static List<Surface> CollectSurfaces(Scene scene, HashSet<Transform> parts)
        {
            var list = new List<Surface>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                    // 햇빛 가리개(렌더링 레이어 128만 켬)는 그림자만 막는 상자라 데칼이 붙는 표면이 아니다.
                    if (renderer.renderingLayerMask == SunCoverRenderingLayer) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    // 플레이 시작 때는 Read/Write가 꺼진 메시(정적 배칭으로 합친 메시 포함)를 읽을 수 없다.
                    // 읽으려 하면 데칼마다 오류가 쌓여 씬 로딩이 수십 초 멈추므로, 그런 메시는 경계 상자로 넓이를 어림한다
                    // (건너뛰면 엘리베이터 카 벽·천장처럼 Read/Write가 꺼진 부품 위 데칼이 따라가지 않는다). 빌드 때는 그대로 읽는다.
                    bool readable = !Application.isPlaying || filter.sharedMesh.isReadable;
                    // 꺼져 있는 오브젝트라도 움직이는 부품 밑이면 나중에 켜질 수 있으니 포함, 그 밖의 꺼진 것은 뺀다.
                    var part = NearestPart(renderer.transform, parts);
                    if (part == null && !renderer.gameObject.activeInHierarchy) continue;
                    list.Add(new Surface { renderer = renderer, mesh = readable ? filter.sharedMesh : null, part = part });
                }
            }
            return list;
        }

        private static Transform NearestPart(Transform t, HashSet<Transform> parts)
        {
            for (; t != null; t = t.parent)
                if (parts.Contains(t)) return t;
            return null;
        }

        /// <summary>데칼이 가장 넓게 찍히는 쪽이 움직이는 부품이면 그 부품을, 아니면 null.</summary>
        private static Transform FindOwner(DecalProjector decal, List<Surface> surfaces)
        {
            var toDecal = DecalBoxMatrix(decal).inverse;
            var box = DecalWorldBounds(decal);

            var area = new Dictionary<Transform, float>();
            float staticArea = 0f;
            bool touchesMover = false;
            foreach (var s in surfaces)
            {
                if (s.part != null && s.renderer.bounds.Intersects(box)) { touchesMover = true; break; }
            }
            if (!touchesMover) return null;

            foreach (var s in surfaces)
            {
                if (!s.renderer.bounds.Intersects(box)) continue;
                float a = ProjectedArea(s, toDecal);
                if (a <= 0f) continue;
                if (s.part == null) staticArea += a;
                else
                {
                    area.TryGetValue(s.part, out float prev);
                    area[s.part] = prev + a;
                }
            }

            Transform best = null;
            float bestArea = 0f;
            foreach (var kv in area)
                if (kv.Value > bestArea) { best = kv.Key; bestArea = kv.Value; }
            return best != null && bestArea >= staticArea ? best : null;
        }

        /// <summary>단위 상자(-0.5..0.5)를 데칼 투사 상자로 보내는 행렬.</summary>
        private static Matrix4x4 DecalBoxMatrix(DecalProjector decal)
        {
            var t = decal.transform;
            var scale = decal.scaleMode == DecalScaleMode.InheritFromHierarchy ? t.lossyScale : Vector3.one;
            var world = Matrix4x4.TRS(t.position, t.rotation, scale);
            return world * Matrix4x4.TRS(decal.pivot, Quaternion.identity, decal.size);
        }

        private static Bounds DecalWorldBounds(DecalProjector decal)
        {
            var m = DecalBoxMatrix(decal);
            var b = new Bounds(m.MultiplyPoint3x4(Vector3.zero), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f)));
            return b;
        }

        /// <summary>메시 삼각형을 데칼 상자로 잘라낸 넓이의 합(데칼 공간, 투사면 XY 기준).</summary>
        private static float ProjectedArea(Surface s, Matrix4x4 toDecal)
        {
            if (s.mesh == null)
            {
                // 정적 배칭된 메시는 합친 메시라 로컬 경계가 맞지 않으므로 렌더러의 월드 경계를 쓴다.
                return ApproximateArea(s.renderer.bounds, toDecal);
            }
            var m = toDecal * s.renderer.localToWorldMatrix;
            bool mirrored = m.determinant < 0f;
            var verts = s.mesh.vertices;
            var local = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) local[i] = m.MultiplyPoint3x4(verts[i]);

            float total = 0f;
            var poly = new List<Vector3>(9);
            var tmp = new List<Vector3>(9);
            for (int sub = 0; sub < s.mesh.subMeshCount; sub++)
            {
                if (s.mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                var tris = s.mesh.GetTriangles(sub);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = local[tris[i]], b = local[tris[i + 1]], c = local[tris[i + 2]];
                    if (Mathf.Max(a.x, b.x, c.x) < -0.5f || Mathf.Min(a.x, b.x, c.x) > 0.5f) continue;
                    if (Mathf.Max(a.y, b.y, c.y) < -0.5f || Mathf.Min(a.y, b.y, c.y) > 0.5f) continue;
                    if (Mathf.Max(a.z, b.z, c.z) < -0.5f || Mathf.Min(a.z, b.z, c.z) > 0.5f) continue;
                    // 데칼은 +Z 로 쏜다. 앞면이 데칼 쪽(-Z)을 보는 면만 실제로 보이는 그림이 된다.
                    // 뒷면(굽기용 껍데기의 안쪽, 상자 뒷벽 등)은 넓이에서 뺀다.
                    float nz = Vector3.Cross(b - a, c - a).z;
                    if (mirrored ? nz <= 0f : nz >= 0f) continue;

                    poly.Clear();
                    poly.Add(a); poly.Add(b); poly.Add(c);
                    for (int axis = 0; axis < 3 && poly.Count > 0; axis++)
                    {
                        Clip(poly, tmp, axis, -0.5f, true);
                        Clip(tmp, poly, axis, 0.5f, false);
                    }
                    // 투사 방향(Z)으로 본 넓이: 데칼 앞을 보는 면일수록 크게, 옆으로 선 면은 0.
                    for (int k = 1; k + 1 < poly.Count; k++)
                    {
                        Vector3 e1 = poly[k] - poly[0], e2 = poly[k + 1] - poly[0];
                        total += Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f;
                    }
                }
            }
            return total;
        }

        /// <summary>메시를 읽을 수 없을 때: 월드 경계 상자를 데칼 공간에 놓고, 상자 안에 든 XY 넓이로 어림한다.</summary>
        private static float ApproximateArea(Bounds local, Matrix4x4 toDecal)
        {
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = toDecal.MultiplyPoint3x4(corner);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            if (max.z < -0.5f || min.z > 0.5f)
            {
                return 0f;
            }
            float w = Mathf.Min(max.x, 0.5f) - Mathf.Max(min.x, -0.5f);
            float h = Mathf.Min(max.y, 0.5f) - Mathf.Max(min.y, -0.5f);
            return w > 0f && h > 0f ? w * h : 0f;
        }

        private static void Clip(List<Vector3> src, List<Vector3> dst, int axis, float limit, bool keepAbove)
        {
            dst.Clear();
            for (int i = 0; i < src.Count; i++)
            {
                Vector3 p = src[i], q = src[(i + 1) % src.Count];
                float dp = keepAbove ? p[axis] - limit : limit - p[axis];
                float dq = keepAbove ? q[axis] - limit : limit - q[axis];
                if (dp >= 0f) dst.Add(p);
                if ((dp >= 0f) != (dq >= 0f)) dst.Add(Vector3.Lerp(p, q, dp / (dp - dq)));
            }
        }
    }
}
