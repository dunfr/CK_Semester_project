# 겹친 모듈의 가려진 면을 라이트맵에서 빼는 연구 (2026-12-02)

시작 방 하나로 시험한 기록입니다. 실제 씬에는 적용하지 않았고, 도구와 시험 파일은 프로젝트에서 지웠습니다.
도구 소스는 이 문서 끝에 붙여 두었습니다. 다시 쓰려면 `Assets/CK_Semester_Project/Editor/HiddenFaceLightmapTool.cs`로 저장하면 됩니다.

## 결론

- 겹친 모듈을 하나씩 처리하지 않아도, 면마다 "걸어 다닐 수 있는 자리에서 보이는가"만 판정하면 가려진 면을 가려낼 수 있습니다.
- 시작 방에서는 라이트맵이 3장에서 1장으로 줄었지만, 눈에 보이는 화질 개선은 작았습니다.
- 얻는 것은 주로 용량과 굽기 시간입니다.

## 시작 방 시험 결과

같은 굽기 설정(해상도 24, 샘플 64/512)으로 전후를 구웠습니다.

| 항목 | 적용 전 | 적용 후 |
|---|---|---|
| 라이트맵 | 3장 (2048 + 1024 + 1024), 47.7MB | 1장 (2048), 32.1MB |
| 굽기 시간 | 약 2분 | 약 1분 |
| 가려진 쪽이 검은 경계의 밝기 (14곳, 안쪽 대비) | 0.04 / 0.23 / 0.49 | 고르게 됨 |
| 화면 차이 | – | 전체 밝기 동일, 달라진 화소 1% 미만 |

- 대상 조각 247개, 삼각형 80,488개 중 17,968개가 가려진 면(모듈 넓이의 32%).
- 판정 시간 약 5분(레이 5억 4천만 개).
- 무작위 레이 검증: 200만 개당 오판정 약 10개, 전부 모듈 틈새로만 보이는 면.
- 표시한 패널 `wall_spare_01 (6)`의 텍셀 밀도는 미터당 29.8에서 27.1로 내려감.
- 천장 조명 틀 `Box6422 (1)`의 가는 면 하나는 적용 후 더 밝게 나옴(어느 쪽이 맞는지 미확인).

## 맵 전체 표본 측정 (적용 전, 읽기 전용)

- 고르게 뽑은 33개 조각에서 라이트맵 텍셀의 56%가 어디서도 안 보이는 면.
- 그중 79%는 삼각형이 통째로 가려짐, 21%는 경계에 걸침.
- 가려진 쪽이 검은 경계(약 16%)에서 3텍셀 폭의 어두운 띠(0.22 / 0.50 / 0.74).

## 방식

1. 시점: 내비메쉬에서 이어진 바닥 격자(1.25m)의 네 높이(0.5 / 1.6 / 2.7 / 3.8m)와 3인칭 카메라 붐 끝.
2. 판정: 삼각형마다 점을 찍어 시점으로 레이를 쏨. 뒷면은 가리지 않고, 움직이는 조각과 투명한 조각은 가림막에서 제외.
3. 분리: 한 점도 안 보이는 삼각형은 자식 오브젝트 `이름 (가려진 면)`으로 옮김. 그대로 그려지고 빛도 막지만 라이트맵 자리는 받지 않음(Receive GI = Light Probes, 프로브 Off).
4. UV: 보이는 면만 남은 메쉬는 라이트맵 UV를 새로 만들고, 조각마다 UV 조각 간격을 4텍셀로 잡음.

## 따로 알게 된 것

- Unity의 "UV 오버랩"은 모듈이 겹쳐서가 아니라 UV 조각 간격이 2텍셀보다 좁을 때 생김. 시작 방 301개 조각 중 215개가 해당(임포터 Pack Margin 16 기준, 간격 = 16/1024 × 자리 한 변).
- Unity가 조각에 주는 라이트맵 자리의 한 변은 대략 sqrt(넓이) × 해상도 × Scale In Lightmap 텍셀.
- `door_wall_sm_01 (4)` 한 조각이 2048 라이트맵에서 1280×1281 자리를 차지함.
- 시작 방 내비메쉬는 문에서 복도와 끊겨 있고, 벽 뒤와 책상 뒤에도 내비메쉬가 있음.

## 하지 않은 것

- 경계에 걸친 삼각형 자르기
- 맵 전체 적용(외부 카메라 위치 미정)
- 방 단위 병합

## 도구 소스

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 겹친 배경 모듈에서 "어디서도 안 보이는 면"을 라이트맵에서 빼는 도구.
//
// 하는 일
// 1. 플레이어와 카메라가 있을 수 있는 자리(시점)를 내비메쉬에서 뽑는다.
// 2. 모듈의 삼각형마다 여러 점을 찍어, 어느 시점에서든 보이는지 레이로 판정한다.
// 3. 한 점도 안 보이는 삼각형은 "가려진 면"으로 떼어 별도 렌더러(자식 오브젝트)로 옮긴다.
//    가려진 면은 지우지 않는다. 그대로 그려지고 빛도 그대로 막지만, 라이트맵 자리를 받지 않는다
//    (Receive GI = Light Probes). 그래서 판정이 틀려도 구멍이 나지 않는다.
// 4. 보이는 면만 남은 메쉬는 라이트맵 UV를 새로 만든다(임포터와 같은 설정).
//
// 원본 FBX는 건드리지 않는다. 새 메쉬는 지정한 폴더에 에셋 하나로 저장한다.
// 콜라이더는 원본 메쉬를 그대로 쓴다.
public static class HiddenFaceLightmapTool
{
    public const string BackgroundRootName = "Background_Layout_New";
    public const string HiddenSuffix = " (가려진 면)";

    // 보이는 면의 라이트맵 UV를 새로 만들 때 UV 조각 사이에 두는 간격(텍셀)
    private const float ChartMarginTexels = 4f;

    // 판정 결과(렌더러 하나)
    public class Entry
    {
        public string key;
        public string path;
        public bool[] hidden;       // 삼각형별 가려짐 여부 (서브메쉬 순서로 이어 붙인 번호)
        public float[] area;        // 삼각형별 넓이 (m²)
        public float visibleArea;
        public float hiddenArea;
        public int[] newTriOfOld;   // 적용 뒤: 원래 삼각형 번호 -> 보이는 메쉬의 삼각형 번호 (-1 = 떼어냄)
    }

    // 경계 측정 점(보이는 삼각형 위, 가려진 삼각형과 맞닿은 변에서 안쪽으로 d텍셀)
    private struct JunctionSample
    {
        public string key;
        public int tri;
        public Vector3 bary;
        public int edgeId;
        public int step;            // 0..3 = 0.5 / 1.5 / 2.5 / 4.5 텍셀
        public bool hiddenSideBlack;
    }

    private static readonly Dictionary<string, Entry> s_Entries = new Dictionary<string, Entry>();
    private static readonly List<Vector3> s_Views = new List<Vector3>();
    private static readonly List<JunctionSample> s_Junctions = new List<JunctionSample>();
    private static readonly float[] s_JunctionSteps = { 0.5f, 1.5f, 2.5f, 4.5f };

    private static List<MeshRenderer> s_Queue;
    private static int s_Next;
    private static HashSet<EntityId> s_Occluders;
    private static long s_Casts;
    private static double s_ClassifySeconds;

    public static int ViewCount => s_Views.Count;
    public static int EntryCount => s_Entries.Count;

    // ------------------------------------------------------------------
    // 공통
    // ------------------------------------------------------------------

