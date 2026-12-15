using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.EditorTools
{
    // 실내 구역의 윤곽에 딱 맞는 천장 덮개를 만든다. 화면에도 보이고 그림자도 드리운다.
    // 전등이나 모듈에 구멍이 있어도 하늘이 보이거나 햇빛이 실내로 들어오지 않게 하는 용도다.
    // 배경 모듈을 옮기거나 추가한 뒤에는 메뉴로 다시 만들면 된다.
    // - 실내: 벽이나 천장이 있는 곳(바닥에서 2.2m 이상 올라간 메쉬가 있는 칸)과, 그런 칸으로 둘러싸인 안쪽.
    //   바닥만 있는 통로처럼 밖으로 트인 곳은 덮지 않는다.
    // - 높이: 주변 벽의 윗면. 높이가 다른 구역 사이는 세로 면으로 막고, 바깥 둘레는 막지 않는다.
    // - 층(Background_Layout_New의 자식)마다 따로 계산한다. 위층 아래에 있는 아래층 방도 자기 천장을 갖는다.
    public static class IndoorSunRoofBuilder
    {
        private const string RootName = "Background_Layout_New";
        private const string RoofName = "실내 천장 덮개";
        private const string MeshPath = "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo/IndoorSunRoof.asset";
        private const string MaterialPath = "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo/IndoorSunRoof.mat";
        private const float Cell = .25f;
        private const float WallHeight = 2.2f;
        private const float Lift = .03f;
        private const float HeightStep = .25f;
        // 벽 윗면 높이를 이 거리(칸) 안에서 찾아 맞춘다. 구멍 난 곳과 방 안쪽이 주변 벽 높이를 따라가게 한다.
        private const int HeightSearch = 8;

        [MenuItem("Tools/Background/실내 천장 덮개 다시 만들기")]
        public static void Build()
        {
            GameObject root = GameObject.Find(RootName);
            if (root == null)
            {
                Debug.LogWarning("실내 천장 덮개: " + RootName + " 오브젝트를 찾지 못했습니다.");
                return;
            }

            var meshVertices = new List<Vector3>();
            var indices = new List<int>();
            int covered = 0;
            try
            {
                foreach (Transform level in root.transform)
                {
                    covered += BuildLevel(level, meshVertices, indices);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            if (meshVertices.Count == 0)
            {
                Debug.LogWarning("실내 천장 덮개: 덮을 실내를 찾지 못했습니다.");
                return;
            }

            Mesh roofMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = roofMesh == null;
            if (isNew)
            {
                roofMesh = new Mesh { name = "IndoorSunRoof" };
            }
            roofMesh.Clear();
            roofMesh.indexFormat = meshVertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            roofMesh.SetVertices(meshVertices);
            roofMesh.SetTriangles(indices, 0);
            roofMesh.RecalculateNormals();
            roofMesh.RecalculateBounds();
            if (isNew)
            {
                AssetDatabase.CreateAsset(roofMesh, MeshPath);
            }
            else
            {
                EditorUtility.SetDirty(roofMesh);
            }

            Material roofMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (roofMaterial == null)
            {
                // 벽 윗면과 비슷한 밝은 회색. 색은 재질에서 바꾸면 된다(다시 만들어도 유지된다).
                roofMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "IndoorSunRoof" };
                roofMaterial.SetColor("_BaseColor", new Color(.55f, .57f, .62f));
                roofMaterial.SetFloat("_Smoothness", .2f);
                AssetDatabase.CreateAsset(roofMaterial, MaterialPath);
            }
            AssetDatabase.SaveAssets();

            GameObject roofObject = FindInScene(RoofName);
            if (roofObject == null)
            {
                roofObject = new GameObject(RoofName, typeof(MeshFilter), typeof(MeshRenderer));
            }
            roofObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            roofObject.transform.localScale = Vector3.one;
            roofObject.SetActive(true);
            roofObject.GetComponent<MeshFilter>().sharedMesh = roofMesh;
            MeshRenderer roofRenderer = roofObject.GetComponent<MeshRenderer>();
            roofRenderer.sharedMaterial = roofMaterial;
            roofRenderer.shadowCastingMode = ShadowCastingMode.On;
            roofRenderer.receiveShadows = true;
            roofRenderer.renderingLayerMask = 1u;
            GameObjectUtility.SetStaticEditorFlags(roofObject, 0);
            EditorSceneManager.MarkSceneDirty(roofObject.scene);
            Debug.Log("실내 천장 덮개: 실내 " + (covered * Cell * Cell).ToString("F0") + "㎡를 덮었습니다(면 " + indices.Count / 12 + "개).");
        }

        // 한 층의 실내 윤곽을 구해 천장 면을 추가한다. 덮은 칸 수를 돌려준다.
        private static int BuildLevel(Transform level, List<Vector3> meshVertices, List<int> indices)
        {
            var renderers = new List<MeshRenderer>();
            foreach (MeshRenderer renderer in level.GetComponentsInChildren<MeshRenderer>(false))
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (renderer.enabled && filter != null && filter.sharedMesh != null
                    && renderer.shadowCastingMode != ShadowCastingMode.Off
                    && renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
                {
                    renderers.Add(renderer);
                }
            }
            if (renderers.Count == 0)
            {
                return 0;
            }

            Bounds bounds = renderers[0].bounds;
            foreach (MeshRenderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            // 바깥에서 안으로 채워 들어갈 수 있도록 둘레에 빈 칸을 둔다.
            const int Margin = 4;
            float minX = bounds.min.x - Cell * Margin, minZ = bounds.min.z - Cell * Margin;
            int nx = Mathf.CeilToInt(bounds.size.x / Cell) + Margin * 2;
            int nz = Mathf.CeilToInt(bounds.size.z / Cell) + Margin * 2;
            var top = new float[nx * nz];
            var bottom = new float[nx * nz];
            var filled = new bool[nx * nz];

            var vertices = new List<Vector3>();
            float reach = Cell * .5f;
            for (int r = 0; r < renderers.Count; r++)
            {
                if (r % 100 == 0)
                {
                    EditorUtility.DisplayProgressBar("실내 천장 덮개", level.name + " 메쉬 읽는 중", r / (float)renderers.Count);
                }
                MeshRenderer renderer = renderers[r];
                Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
                mesh.GetVertices(vertices);
                for (int i = 0; i < vertices.Count; i++)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                }
                int[] triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                    float lowY = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), highY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                    var a2 = new Vector2(a.x, a.z);
                    var b2 = new Vector2(b.x, b.z);
                    var c2 = new Vector2(c.x, c.z);
                    int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - minX) / Cell), 0, nx - 1);
                    int x1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - minX) / Cell), 0, nx - 1);
                    int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - minZ) / Cell), 0, nz - 1);
                    int z1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - minZ) / Cell), 0, nz - 1);
                    bool single = x0 == x1 && z0 == z1;
                    for (int x = x0; x <= x1; x++)
                    {
                        for (int z = z0; z <= z1; z++)
                        {
                            if (!single)
                            {
                                var center = new Vector2(minX + (x + .5f) * Cell, minZ + (z + .5f) * Cell);
                                if (!NearTriangle(center, a2, b2, c2, reach))
                                {
                                    continue;
                                }
                            }
                            int index = x + z * nx;
                            if (!filled[index])
                            {
                                filled[index] = true;
                                top[index] = highY;
                                bottom[index] = lowY;
                            }
                            else
                            {
                                if (highY > top[index]) top[index] = highY;
                                if (lowY < bottom[index]) bottom[index] = lowY;
                            }
                        }
                    }
                }
            }

            // 벽이나 천장이 있는 칸.
            var solid = new bool[nx * nz];
            for (int i = 0; i < solid.Length; i++)
            {
                solid[i] = filled[i] && top[i] - bottom[i] >= WallHeight;
            }
            // 그 칸들로 둘러싸인 안쪽까지 실내로 본다: 바깥에서 벽을 넘지 않고 닿는 칸만 실외다.
            var outside = new bool[nx * nz];
            var queue = new Queue<int>();
            outside[0] = true;
            queue.Enqueue(0);
            while (queue.Count > 0)
            {
                int index = queue.Dequeue();
                int x = index % nx, z = index / nx;
                if (x > 0) Visit(index - 1, solid, outside, queue);
                if (x < nx - 1) Visit(index + 1, solid, outside, queue);
                if (z > 0) Visit(index - nx, solid, outside, queue);
                if (z < nz - 1) Visit(index + nx, solid, outside, queue);
            }
            var roof = new bool[nx * nz];
            int covered = 0;
            for (int i = 0; i < roof.Length; i++)
            {
                roof[i] = !outside[i];
                if (roof[i]) covered++;
            }
            if (covered == 0)
            {
                return 0;
            }

            // 천장 높이: 주변 벽의 윗면 중 가장 높은 곳. 가로·세로로 나눠 훑는다.
            EditorUtility.DisplayProgressBar("실내 천장 덮개", level.name + " 높이 맞추는 중", .9f);
            var height = new float[nx * nz];
            var pass = new float[nx * nz];
            for (int z = 0; z < nz; z++)
            {
                for (int x = 0; x < nx; x++)
                {
                    float best = float.NegativeInfinity;
                    for (int ox = Mathf.Max(0, x - HeightSearch); ox <= Mathf.Min(nx - 1, x + HeightSearch); ox++)
                    {
                        int index = ox + z * nx;
                        if (solid[index] && top[index] > best) best = top[index];
                    }
                    pass[x + z * nx] = best;
                }
            }
            for (int z = 0; z < nz; z++)
            {
                for (int x = 0; x < nx; x++)
                {
                    float best = float.NegativeInfinity;
                    for (int oz = Mathf.Max(0, z - HeightSearch); oz <= Mathf.Min(nz - 1, z + HeightSearch); oz++)
                    {
                        float value = pass[x + oz * nx];
                        if (value > best) best = value;
                    }
                    height[x + z * nx] = best;
                }
            }
            // 벽에서 먼 방 안쪽은 이미 정해진 이웃 높이를 이어받는다.
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 4000)
            {
                changed = false;
                for (int i = 0; i < roof.Length; i++)
                {
                    if (!roof[i] || !float.IsNegativeInfinity(height[i]))
                    {
                        continue;
                    }
                    int x = i % nx, z = i / nx;
                    float best = float.NegativeInfinity;
                    if (x > 0 && roof[i - 1]) best = Mathf.Max(best, height[i - 1]);
                    if (x < nx - 1 && roof[i + 1]) best = Mathf.Max(best, height[i + 1]);
                    if (z > 0 && roof[i - nx]) best = Mathf.Max(best, height[i - nx]);
                    if (z < nz - 1 && roof[i + nx]) best = Mathf.Max(best, height[i + nx]);
                    if (!float.IsNegativeInfinity(best))
                    {
                        pass[i] = best;
                        changed = true;
                    }
                    else
                    {
                        pass[i] = float.NegativeInfinity;
                    }
                }
                if (changed)
                {
                    for (int i = 0; i < roof.Length; i++)
                    {
                        if (roof[i] && float.IsNegativeInfinity(height[i]) && !float.IsNegativeInfinity(pass[i]))
                        {
                            height[i] = pass[i];
                        }
                    }
                }
            }
            for (int i = 0; i < roof.Length; i++)
            {
                if (roof[i])
                {
                    if (float.IsNegativeInfinity(height[i]))
                    {
                        roof[i] = false;
                        covered--;
                        continue;
                    }
                    height[i] = Mathf.Ceil(height[i] / HeightStep) * HeightStep + Lift;
                }
            }

            // 윗면: 같은 높이로 이어진 칸을 가로로 잇고, 위아래로 같은 줄이 겹치면 한 면으로 합친다.
            var open = new Dictionary<long, int>();
            var next = new Dictionary<long, int>();
            var starts = new List<Vector4>();
            for (int z = 0; z <= nz; z++)
            {
                next.Clear();
                if (z < nz)
                {
                    int x = 0;
                    while (x < nx)
                    {
                        int index = x + z * nx;
                        if (!roof[index])
                        {
                            x++;
                            continue;
                        }
                        int start = x;
                        float y = height[index];
                        while (x < nx && roof[x + z * nx] && Mathf.Approximately(height[x + z * nx], y))
                        {
                            x++;
                        }
                        long key = ((long)start << 40) | ((long)x << 20) | (long)Mathf.RoundToInt(y / HeightStep + 4096f);
                        if (open.TryGetValue(key, out int slot))
                        {
                            next[key] = slot;
                            open.Remove(key);
                        }
                        else
                        {
                            starts.Add(new Vector4(start, x, z, y));
                            next[key] = starts.Count - 1;
                        }
                    }
                }
                foreach (KeyValuePair<long, int> ended in open)
                {
                    Vector4 run = starts[ended.Value];
                    float xa = minX + run.x * Cell, xb = minX + run.y * Cell, za = minZ + run.z * Cell, zb = minZ + z * Cell;
                    AddQuad(meshVertices, indices, new Vector3(xa, run.w, za), new Vector3(xa, run.w, zb), new Vector3(xb, run.w, zb), new Vector3(xb, run.w, za));
                }
                open.Clear();
                foreach (KeyValuePair<long, int> kept in next)
                {
                    open[kept.Key] = kept.Value;
                }
            }

            // 옆면: 이웃 칸이 더 낮은 천장일 때만 그 높이까지 내린다. 바깥 둘레는 막지 않는다.
            AddSteps(meshVertices, indices, roof, height, nx, nz, minX, minZ, true);
            AddSteps(meshVertices, indices, roof, height, nx, nz, minX, minZ, false);
            return covered;
        }

        // 높이가 달라지는 경계를 따라 세로 면을 만든다. 같은 방향·같은 높이로 이어지는 경계는 한 면으로 잇는다.
        private static void AddSteps(List<Vector3> meshVertices, List<int> indices, bool[] roof, float[] height,
            int nx, int nz, float minX, float minZ, bool alongX)
        {
            int outer = alongX ? nz : nx, inner = alongX ? nx : nz;
            for (int o = 0; o < outer - 1; o++)
            {
                int i = 0;
                while (i < inner)
                {
                    int a = alongX ? i + o * nx : o + i * nx;
                    int b = alongX ? i + (o + 1) * nx : o + 1 + i * nx;
                    if (!roof[a] || !roof[b] || Mathf.Abs(height[a] - height[b]) < .01f)
                    {
                        i++;
                        continue;
                    }
                    int start = i;
                    float ha = height[a], hb = height[b];
                    while (i < inner)
                    {
                        int a2 = alongX ? i + o * nx : o + i * nx;
                        int b2 = alongX ? i + (o + 1) * nx : o + 1 + i * nx;
                        if (!roof[a2] || !roof[b2] || !Mathf.Approximately(height[a2], ha) || !Mathf.Approximately(height[b2], hb))
                        {
                            break;
                        }
                        i++;
                    }
                    float edge = (alongX ? minZ : minX) + (o + 1) * Cell;
                    float from = (alongX ? minX : minZ) + start * Cell, to = (alongX ? minX : minZ) + i * Cell;
                    float high = Mathf.Max(ha, hb), low = Mathf.Min(ha, hb);
                    Vector3 p0 = alongX ? new Vector3(from, high, edge) : new Vector3(edge, high, from);
                    Vector3 p1 = alongX ? new Vector3(to, high, edge) : new Vector3(edge, high, to);
                    AddQuad(meshVertices, indices, p0, p1, new Vector3(p1.x, low, p1.z), new Vector3(p0.x, low, p0.z));
                }
            }
        }

        private static void Visit(int index, bool[] solid, bool[] outside, Queue<int> queue)
        {
            if (!solid[index] && !outside[index])
            {
                outside[index] = true;
                queue.Enqueue(index);
            }
        }

        // 점이 삼각형 안에 있거나 변에서 reach 이내면 참. 세로로 선 벽(위에서 보면 선)도 잡힌다.
        private static bool NearTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c, float reach)
        {
            float d0 = Cross(b - a, p - a), d1 = Cross(c - b, p - b), d2 = Cross(a - c, p - c);
            bool negative = d0 < 0f || d1 < 0f || d2 < 0f;
            bool positive = d0 > 0f || d1 > 0f || d2 > 0f;
            if (!(negative && positive))
            {
                return true;
            }
            float limit = reach * reach;
            return SegmentDistanceSquared(p, a, b) <= limit || SegmentDistanceSquared(p, b, c) <= limit
                || SegmentDistanceSquared(p, c, a) <= limit;
        }

        private static float Cross(Vector2 u, Vector2 v)
        {
            return u.x * v.y - u.y * v.x;
        }

        private static float SegmentDistanceSquared(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.sqrMagnitude;
            float t = length > 1e-10f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length) : 0f;
            return (p - (a + ab * t)).sqrMagnitude;
        }

        private static void AddQuad(List<Vector3> vertices, List<int> indices, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
            indices.Add(start);
            indices.Add(start + 2);
            indices.Add(start + 3);
            // 뒷면은 정점을 따로 둔다(아래에서 올려다볼 때 조명이 맞게 들어가도록).
            int back = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            indices.Add(back);
            indices.Add(back + 2);
            indices.Add(back + 1);
            indices.Add(back);
            indices.Add(back + 3);
            indices.Add(back + 2);
        }

        private static GameObject FindInScene(string name)
        {
            foreach (Transform transform in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (transform.gameObject.scene.IsValid() && transform.name == name)
                {
                    return transform.gameObject;
                }
            }
            return null;
        }
    }
}