    public static string KeyOf(MeshRenderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        var t = r.transform;
        Vector3 p = t.position;
        Vector3 e = t.eulerAngles;
        string meshName = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "-";
        return $"{PathOf(t)}|{Mathf.RoundToInt(p.x * 1000f)},{Mathf.RoundToInt(p.y * 1000f)},{Mathf.RoundToInt(p.z * 1000f)}|{Mathf.RoundToInt(e.y * 10f)}";
    }

    private static string PathOf(Transform t)
    {
        var sb = new StringBuilder(t.name);
        for (Transform p = t.parent; p != null; p = p.parent)
        {
            sb.Insert(0, p.name + "/");
        }

        return sb.ToString();
    }

    private static bool IsOpaque(Renderer r)
    {
        foreach (Material m in r.sharedMaterials)
        {
            if (m != null && m.renderQueue >= 2500)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTwoSided(Renderer r)
    {
        foreach (Material m in r.sharedMaterials)
        {
            if (m != null && m.HasProperty("_Cull") && m.GetFloat("_Cull") < 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    // 서브메쉬 순서대로 이어 붙인 삼각형 인덱스. 판정과 메쉬 분리가 같은 번호를 쓰도록 여기 한 곳에서만 만든다.
    private static int[] AllTriangles(Mesh mesh, out int[] subStart)
    {
        var all = new List<int>();
        subStart = new int[mesh.subMeshCount + 1];
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            subStart[s] = all.Count / 3;
            if (mesh.GetTopology(s) == MeshTopology.Triangles)
            {
                all.AddRange(mesh.GetTriangles(s));
            }
        }

        subStart[mesh.subMeshCount] = all.Count / 3;
        return all.ToArray();
    }

    private static HashSet<EntityId> CollectOccluders(Transform root)
    {
        var set = new HashSet<EntityId>();
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !IsOpaque(r))
            {
                continue;
            }

            // 움직이는 조각(문, 엘리베이터)은 배칭 스태틱이 아니다. 열리면 뒤가 보이므로 가림막으로 치지 않는다.
            var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
            if ((flags & StaticEditorFlags.BatchingStatic) == 0)
            {
                continue;
            }

            var col = r.GetComponent<Collider>();
            if (col != null && col.enabled && !col.isTrigger)
            {
                set.Add(col.GetEntityId());
            }
        }

        return set;
    }

    // ------------------------------------------------------------------
    // 1. 시점 만들기
    // ------------------------------------------------------------------

    // seeds: 플레이 공간 안의 점들. 여기서 내비메쉬로 이어진 곳만 시점으로 쓴다(벽 뒤 바닥 제외).
    public static string BuildViews(Vector3 boxMin, Vector3 boxMax, Vector3[] seeds, Vector3[] extraViews, float grid)
    {
        s_Views.Clear();
        var navSeeds = new List<Vector3>();
        foreach (Vector3 s in seeds)
        {
            if (NavMesh.SamplePosition(s, out NavMeshHit h, 2f, NavMesh.AllAreas))
            {
                navSeeds.Add(h.position);
            }
        }

        if (navSeeds.Count == 0)
        {
            return "시점 실패: 씨앗 점이 내비메쉬 위에 없음";
        }

        Physics.SyncTransforms();
        bool oldBackfaces = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        var path = new NavMeshPath();
        var pivots = new List<Vector3>();
        var coarse = new List<Vector3>();
        float[] heights = { 0.5f, 1.6f, 2.7f, 3.8f };
        int boom = 0;
        try
        {
            int ix = 0;
            for (float x = boxMin.x; x <= boxMax.x; x += grid, ix++)
            {
                int iz = 0;
                for (float z = boxMin.z; z <= boxMax.z; z += grid, iz++)
                {
                    bool found = false;
                    Vector3 pos = default;
                    foreach (Vector3 seed in navSeeds)
                    {
                        if (!NavMesh.SamplePosition(new Vector3(x, seed.y + 0.3f, z), out NavMeshHit h, 1.5f, NavMesh.AllAreas))
                        {
                            continue;
                        }

                        if (Mathf.Abs(h.position.x - x) > grid * 0.5f || Mathf.Abs(h.position.z - z) > grid * 0.5f)
                        {
                            continue;
                        }

                        if (NavMesh.CalculatePath(seed, h.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                        {
                            found = true;
                            pos = h.position;
                            break;
                        }
                    }

                    if (!found)
                    {
                        continue;
                    }

                    pivots.Add(pos);
                    if ((ix & 1) == 0 && (iz & 1) == 0)
                    {
                        coarse.Add(pos);
                    }
                }
            }

            foreach (Vector3 p in pivots)
            {
                Vector3 feet = p + Vector3.up * 0.3f;
                foreach (float hgt in heights)
                {
                    Vector3 v = p + Vector3.up * hgt;
                    if (hgt > 0.6f && Physics.Linecast(feet, v, out _, -1, QueryTriggerInteraction.Ignore))
                    {
                        continue; // 천장이 낮은 곳
                    }

                    s_Views.Add(v);
                }
            }

            // 3인칭 카메라가 갈 수 있는 자리: 머리 높이에서 사방으로 붐(최대 4.5 m)을 뻗은 끝
            foreach (Vector3 p in coarse)
            {
                Vector3 head = p + Vector3.up * 1.4f;
                for (int a = 0; a < 12; a++)
                {
                    float elevation = a < 8 ? 15f : 50f;
                    float azimuth = a < 8 ? a * 45f : (a - 8) * 90f + 22.5f;
                    Vector3 dir = Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward;
                    float dist = 4.5f;
                    if (Physics.Raycast(head, dir, out RaycastHit hit, 4.5f, -1, QueryTriggerInteraction.Ignore))
                    {
                        dist = hit.distance - 0.25f;
                    }

                    if (dist > 0.6f)
                    {
                        s_Views.Add(head + dir * dist);
                        boom++;
                    }
                }
            }
        }
        finally
        {
            Physics.queriesHitBackfaces = oldBackfaces;
        }

        if (extraViews != null)
        {
            s_Views.AddRange(extraViews);
        }

        return $"시점 {s_Views.Count}개 (바닥 격자 {pivots.Count}점, 카메라 붐 {boom}개, 추가 {(extraViews != null ? extraViews.Length : 0)}개)";
    }

    // ------------------------------------------------------------------
    // 2. 판정
    // ------------------------------------------------------------------

    public static string Begin(Vector3 boxMin, Vector3 boxMax)
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        if (rootGo == null)
        {
            return "배경 루트 없음";
        }

        var box = new Bounds();
        box.SetMinMax(boxMin, boxMax);
        s_Occluders = CollectOccluders(rootGo.transform);
        s_Queue = new List<MeshRenderer>();
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (IsTarget(r) && box.Contains(r.bounds.center))
            {
                s_Queue.Add(r);
            }
        }

        s_Next = 0;
        s_Casts = 0;
        s_ClassifySeconds = 0;
        s_Entries.Clear();
        s_Junctions.Clear();
        return $"대상 {s_Queue.Count}개, 가림막 콜라이더 {s_Occluders.Count}개, 시점 {s_Views.Count}개";
    }

    private static bool IsTarget(MeshRenderer r)
    {
        if (!r.enabled || r.name.EndsWith(HiddenSuffix, StringComparison.Ordinal))
        {
            return false;
        }

        var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
        if ((flags & StaticEditorFlags.ContributeGI) == 0 || (flags & StaticEditorFlags.BatchingStatic) == 0)
        {
            return false;
        }

        if (r.receiveGI != ReceiveGI.Lightmaps || r.scaleInLightmap <= 0f || !IsOpaque(r))
        {
            return false;
        }

        var mf = r.GetComponent<MeshFilter>();
        var col = r.GetComponent<MeshCollider>();
        // 검증 단계가 콜라이더의 삼각형 번호를 쓰므로 콜라이더 메쉬가 렌더 메쉬와 같아야 한다.
        return mf != null && mf.sharedMesh != null && col != null && col.sharedMesh == mf.sharedMesh;
    }

    // budgetMs 동안 판정을 진행한다. 끝나면 "done"으로 시작하는 문자열을 돌려준다.
    public static string Step(int budgetMs)
    {
        if (s_Queue == null)
        {
            return "Begin 먼저";
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Physics.SyncTransforms();
        while (s_Next < s_Queue.Count && sw.ElapsedMilliseconds < budgetMs)
        {
            MeshRenderer r = s_Queue[s_Next++];
            if (r != null)
            {
                Entry e = Classify(r);
                s_Entries[e.key] = e;
            }
        }

        s_ClassifySeconds += sw.Elapsed.TotalSeconds;
        return (s_Next >= s_Queue.Count ? "done " : "running ") + $"{s_Next}/{s_Queue.Count} 레이 {s_Casts:N0}개 {s_ClassifySeconds:F1}초";
    }

    // 에디터를 붙잡지 않도록 프레임마다 조금씩 판정한다. 진행 상황은 BackgroundStatus로 본다.
    public static string BackgroundStatus { get; private set; } = "idle";
    private static bool s_Background;

    public static string RunInBackground()
    {
        if (s_Queue == null)
        {
            return "Begin 먼저";
        }

        if (!s_Background)
        {
            s_Background = true;
            BackgroundStatus = "running 0/" + s_Queue.Count;
            EditorApplication.update += BackgroundTick;
        }

        return BackgroundStatus;
    }

    private static void BackgroundTick()
    {
        BackgroundStatus = Step(80);
        if (!BackgroundStatus.StartsWith("running", StringComparison.Ordinal))
        {
            EditorApplication.update -= BackgroundTick;
            s_Background = false;
        }
    }

    private static Entry Classify(MeshRenderer r)
    {
        Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] verts = mesh.vertices;
        int[] tris = AllTriangles(mesh, out _);
        int triCount = tris.Length / 3;
        Matrix4x4 l2w = r.transform.localToWorldMatrix;
        bool mirrored = l2w.determinant < 0f;
        bool twoSided = IsTwoSided(r);

        var entry = new Entry { key = KeyOf(r), path = PathOf(r.transform), hidden = new bool[triCount] };
        var a = new Vector3[triCount];
        var b = new Vector3[triCount];
        var c = new Vector3[triCount];
        var n = new Vector3[triCount];
        var area = new float[triCount];
        var visible = new bool[triCount];

        Vector3 center = r.bounds.center;
        var order = new int[s_Views.Count];
        var dist = new float[s_Views.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            dist[i] = (s_Views[i] - center).sqrMagnitude;
        }

        Array.Sort(dist, order);

        // 삼각형별 샘플 점
        var sampleStart = new int[triCount + 1];
        var samples = new List<Vector3>(triCount * 6);
        var unresolved = new List<int>(triCount);
        for (int t = 0; t < triCount; t++)
        {
            sampleStart[t] = samples.Count;
            a[t] = l2w.MultiplyPoint3x4(verts[tris[t * 3]]);
            b[t] = l2w.MultiplyPoint3x4(verts[tris[t * 3 + 1]]);
            c[t] = l2w.MultiplyPoint3x4(verts[tris[t * 3 + 2]]);
            Vector3 cross = Vector3.Cross(b[t] - a[t], c[t] - a[t]);
            float len = cross.magnitude;
            area[t] = len * 0.5f;
            if (len < 1e-10f)
            {
                visible[t] = true; // 넓이 없는 삼각형은 그대로 둔다
                continue;
            }

            n[t] = mirrored ? -cross / len : cross / len;
            Vector3 centroid = (a[t] + b[t] + c[t]) / 3f;
            samples.Add(centroid);
            samples.Add(Vector3.Lerp(a[t], centroid, 0.12f));
            samples.Add(Vector3.Lerp(b[t], centroid, 0.12f));
            samples.Add(Vector3.Lerp(c[t], centroid, 0.12f));
            float maxEdge = Mathf.Max((b[t] - a[t]).magnitude, Mathf.Max((c[t] - b[t]).magnitude, (a[t] - c[t]).magnitude));
            // 작은 삼각형도 일부만 보일 수 있으므로 최소 2등분(점 4개 + 위의 4개)은 찍는다.
            int div = Mathf.Clamp(Mathf.CeilToInt(maxEdge / 0.15f), 2, 12);
            {
                Vector3 ab = (b[t] - a[t]) / div;
                Vector3 ac = (c[t] - a[t]) / div;
                for (int i = 0; i < div; i++)
                {
                    for (int j = 0; j < div - i; j++)
                    {
                        samples.Add(a[t] + ab * (i + 1f / 3f) + ac * (j + 1f / 3f));
                        if (j < div - i - 1)
                        {
                            samples.Add(a[t] + ab * (i + 2f / 3f) + ac * (j + 2f / 3f));
                        }
                    }
                }
            }

            unresolved.Add(t);
        }

        sampleStart[triCount] = samples.Count;

        // 1차: 삼각형마다 점 4개 x 가까운 시점 64개. 보이는 삼각형은 대부분 여기서 끝난다.
        CastRound(unresolved, visible, samples, sampleStart, n, twoSided, order, 0, Mathf.Min(64, order.Length), 4, null);
        // 다른 물체 속에 파묻힌 점은 어느 시점에서도 안 보이므로 미리 뺀다(시점마다 쏘는 것보다 훨씬 싸다).
        var skip = new bool[samples.Count];
        MarkEnclosed(unresolved, samples, sampleStart, n, twoSided, skip);
        // 2차: 남은 삼각형은 남은 점 x 모든 시점
        const int chunk = 256;
        for (int v0 = 0; v0 < order.Length && unresolved.Count > 0; v0 += chunk)
        {
            CastRound(unresolved, visible, samples, sampleStart, n, twoSided, order, v0, Mathf.Min(v0 + chunk, order.Length), int.MaxValue, skip);
        }

        for (int t = 0; t < triCount; t++)
        {
            entry.hidden[t] = !visible[t];
        }

        entry.area = area;
        RecountArea(entry);
        return entry;
    }

    private static void RecountArea(Entry e)
    {
        e.visibleArea = 0f;
        e.hiddenArea = 0f;
        for (int t = 0; t < e.hidden.Length; t++)
        {
            if (e.hidden[t])
            {
                e.hiddenArea += e.area[t];
            }
            else
            {
                e.visibleArea += e.area[t];
            }
        }
    }

    private static readonly Vector3[] s_Hemisphere = BuildHemisphere(32);

    private static Vector3[] BuildHemisphere(int count)
    {
        var dirs = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float z = Mathf.Lerp(0.12f, 1f, (i + 0.5f) / count); // 면에서 7도 ~ 수직
            float r = Mathf.Sqrt(1f - z * z);
            float phi = i * 2.39996323f;
            dirs[i] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), z);
        }

        return dirs;
    }

    // 점에서 반구 방향으로 쏜 레이가 전부 "어떤 면의 뒷면"에 먼저 닿으면, 그 점은 물체 속이나 면 뒤에 있다.
    // 뒷면이 이쪽을 향한 면은 반대편에서 보면 앞면이라 그려지고, 그래서 이 점을 가린다.
    private static void MarkEnclosed(List<int> unresolved, List<Vector3> samples, int[] sampleStart, Vector3[] normals, bool twoSided, bool[] skip)
    {
        if (twoSided)
        {
            return;
        }

        const float length = 60f;
        int dirCount = s_Hemisphere.Length;
        var pending = new List<int>();
        var origins = new List<Vector3>();
        var dirs = new List<Vector3>();
        foreach (int t in unresolved)
        {
            Vector3 nrm = normals[t];
            Vector3 first = samples[sampleStart[t]];
            bool facing = false;
            for (int v = 0; v < s_Views.Count; v++)
            {
                Vector3 d = s_Views[v] - first;
                if (Vector3.Dot(d, nrm) > 0.02f * d.magnitude)
                {
                    facing = true;
                    break;
                }
            }

            if (!facing)
            {
                for (int s = sampleStart[t]; s < sampleStart[t + 1]; s++)
                {
                    skip[s] = true; // 앞면 쪽에 시점이 하나도 없다
                }

                continue;
            }

            Vector3 tangent = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(nrm, tangent);
            for (int s = sampleStart[t]; s < sampleStart[t + 1]; s++)
            {
                pending.Add(s);
                Vector3 origin = samples[s] + nrm * 0.005f;
                for (int k = 0; k < dirCount; k++)
                {
                    Vector3 h = s_Hemisphere[k];
                    origins.Add(origin);
                    dirs.Add(tangent * h.x + bitangent * h.y + nrm * h.z);
                }
            }

            if (origins.Count >= 150000)
            {
                FlushEnclosed(pending, origins, dirs, length, skip);
            }
        }

        FlushEnclosed(pending, origins, dirs, length, skip);
    }

    private static void FlushEnclosed(List<int> pending, List<Vector3> origins, List<Vector3> dirs, float length, bool[] skip)
    {
        int count = origins.Count;
        if (count == 0)
        {
            return;
        }

        int dirCount = s_Hemisphere.Length;
        var commands = new NativeArray<RaycastCommand>(count * 2, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        var hits = new NativeArray<RaycastHit>(count * 2, Allocator.TempJob);
        var both = new QueryParameters(-1, false, QueryTriggerInteraction.Ignore, true);
        var front = new QueryParameters(-1, false, QueryTriggerInteraction.Ignore, false);
        for (int i = 0; i < count; i++)
        {
            commands[i] = new RaycastCommand(origins[i], dirs[i], both, length);
            commands[count + i] = new RaycastCommand(origins[i], dirs[i], front, length);
        }

        RaycastCommand.ScheduleBatch(commands, hits, 512, 1, default).Complete();
        s_Casts += count * 2;
        for (int p = 0; p < pending.Count; p++)
        {
            bool enclosed = true;
            for (int k = 0; k < dirCount && enclosed; k++)
            {
                int i = p * dirCount + k;
                RaycastHit any = hits[i];
                if (any.normal.sqrMagnitude < 0.25f || !s_Occluders.Contains(any.colliderEntityId))
                {
                    enclosed = false; // 뚫려 있거나, 처음 닿은 것이 문/유리처럼 가림막이 아닌 것
                    break;
                }

                RaycastHit frontHit = hits[count + i];
                bool hasFront = frontHit.normal.sqrMagnitude >= 0.25f;
                if (hasFront && frontHit.distance <= any.distance + 0.002f)
                {
                    enclosed = false; // 처음 닿은 면이 앞면: 그 사이는 열린 공간
                }
            }

            if (enclosed)
            {
                skip[pending[p]] = true;
            }
        }

        commands.Dispose();
        hits.Dispose();
        pending.Clear();
        origins.Clear();
        dirs.Clear();
    }

    private static void CastRound(List<int> unresolved, bool[] visible, List<Vector3> samples, int[] sampleStart, Vector3[] normals,
        bool twoSided, int[] order, int viewFrom, int viewTo, int maxSamplesPerTri, bool[] skip)
    {
        const int maxBatch = 300000;
        var origins = new List<Vector3>(maxBatch);
        var targets = new List<Vector3>(maxBatch);
        var owner = new List<int>(maxBatch);

        for (int u = 0; u < unresolved.Count; u++)
        {
            int t = unresolved[u];
            if (visible[t])
            {
                continue;
            }

            Vector3 nrm = normals[t];
            int end = sampleStart[t] + Mathf.Min(sampleStart[t + 1] - sampleStart[t], maxSamplesPerTri);
            for (int s = sampleStart[t]; s < end; s++)
            {
                if (skip != null && skip[s])
                {
                    continue;
                }

                Vector3 p = samples[s];
                for (int vi = viewFrom; vi < viewTo; vi++)
                {
                    Vector3 v = s_Views[order[vi]];
                    Vector3 d = v - p;
                    float dn = Vector3.Dot(d, nrm);
                    float dl = d.magnitude;
                    if (dl < 0.02f)
                    {
                        continue;
                    }

                    if (dn < 0.02f * dl && !(twoSided && dn < -0.02f * dl))
                    {
                        continue; // 뒷면은 그려지지 않는다
                    }

                    origins.Add(v);
                    targets.Add(p + nrm * (dn > 0f ? 0.005f : -0.005f));
                    owner.Add(t);
                }
            }

            if (owner.Count >= maxBatch)
            {
                Flush(origins, targets, owner, visible);
            }
        }

        Flush(origins, targets, owner, visible);
        unresolved.RemoveAll(t => visible[t]);
    }

    private static void Flush(List<Vector3> origins, List<Vector3> targets, List<int> owner, bool[] visible)
    {
        int count = owner.Count;
        if (count == 0)
        {
            return;
        }

        var commands = new NativeArray<RaycastCommand>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        var hits = new NativeArray<RaycastHit>(count, Allocator.TempJob);
        var query = new QueryParameters(-1, false, QueryTriggerInteraction.Ignore, false);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = targets[i] - origins[i];
            float len = dir.magnitude;
            commands[i] = new RaycastCommand(origins[i], dir / len, query, len);
        }

        RaycastCommand.ScheduleBatch(commands, hits, 512, 1, default).Complete();
        s_Casts += count;
        for (int i = 0; i < count; i++)
        {
            int t = owner[i];
            if (visible[t])
            {
                continue;
            }

            RaycastHit hit = hits[i];
            if (hit.normal.sqrMagnitude < 0.25f)
            {
                visible[t] = true; // 아무것도 안 맞음
            }
            else if (!s_Occluders.Contains(hit.colliderEntityId) && ClearPastNonOccluders(hit.point, targets[i]))
            {
                visible[t] = true;
            }
        }

        commands.Dispose();
        hits.Dispose();
        origins.Clear();
        targets.Clear();
        owner.Clear();
    }

    // 처음 맞은 것이 가림막이 아닐 때(문, 유리, 캐릭터) 그 뒤로 이어서 쏜다.
    private static bool ClearPastNonOccluders(Vector3 from, Vector3 target)
    {
        for (int k = 0; k < 8; k++)
        {
            Vector3 dir = target - from;
            float len = dir.magnitude;
            if (len < 0.02f)
            {
                return true;
            }

            from += dir / len * 0.01f;
            if (!Physics.Linecast(from, target, out RaycastHit hit, -1, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            if (s_Occluders.Contains(hit.colliderEntityId))
            {
                return false;
            }

            from = hit.point;
        }

        return false;
    }

    // ------------------------------------------------------------------
    // 3. 검증: 시점에서 무작위 방향으로 쏜 레이가 "가려진 면"에 먼저 닿으면 판정이 틀린 것이다.
    // ------------------------------------------------------------------

    public static string Verify(int rayCount, int seed, bool fix)
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        if (rootGo == null || s_Views.Count == 0)
        {
            return "검증 불가";
        }

        if (s_Occluders == null)
        {
            s_Occluders = CollectOccluders(rootGo.transform);
        }

        var byCollider = new Dictionary<EntityId, Entry>();
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (s_Entries.TryGetValue(KeyOf(r), out Entry e))
            {
                var col = r.GetComponent<Collider>();
                if (col != null)
                {
                    byCollider[col.GetEntityId()] = e;
                }
            }
        }

        Physics.SyncTransforms();
        var rng = new System.Random(seed);
        var commands = new NativeArray<RaycastCommand>(rayCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        var hits = new NativeArray<RaycastHit>(rayCount, Allocator.TempJob);
        var query = new QueryParameters(-1, false, QueryTriggerInteraction.Ignore, false);
        for (int i = 0; i < rayCount; i++)
        {
            Vector3 origin = s_Views[rng.Next(s_Views.Count)];
            float z = (float)(rng.NextDouble() * 2.0 - 1.0);
            float phi = (float)(rng.NextDouble() * Math.PI * 2.0);
            float rr = Mathf.Sqrt(1f - z * z);
            commands[i] = new RaycastCommand(origin, new Vector3(rr * Mathf.Cos(phi), z, rr * Mathf.Sin(phi)), query, 80f);
        }

        RaycastCommand.ScheduleBatch(commands, hits, 512, 1, default).Complete();
        int hitTargets = 0;
        int wrong = 0;
        var wrongTris = new HashSet<long>();
        for (int i = 0; i < rayCount; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.normal.sqrMagnitude < 0.25f || !byCollider.TryGetValue(hit.colliderEntityId, out Entry e))
            {
                continue;
            }

            hitTargets++;
            int tri = hit.triangleIndex;
            if (tri >= 0 && tri < e.hidden.Length && e.hidden[tri])
            {
                wrong++;
                if (wrongTris.Add(((long)e.key.GetHashCode() << 32) ^ (uint)tri) && fix)
                {
                    e.hidden[tri] = false;
                }
            }
        }

        commands.Dispose();
        hits.Dispose();
        if (fix && wrong > 0)
        {
            foreach (Entry e in s_Entries.Values)
            {
                RecountArea(e);
            }
        }

        return $"검증 레이 {rayCount:N0}개 중 대상에 닿은 것 {hitTargets:N0}개, 가려진 면에 먼저 닿은 것 {wrong}개 (삼각형 {wrongTris.Count}개{(fix ? ", 보이는 면으로 되돌림" : "")})";
    }

    // 판정 결과를 파일로 남긴다. 스크립트를 다시 컴파일하면 메모리의 결과가 사라지기 때문이다.
    public static string SaveEntries(string file)
    {
        var sb = new StringBuilder();
        foreach (Entry e in s_Entries.Values)
        {
            var bits = new char[e.hidden.Length];
            for (int i = 0; i < bits.Length; i++)
            {
                bits[i] = e.hidden[i] ? '1' : '0';
            }

            sb.Append(e.key).Append('\t').Append(bits).Append('\n');
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
        return $"판정 결과 {s_Entries.Count}개 저장: {file}";
    }

    // 원본 메쉬가 그대로인 씬(적용 전)에서 불러야 한다. 삼각형 넓이를 씬의 메쉬에서 다시 계산한다.
    public static string LoadEntries(string file)
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        if (rootGo == null || !File.Exists(file))
        {
            return "불러오기 실패";
        }

        var byKey = new Dictionary<string, MeshRenderer>();
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            byKey[KeyOf(r)] = r;
        }

        s_Entries.Clear();
        s_Junctions.Clear();
        int missing = 0;
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0)
            {
                continue;
            }

            string key = line.Substring(0, tab);
            string bits = line.Substring(tab + 1);
            var e = new Entry { key = key, hidden = new bool[bits.Length], area = new float[bits.Length] };
            for (int i = 0; i < bits.Length; i++)
            {
                e.hidden[i] = bits[i] == '1';
            }

            if (byKey.TryGetValue(key, out MeshRenderer r))
            {
                e.path = PathOf(r.transform);
                Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] verts = mesh.vertices;
                int[] tris = AllTriangles(mesh, out _);
                if (tris.Length / 3 == bits.Length)
                {
                    Matrix4x4 l2w = r.transform.localToWorldMatrix;
                    for (int t = 0; t < bits.Length; t++)
                    {
                        Vector3 a = l2w.MultiplyPoint3x4(verts[tris[t * 3]]);
                        Vector3 b = l2w.MultiplyPoint3x4(verts[tris[t * 3 + 1]]);
                        Vector3 c = l2w.MultiplyPoint3x4(verts[tris[t * 3 + 2]]);
                        e.area[t] = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                    }
                }
                else
                {
                    missing++;
                }
            }
            else
            {
                missing++;
            }

            RecountArea(e);
            s_Entries[key] = e;
        }

        return $"판정 결과 {s_Entries.Count}개 불러옴 (씬에서 못 찾았거나 메쉬가 다른 것 {missing}개)";
    }

    public static string Summary()
    {
        int whole = 0;
        int part = 0;
        int none = 0;
        float vis = 0f;
        float hid = 0f;
        int hiddenTris = 0;
        int allTris = 0;
        foreach (Entry e in s_Entries.Values)
        {
            vis += e.visibleArea;
            hid += e.hiddenArea;
            allTris += e.hidden.Length;
            foreach (bool h in e.hidden)
            {
                if (h)
                {
                    hiddenTris++;
                }
            }

            if (e.hiddenArea <= 0f)
            {
                none++;
            }
            else if (e.visibleArea <= 0f)
            {
                whole++;
            }
            else
            {
                part++;
            }
        }

        return $"조각 {s_Entries.Count}개: 전부 가려짐 {whole}, 일부 가려짐 {part}, 가려진 면 없음 {none} | 삼각형 {allTris:N0}개 중 가려진 것 {hiddenTris:N0}개 | 넓이 보임 {vis:F1} m², 가려짐 {hid:F1} m² ({hid / Mathf.Max(0.001f, vis + hid) * 100f:F1}%)";
    }

    // ------------------------------------------------------------------
    // 4. 적용
    // ------------------------------------------------------------------

    // 현재 열린 씬의 대상 렌더러에 판정 결과를 적용한다. minHiddenFraction 미만으로만 가려진 조각은 건드리지 않는다.
    public static string Apply(string assetPath, float minHiddenFraction)
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        if (rootGo == null)
        {
            return "배경 루트 없음";
        }

        UnwrapParam.SetDefaults(out UnwrapParam unwrap);
        float resolution = Lightmapping.lightingSettings.lightmapResolution;

        var meshes = new List<Mesh>();
        int split = 0;
        int whole = 0;
        int skipped = 0;
        int failed = 0;
        int reordered = 0;
        if (!AssetDatabase.IsValidFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/')))
        {
            return "메쉬를 저장할 폴더가 없음: " + assetPath;
        }

        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!s_Entries.TryGetValue(KeyOf(r), out Entry e) || !IsTarget(r))
            {
                continue;
            }

            float total = e.visibleArea + e.hiddenArea;
            if (e.hiddenArea <= 0f || e.hiddenArea < total * minHiddenFraction)
            {
                skipped++;
                continue;
            }

            int hiddenCount = 0;
            foreach (bool h in e.hidden)
            {
                if (h)
                {
                    hiddenCount++;
                }
            }

            if (hiddenCount == e.hidden.Length)
            {
                r.receiveGI = ReceiveGI.LightProbes; // 통째로 안 보이는 조각: 메쉬는 그대로, 라이트맵만 뺀다
                EditorUtility.SetDirty(r);
                whole++;
                continue;
            }

            var mf = r.GetComponent<MeshFilter>();
            Mesh src = mf.sharedMesh;
            Mesh visibleMesh = BuildSubset(src, e.hidden, false, src.name + "_vis", out e.newTriOfOld);
            Vector3[] cornersBefore = CornerPositions(visibleMesh);

            // 유니티는 조각마다 한 변이 sqrt(넓이) x 해상도 x Scale In Lightmap 텍셀인 자리를 준다.
            // 가려진 면을 빼면 자리가 작아지므로, UV 조각 사이 간격이 텍셀 수로 유지되게 조각마다 간격을 다시 잡는다.
            // (임포터의 Pack Margin 16은 FBX 하나에 값 하나라 작은 조각에서는 간격이 2텍셀 아래로 내려간다.)
            float rectTexels = Mathf.Sqrt(e.visibleArea) * resolution * Mathf.Max(0.01f, r.scaleInLightmap);
            unwrap.packMargin = Mathf.Clamp(ChartMarginTexels / Mathf.Max(1f, rectTexels), 16f / 1024f, 0.08f);
            if (!Unwrapping.GenerateSecondaryUVSet(visibleMesh, unwrap))
            {
                failed++;
                UnityEngine.Object.DestroyImmediate(visibleMesh);
                e.newTriOfOld = null;
                continue;
            }

            // UV를 새로 만들면 꼭짓점이 늘 수 있다. 삼각형 순서까지 바뀌면 전후 측정이 어긋나므로 센다.
            Vector3[] cornersAfter = CornerPositions(visibleMesh);
            if (cornersAfter.Length != cornersBefore.Length)
            {
                reordered++;
            }
            else
            {
                for (int i = 0; i < cornersAfter.Length; i++)
                {
                    if ((cornersAfter[i] - cornersBefore[i]).sqrMagnitude > 1e-10f)
                    {
                        reordered++;
                        break;
                    }
                }
            }

            Mesh hiddenMesh = BuildSubset(src, e.hidden, true, src.name + "_hid", out _);
            meshes.Add(visibleMesh);
            meshes.Add(hiddenMesh);

            mf.sharedMesh = visibleMesh;
            EditorUtility.SetDirty(mf);

            var go = new GameObject(r.name + HiddenSuffix);
            go.transform.SetParent(r.transform, false);
            go.layer = r.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(r.gameObject));
            go.AddComponent<MeshFilter>().sharedMesh = hiddenMesh;
            var hr = go.AddComponent<MeshRenderer>();
            hr.sharedMaterials = r.sharedMaterials;
            hr.shadowCastingMode = r.shadowCastingMode;
            hr.receiveShadows = r.receiveShadows;
            hr.renderingLayerMask = r.renderingLayerMask;
            hr.reflectionProbeUsage = r.reflectionProbeUsage;
            // 틈으로 비쳐 보여도 예전처럼 어둡게 보이도록 프로브 빛은 받지 않는다(가려진 면의 라이트맵은 원래 거의 검정).
            hr.lightProbeUsage = LightProbeUsage.Off;
            hr.receiveGI = ReceiveGI.LightProbes;
            split++;
        }

        if (meshes.Count > 0)
        {
            AssetDatabase.CreateAsset(meshes[0], assetPath);
            for (int i = 1; i < meshes.Count; i++)
            {
                AssetDatabase.AddObjectToAsset(meshes[i], assetPath);
            }

            AssetDatabase.SaveAssets();
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(rootGo.scene);
        return $"나눈 조각 {split}개, 통째로 라이트맵에서 뺀 조각 {whole}개, 손대지 않은 조각 {skipped}개, UV 생성 실패 {failed}개, 삼각형 순서가 바뀐 메쉬 {reordered}개, 새 메쉬 {meshes.Count}개";
    }

    private static Vector3[] CornerPositions(Mesh mesh)
    {
        Vector3[] verts = mesh.vertices;
        int[] tris = AllTriangles(mesh, out _);
        var corners = new Vector3[tris.Length];
        for (int i = 0; i < tris.Length; i++)
        {
            corners[i] = verts[tris[i]];
        }

        return corners;
    }

    private static Mesh BuildSubset(Mesh src, bool[] hidden, bool takeHidden, string name, out int[] newTriOfOld)
    {
        int[] tris = AllTriangles(src, out int[] subStart);
        int triCount = tris.Length / 3;
        newTriOfOld = new int[triCount];
        var remap = new int[src.vertexCount];
        for (int i = 0; i < remap.Length; i++)
        {
            remap[i] = -1;
        }

        var keep = new List<int>();
        var subTris = new List<int>[src.subMeshCount];
        int newTri = 0;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            subTris[s] = new List<int>();
            for (int t = subStart[s]; t < subStart[s + 1]; t++)
            {
                if (hidden[t] != takeHidden)
                {
                    newTriOfOld[t] = -1;
                    continue;
                }

                newTriOfOld[t] = newTri++;
                for (int k = 0; k < 3; k++)
                {
                    int old = tris[t * 3 + k];
                    if (remap[old] < 0)
                    {
                        remap[old] = keep.Count;
                        keep.Add(old);
                    }

                    subTris[s].Add(remap[old]);
                }
            }
        }

        var mesh = new Mesh { name = name };
        mesh.indexFormat = keep.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(Pick(src.vertices, keep));
        if (src.HasVertexAttribute(VertexAttribute.Normal))
        {
            mesh.SetNormals(Pick(src.normals, keep));
        }

        if (src.HasVertexAttribute(VertexAttribute.Tangent))
        {
            mesh.SetTangents(Pick(src.tangents, keep));
        }

        if (src.HasVertexAttribute(VertexAttribute.Color))
        {
            mesh.SetColors(Pick(src.colors32, keep));
        }

        for (int ch = 0; ch < 4; ch++)
        {
            if (!src.HasVertexAttribute(VertexAttribute.TexCoord0 + ch))
            {
                continue;
            }

            int dim = src.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + ch);
            if (dim <= 2)
            {
                var uv = new List<Vector2>();
                src.GetUVs(ch, uv);
                mesh.SetUVs(ch, Pick(uv.ToArray(), keep));
            }
            else
            {
                var uv = new List<Vector4>();
                src.GetUVs(ch, uv);
                mesh.SetUVs(ch, Pick(uv.ToArray(), keep));
            }
        }

        mesh.subMeshCount = src.subMeshCount;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            mesh.SetTriangles(subTris[s], s, false);
        }

        mesh.RecalculateBounds();
        return mesh;
    }

    private static List<T> Pick<T>(T[] source, List<int> keep)
    {
        var list = new List<T>(keep.Count);
        foreach (int i in keep)
        {
            list.Add(source[i]);
        }

        return list;
    }

    // ------------------------------------------------------------------
    // 5. 측정
    // ------------------------------------------------------------------

    // 대상 렌더러가 라이트맵에서 차지하는 자리
    public static string LightmapUsage()
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        LightmapData[] maps = LightmapSettings.lightmaps;
        double rectTexels = 0;
        int lightmapped = 0;
        int probeLit = 0;
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (r.lightmapIndex < 0 || r.lightmapIndex >= maps.Length || maps[r.lightmapIndex].lightmapColor == null)
            {
                if (r.receiveGI == ReceiveGI.LightProbes)
                {
                    probeLit++;
                }

                continue;
            }

            Texture2D tex = maps[r.lightmapIndex].lightmapColor;
            Vector4 so = r.lightmapScaleOffset;
            rectTexels += (double)so.x * tex.width * so.y * tex.height;
            lightmapped++;
        }

        long bytes = 0;
        var sizes = new StringBuilder();
        foreach (LightmapData m in maps)
        {
            if (m.lightmapColor == null)
            {
                continue;
            }

            string p = AssetDatabase.GetAssetPath(m.lightmapColor);
            if (File.Exists(p))
            {
                bytes += new FileInfo(p).Length;
            }

            sizes.Append($"{m.lightmapColor.width}x{m.lightmapColor.height} ");
        }

        return $"라이트맵 {maps.Length}장 ({sizes.ToString().Trim()}), 파일 {bytes / 1048576.0:F1} MB | 라이트맵 받는 렌더러 {lightmapped}개, 차지한 자리 {rectTexels:N0} 텍셀 | 프로브로 받는 렌더러 {probeLit}개";
    }

    // 보이는 삼각형과 가려진 삼각형이 한 평면에서 맞닿은 변을 찾아, 보이는 쪽 안으로 0.5 / 1.5 / 2.5 / 4.5 텍셀 지점을 기록한다.
    // 적용 전 씬에서 한 번 부른다.
    public static string BuildJunctions()
    {
        s_Junctions.Clear();
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        float resolution = Lightmapping.lightingSettings.lightmapResolution;
        int edgeId = 0;
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!s_Entries.TryGetValue(KeyOf(r), out Entry e) || e.hiddenArea <= 0f || e.visibleArea <= 0f)
            {
                continue;
            }

            Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] verts = mesh.vertices;
            int[] tris = AllTriangles(mesh, out _);
            if (tris.Length / 3 != e.hidden.Length)
            {
                continue; // 이미 적용된 씬
            }

            Matrix4x4 l2w = r.transform.localToWorldMatrix;
            float texel = 1f / (resolution * Mathf.Max(0.01f, r.scaleInLightmap));
            var edges = new Dictionary<(Vector3Int, Vector3Int), List<(int tri, int corner)>>();
            for (int t = 0; t < e.hidden.Length; t++)
            {
                for (int k = 0; k < 3; k++)
                {
                    Vector3Int q0 = Quantize(verts[tris[t * 3 + k]]);
                    Vector3Int q1 = Quantize(verts[tris[t * 3 + (k + 1) % 3]]);
                    var key = Less(q0, q1) ? (q0, q1) : (q1, q0);
                    if (!edges.TryGetValue(key, out var list))
                    {
                        list = new List<(int, int)>(2);
                        edges[key] = list;
                    }

                    list.Add((t, k));
                }
            }

            foreach (var list in edges.Values)
            {
                if (list.Count != 2 || e.hidden[list[0].tri] == e.hidden[list[1].tri])
                {
                    continue;
                }

                var vis = e.hidden[list[0].tri] ? list[1] : list[0];
                var hid = e.hidden[list[0].tri] ? list[0] : list[1];
                Vector3 a = l2w.MultiplyPoint3x4(verts[tris[vis.tri * 3 + vis.corner]]);
                Vector3 b = l2w.MultiplyPoint3x4(verts[tris[vis.tri * 3 + (vis.corner + 1) % 3]]);
                Vector3 c = l2w.MultiplyPoint3x4(verts[tris[vis.tri * 3 + (vis.corner + 2) % 3]]);
                Vector3 nv = Vector3.Cross(b - a, c - a).normalized;
                Vector3 ha = l2w.MultiplyPoint3x4(verts[tris[hid.tri * 3]]);
                Vector3 hb = l2w.MultiplyPoint3x4(verts[tris[hid.tri * 3 + 1]]);
                Vector3 hc = l2w.MultiplyPoint3x4(verts[tris[hid.tri * 3 + 2]]);
                Vector3 nh = Vector3.Cross(hb - ha, hc - ha).normalized;
                if (Vector3.Dot(nv, nh) < 0.98f)
                {
                    continue; // 꺾인 변은 원래 밝기가 달라지는 곳이라 뺀다
                }

                Vector3 edge = b - a;
                float edgeLen = edge.magnitude;
                if (edgeLen < texel * 2f)
                {
                    continue;
                }

                Vector3 inward = Vector3.Cross(nv, edge / edgeLen);
                if (Vector3.Dot(inward, c - a) < 0f)
                {
                    inward = -inward;
                }

                int points = Mathf.Clamp(Mathf.FloorToInt(edgeLen / (texel * 2f)), 1, 12);
                for (int i = 0; i < points; i++)
                {
                    Vector3 onEdge = Vector3.Lerp(a, b, (i + 0.5f) / points);
                    var temp = new List<JunctionSample>(4);
                    for (int s = 0; s < s_JunctionSteps.Length; s++)
                    {
                        Vector3 p = onEdge + inward * (s_JunctionSteps[s] * texel);
                        if (!Barycentric(p, a, b, c, out Vector3 bary))
                        {
                            break;
                        }

                        // bary는 (a, b, c) 순서 = 원래 꼭짓점 (corner, corner+1, corner+2)
                        var ordered = new Vector3();
                        ordered[vis.corner] = bary.x;
                        ordered[(vis.corner + 1) % 3] = bary.y;
                        ordered[(vis.corner + 2) % 3] = bary.z;
                        temp.Add(new JunctionSample { key = e.key, tri = vis.tri, bary = ordered, edgeId = edgeId, step = s });
                    }

                    if (temp.Count == s_JunctionSteps.Length)
                    {
                        // 가려진 쪽으로 0.5텍셀 지점도 기록(step = -1). 적용 전 밝기로 "검은 쪽인지" 가른다.
                        Vector3 hp = onEdge - inward * (0.5f * texel);
                        if (Barycentric(hp, ha, hb, hc, out Vector3 hbary))
                        {
                            s_Junctions.Add(new JunctionSample { key = e.key, tri = hid.tri, bary = hbary, edgeId = edgeId, step = -1 });
                            s_Junctions.AddRange(temp);
                            edgeId++;
                        }
                    }
                }
            }
        }

        return $"경계 측정 지점 {edgeId}곳";
    }

    private static Vector3Int Quantize(Vector3 v)
    {
        return new Vector3Int(Mathf.RoundToInt(v.x * 10000f), Mathf.RoundToInt(v.y * 10000f), Mathf.RoundToInt(v.z * 10000f));
    }

    private static bool Less(Vector3Int a, Vector3Int b)
    {
        if (a.x != b.x)
        {
            return a.x < b.x;
        }

        return a.y != b.y ? a.y < b.y : a.z < b.z;
    }

    private static bool Barycentric(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 bary)
    {
        Vector3 v0 = b - a;
        Vector3 v1 = c - a;
        Vector3 v2 = p - a;
        float d00 = Vector3.Dot(v0, v0);
        float d01 = Vector3.Dot(v0, v1);
        float d11 = Vector3.Dot(v1, v1);
        float d20 = Vector3.Dot(v2, v0);
        float d21 = Vector3.Dot(v2, v1);
        float denom = d00 * d11 - d01 * d01;
        if (Mathf.Abs(denom) < 1e-12f)
        {
            bary = default;
            return false;
        }

        float v = (d11 * d20 - d01 * d21) / denom;
        float w = (d00 * d21 - d01 * d20) / denom;
        bary = new Vector3(1f - v - w, v, w);
        return bary.x >= 0f && bary.y >= 0f && bary.z >= 0f;
    }

    // 기록해 둔 경계 지점의 밝기를 지금 씬의 라이트맵에서 읽는다.
    // markBlack = true(적용 전 씬): 가려진 쪽이 검은 경계를 표시해 둔다. 적용 후 씬에서는 false로 불러 같은 분류를 쓴다.
    public static string MeasureJunctions(bool markBlack)
    {
        GameObject rootGo = GameObject.Find(BackgroundRootName);
        var byKey = new Dictionary<string, MeshRenderer>();
        foreach (MeshRenderer r in rootGo.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!r.name.EndsWith(HiddenSuffix, StringComparison.Ordinal))
            {
                byKey[KeyOf(r)] = r;
            }
        }

        var pixels = new Dictionary<int, Color[]>();
        var sizes = new Dictionary<int, Vector2Int>();
        var uvCache = new Dictionary<string, (Vector2[] uv, int[] tris)>();
        var lum = new float[s_Junctions.Count];
        var ok = new bool[s_Junctions.Count];
        for (int i = 0; i < s_Junctions.Count; i++)
        {
            JunctionSample js = s_Junctions[i];
            if (!byKey.TryGetValue(js.key, out MeshRenderer r) || !s_Entries.TryGetValue(js.key, out Entry e))
            {
                continue;
            }

            LightmapData[] maps = LightmapSettings.lightmaps;
            if (r.lightmapIndex < 0 || r.lightmapIndex >= maps.Length || maps[r.lightmapIndex].lightmapColor == null)
            {
                continue;
            }

            if (!uvCache.TryGetValue(js.key, out var mesh))
            {
                Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
                mesh = (m.uv2, AllTriangles(m, out _));
                uvCache[js.key] = mesh;
            }

            int tri = js.tri;
            if (mesh.tris.Length / 3 != e.hidden.Length)
            {
                // 적용된 씬: 원래 번호를 새 메쉬의 번호로 바꾼다. 떼어낸 삼각형은 라이트맵에 없다.
                if (e.newTriOfOld == null || e.newTriOfOld[tri] < 0)
                {
                    continue;
                }

                tri = e.newTriOfOld[tri];
            }

            if (mesh.uv == null || mesh.uv.Length == 0 || tri * 3 + 2 >= mesh.tris.Length)
            {
                continue;
            }

            Vector2 uv = mesh.uv[mesh.tris[tri * 3]] * js.bary.x + mesh.uv[mesh.tris[tri * 3 + 1]] * js.bary.y + mesh.uv[mesh.tris[tri * 3 + 2]] * js.bary.z;
            Vector4 so = r.lightmapScaleOffset;
            uv = new Vector2(uv.x * so.x + so.z, uv.y * so.y + so.w);
            if (!pixels.TryGetValue(r.lightmapIndex, out Color[] px))
            {
                px = ReadLightmap(maps[r.lightmapIndex].lightmapColor, out Vector2Int size);
                pixels[r.lightmapIndex] = px;
                sizes[r.lightmapIndex] = size;
            }

            lum[i] = Bilinear(px, sizes[r.lightmapIndex], uv);
            ok[i] = true;
        }

        // 지점별로 묶기: step -1(가려진 쪽), 0..3
        var groups = new Dictionary<int, int[]>();
        for (int i = 0; i < s_Junctions.Count; i++)
        {
            JunctionSample js = s_Junctions[i];
            if (!groups.TryGetValue(js.edgeId, out int[] idx))
            {
                idx = new[] { -1, -1, -1, -1, -1 };
                groups[js.edgeId] = idx;
            }

            idx[js.step + 1] = i;
        }

        var sum = new double[2, 3];
        var count = new int[2];
        int dark = 0;
        foreach (int[] idx in groups.Values)
        {
            if (idx[1] < 0 || idx[2] < 0 || idx[3] < 0 || idx[4] < 0 || !ok[idx[1]] || !ok[idx[2]] || !ok[idx[3]] || !ok[idx[4]])
            {
                continue;
            }

            float far = lum[idx[4]];
            if (far < 0.02f)
            {
                continue; // 원래 어두운 면은 비율이 의미 없다
            }

            if (markBlack)
            {
                bool black = idx[0] >= 0 && ok[idx[0]] && lum[idx[0]] < 0.1f * far;
                for (int k = 0; k < 5; k++)
                {
                    if (idx[k] >= 0)
                    {
                        JunctionSample js = s_Junctions[idx[k]];
                        js.hiddenSideBlack = black;
                        s_Junctions[idx[k]] = js;
                    }
                }
            }

            int g = s_Junctions[idx[1]].hiddenSideBlack ? 0 : 1;
            count[g]++;
            for (int k = 0; k < 3; k++)
            {
                sum[g, k] += lum[idx[k + 1]] / far;
            }

            if (lum[idx[1]] < 0.6f * far)
            {
                dark++;
            }
        }

        var sb = new StringBuilder();
        string[] names = { "가려진 쪽이 검은 경계", "가려진 쪽이 검지 않은 경계" };
        for (int g = 0; g < 2; g++)
        {
            if (count[g] == 0)
            {
                sb.AppendLine($"{names[g]}: 0곳");
                continue;
            }

            sb.AppendLine($"{names[g]}: {count[g]}곳, 4.5텍셀 안쪽 대비 밝기 0.5텍셀 {sum[g, 0] / count[g]:F3} / 1.5텍셀 {sum[g, 1] / count[g]:F3} / 2.5텍셀 {sum[g, 2] / count[g]:F3}");
        }

        sb.Append($"경계 바로 옆이 60% 미만으로 어두운 곳: {dark}곳 / {count[0] + count[1]}곳");
        return sb.ToString();
    }

    private static Color[] ReadLightmap(Texture2D tex, out Vector2Int size)
    {
        size = new Vector2Int(tex.width, tex.height);
        RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        Graphics.Blit(tex, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var cpu = new Texture2D(tex.width, tex.height, TextureFormat.RGBAFloat, false, true);
        cpu.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
        cpu.Apply(false);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Color[] px = cpu.GetPixels();
        UnityEngine.Object.DestroyImmediate(cpu);
        return px;
    }

    private static float Bilinear(Color[] px, Vector2Int size, Vector2 uv)
    {
        float x = Mathf.Clamp(uv.x * size.x - 0.5f, 0f, size.x - 1.001f);
        float y = Mathf.Clamp(uv.y * size.y - 0.5f, 0f, size.y - 1.001f);
        int x0 = (int)x;
        int y0 = (int)y;
        float fx = x - x0;
        float fy = y - y0;
        float l00 = Lum(px[y0 * size.x + x0]);
        float l10 = Lum(px[y0 * size.x + x0 + 1]);
        float l01 = Lum(px[(y0 + 1) * size.x + x0]);
        float l11 = Lum(px[(y0 + 1) * size.x + x0 + 1]);
        return Mathf.Lerp(Mathf.Lerp(l00, l10, fx), Mathf.Lerp(l01, l11, fx), fy);
    }

    private static float Lum(Color c)
    {
        return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    }

    // ------------------------------------------------------------------
    // 6. 캡처
    // ------------------------------------------------------------------

    public static string Capture(string file, Vector3 position, Vector3 euler, float fov, int width, int height)
    {
        var go = new GameObject("HiddenFaceCaptureCamera") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;
            cam.allowHDR = true;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            cam.targetTexture = null;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return "저장: " + file;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}

```
