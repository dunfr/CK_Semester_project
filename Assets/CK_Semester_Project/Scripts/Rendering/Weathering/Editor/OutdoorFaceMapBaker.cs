using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// '외벽 구운 빛 차단'의 실내 지도를 굽는다.
    /// 1) 위에서 내려다보며 건물을 여덟 겹까지 벗겨 그려서, 칸마다 면의 높이를 위에서부터 얻는다.
    /// 2) 위아래 면 사이에 사람 키 이상의 공간이 있고 아래 면이 바닥(위를 보는 면)인 칸을 '방'으로 본다.
    /// 3) 방 바로 옆에서 방 높이를 가로막는 것(벽)을 붙여 '건물 범위'를 만든다. 난간처럼 낮은 것은 벽이 아니다.
    /// 4) 건물 범위 안에 갇힌 빈 자리는 모두 메우고, 벽 밖으로 삐져나온 바닥·천장 테두리(처마 밑)와
    ///    가늘게 튀어나온 조각은 걷어내서 건물 범위의 경계가 외벽 바깥면에 오게 한다.
    /// 5) 경계까지의 거리(밖 +, 안 −)를 그림 한 장으로 저장한다.
    /// </summary>
    public static class OutdoorFaceMapBaker
    {
        private const float Cell = 0.125f;          // 지도 한 칸(m)
        private const int LayerCount = 8;           // 벗겨 그리는 겹 수
        private const float MinRoomHeight = 1.8f;   // 방으로 치는 가장 낮은 천장 높이(m)
        private const float MaxRoomHeight = 13f;    // 방으로 치는 가장 높은 천장 높이(m)
        private const float WallSearch = 1f;        // 방에서 이 거리 안의 가로막힌 칸을 벽으로 본다(m)
        private const float RimDepth = 2f;          // 벽 밖 테두리를 걷어내는 최대 깊이(m)
        private const float MinRoomArea = 6f;       // 이보다 작은 외톨이 방은 버린다(m²)
        private const float WallMinHeight = 2f;     // 벽은 바닥에서 적어도 이만큼 올라와야 한다(m)
        private const float WallMinCover = 1.5f;    // 벽은 방 높이 중 적어도 이만큼을 가린다(m)
        private const int CloseRadius = 4;          // 벽 조각 사이 실틈을 메우는 반지름(칸)
        private const int ThinRadius = 3;           // 이 반지름의 두 배보다 가늘게 튀어나온 조각은 건물 범위에서 뺀다(칸)
        private const int MaxCells = 4096;
        private const float NoSurface = -9000f;
        private const string PeelShaderName = "Hidden/Semester/Background/OutdoorFaceMapPeel";
        private const string MapFolder = "Assets/CK_Semester_Project/Graphics/Environment/Weathering/Maps";

        /// <summary>지도를 굽고 컴포넌트에 연결한다. 돌려주는 글은 결과 요약(실패하면 이유).</summary>
        public static string Bake(OutdoorFaceMap target, out bool ok)
        {
            ok = false;
            if (target == null)
            {
                return "대상이 없습니다.";
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return "플레이 중에는 구울 수 없습니다. 플레이를 멈추고 다시 눌러 주세요.";
            }
            Shader peel = Shader.Find(PeelShaderName);
            if (peel == null)
            {
                return "굽기용 셰이더(" + PeelShaderName + ")를 찾지 못했습니다.";
            }

            Bounds area = target.area;
            float x0 = Mathf.Floor(area.min.x / Cell) * Cell;
            float z0 = Mathf.Floor(area.min.z / Cell) * Cell;
            int w = Mathf.CeilToInt((area.max.x - x0) / Cell);
            int h = Mathf.CeilToInt((area.max.z - z0) / Cell);
            if (w < 16 || h < 16 || area.size.y <= 0.1f)
            {
                return "적용 범위 상자가 너무 작습니다.";
            }
            if (w > MaxCells || h > MaxCells)
            {
                return "적용 범위가 너무 넓습니다. 가로·세로 " + (MaxCells * Cell).ToString("0") + " m 이하로 줄여 주세요.";
            }

            // 건물 렌더러 모으기
            var renderers = new List<MeshRenderer>();
            var meshes = new List<Mesh>();
            var seen = new HashSet<MeshRenderer>();
            if (target.buildingRoots != null)
            {
                foreach (Transform root in target.buildingRoots)
                {
                    if (root == null)
                    {
                        continue;
                    }
                    foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (!r.enabled || !seen.Add(r) || !r.bounds.Intersects(area))
                        {
                            continue;
                        }
                        MeshFilter mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null)
                        {
                            continue;
                        }
                        renderers.Add(r);
                        meshes.Add(mf.sharedMesh);
                    }
                }
            }
            if (renderers.Count == 0)
            {
                return "'건물 부모'에 적용 범위 안의 메쉬가 없습니다. 건물이 들어 있는 부모 오브젝트를 넣어 주세요.";
            }

            int n = w * h;
            var layerY = new float[LayerCount][];
            var layerUp = new bool[LayerCount][];
            var layerId = new int[LayerCount][];
            try
            {
                Progress("건물을 위에서 내려다보는 중", 0.05f);
                Peel(renderers, meshes, peel, area, x0, z0, w, h, layerY, layerUp, layerId);

                Progress("방과 벽을 찾는 중", 0.45f);
                var boundsMin = new float[renderers.Count];
                var boundsMax = new float[renderers.Count];
                for (int i = 0; i < renderers.Count; i++)
                {
                    Bounds b = renderers[i].bounds;
                    boundsMin[i] = b.min.y;
                    boundsMax[i] = b.max.y;
                }

                // 방: 위에서부터 처음 만나는 '천장 – 바닥' 쌍
                var room = new bool[n];
                var ceil = new float[n];
                var floor = new float[n];
                for (int c = 0; c < n; c++)
                {
                    for (int k = 0; k < LayerCount - 1; k++)
                    {
                        float top = layerY[k][c];
                        float bottom = layerY[k + 1][c];
                        if (top <= NoSurface || bottom <= NoSurface)
                        {
                            break;
                        }
                        float gap = top - bottom;
                        if (gap >= MinRoomHeight && gap <= MaxRoomHeight && layerUp[k + 1][c])
                        {
                            room[c] = true;
                            ceil[c] = top;
                            floor[c] = bottom;
                            break;
                        }
                    }
                }
                RemoveSmallRegions(room, w, h, MinRoomArea / (Cell * Cell));
                float roomArea = Count(room) * Cell * Cell;
                if (roomArea <= 0f)
                {
                    return "방(바닥과 천장이 있는 공간)을 찾지 못했습니다. 건물 부모와 적용 범위를 확인해 주세요.";
                }

                // 벽: 방 바로 옆에서 방 높이를 가로막는 칸. 방 안의 기둥·가구도 '막힌 칸'으로 적어 둔다.
                // 높이는 둘레 1 m 안의 방 가운데 가장 낮은 바닥 ~ 가장 높은 천장으로 잰다.
                // (벽 윗면과 천장 사이 틈, 문 위 가로대 밑이 따로 방으로 잡혀도 벽은 벽으로 남는다.)
                var wall = new bool[n];
                var blocked = new bool[n];
                int search = Mathf.RoundToInt(WallSearch / Cell);
                float[] floorWide = Spread(floor, room, w, h, search, false);
                float[] ceilWide = Spread(ceil, room, w, h, search, true);
                var lows = new float[LayerCount];
                var highs = new float[LayerCount];
                for (int c = 0; c < n; c++)
                {
                    if (ceilWide[c] <= NoSurface)
                    {
                        continue;   // 둘레에 방이 없다
                    }
                    bool isWall = IsWall(layerY, layerId, boundsMin, boundsMax, c, floorWide[c], ceilWide[c], lows, highs);
                    if (room[c])
                    {
                        blocked[c] = isWall || Obstructs(layerY, layerId, boundsMin, boundsMax, c, floor[c], ceil[c], WallMinCover);
                    }
                    else if (isWall)
                    {
                        wall[c] = true;
                        blocked[c] = true;
                    }
                }

                // 모델이 없어도 실내로 치는 자리
                var manual = new bool[n];
                if (target.extraIndoorBoxes != null)
                {
                    foreach (Bounds box in target.extraIndoorBoxes)
                    {
                        int bx0 = Mathf.Max(Mathf.CeilToInt((box.min.x - x0) / Cell - 0.5f), 0);
                        int bx1 = Mathf.Min(Mathf.FloorToInt((box.max.x - x0) / Cell - 0.5f), w - 1);
                        int by0 = Mathf.Max(Mathf.CeilToInt((box.min.z - z0) / Cell - 0.5f), 0);
                        int by1 = Mathf.Min(Mathf.FloorToInt((box.max.z - z0) / Cell - 0.5f), h - 1);
                        for (int y = by0; y <= by1; y++)
                        {
                            for (int x = bx0; x <= bx1; x++)
                            {
                                manual[y * w + x] = true;
                            }
                        }
                    }
                }

                Progress("건물 범위를 만드는 중", 0.6f);
                var building = new bool[n];
                for (int c = 0; c < n; c++)
                {
                    building[c] = room[c] || wall[c] || manual[c];
                }
                building = Close(building, w, h, CloseRadius);
                int filled = FillHoles(building, w, h);

                // 벽 밖으로 삐져나온 바닥·천장 테두리 걷어내기: 바깥에서 안으로, 막힌 칸을 만날 때까지
                int before = Count(building);
                RemoveRim(building, blocked, manual, w, h, Mathf.RoundToInt(RimDepth / Cell));
                // 난간 끝·배관처럼 가늘게 튀어나온 조각은 뺀다(그 옆 외벽이 실내로 잘못 읽히지 않게).
                building = Open(building, manual, w, h, ThinRadius);
                int after = Count(building);

                Progress("경계까지의 거리를 재는 중", 0.75f);
                var outside = new bool[n];
                for (int c = 0; c < n; c++)
                {
                    outside[c] = !building[c];
                }
                float[] toBuilding = DistanceToTrue(building, w, h);
                float[] toOutside = DistanceToTrue(outside, w, h);
                var bytes = new byte[n];
                for (int c = 0; c < n; c++)
                {
                    float sd = building[c] ? -(toOutside[c] - 0.5f) * Cell : (toBuilding[c] - 0.5f) * Cell;
                    float v = Mathf.Clamp01((sd + OutdoorFaceMap.MapInside) / OutdoorFaceMap.MapRange);
                    bytes[c] = (byte)Mathf.RoundToInt(v * 255f);
                }

                Progress("지도를 저장하는 중", 0.9f);
                string path = SaveMap(target, bytes, w, h);
                var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (asset == null)
                {
                    return "지도 그림을 저장하지 못했습니다: " + path;
                }
                Undo.RecordObject(target, "실내 지도 굽기");
                target.map = asset;
                target.mapOrigin = new Vector2(x0, z0);
                target.mapSize = new Vector2(w * Cell, h * Cell);
                EditorUtility.SetDirty(target);
                if (!Application.isBatchMode && target.gameObject.scene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
                }
                target.Apply();

                ok = true;
                string message = "실내 지도를 구웠습니다 (" + w + "×" + h + "칸, 건물 메쉬 " + renderers.Count + "개).\n"
                    + "방 " + roomArea.ToString("0") + " m², 건물 범위 " + (after * Cell * Cell).ToString("0") + " m², "
                    + "안쪽 빈 자리 " + (filled * Cell * Cell).ToString("0") + " m² 메움, 벽 밖 테두리 " + ((before - after) * Cell * Cell).ToString("0") + " m² 걷어냄.\n"
                    + "저장: " + path;
                return message;
            }
            finally
            {
                if (!Application.isBatchMode)
                {
                    EditorUtility.ClearProgressBar();
                }
            }
        }

        private static void Progress(string text, float amount)
        {
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayProgressBar("실내 지도 굽기", text, amount);
            }
        }

        // 위에서 내려다보며 여덟 겹을 벗겨 그린다. 칸 번호 = 줄(z) × 가로 칸 수 + 칸(x).
        private static void Peel(List<MeshRenderer> renderers, List<Mesh> meshes, Shader peel, Bounds area,
            float x0, float z0, int w, int h, float[][] layerY, bool[][] layerUp, int[][] layerId)
        {
            int n = w * h;
            var material = new Material(peel) { hideFlags = HideFlags.HideAndDontSave };
            var cameraObject = new GameObject("OutdoorFaceMap Bake Camera") { hideFlags = HideFlags.HideAndDontSave };
            var descriptor = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGBFloat, 32) { sRGB = false };
            var current = new RenderTexture(descriptor) { filterMode = FilterMode.Point };
            var previous = new RenderTexture(descriptor) { filterMode = FilterMode.Point };
            var readback = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            RenderTexture active = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = h * Cell * 0.5f;
                camera.aspect = (float)w / h;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = area.size.y + 0.02f;
                camera.transform.SetPositionAndRotation(
                    new Vector3(x0 + w * Cell * 0.5f, area.max.y, z0 + h * Cell * 0.5f), Quaternion.Euler(90f, 0f, 0f));
                current.Create();
                previous.Create();
                int prevId = Shader.PropertyToID("_PeelPrev");
                int useId = Shader.PropertyToID("_PeelUse");
                int idId = Shader.PropertyToID("_PeelId");

                for (int layer = 0; layer < LayerCount; layer++)
                {
                    Progress("건물을 위에서 내려다보는 중 (" + (layer + 1) + "/" + LayerCount + ")", 0.05f + 0.05f * layer);
                    var cmd = new CommandBuffer { name = "OutdoorFaceMap Peel" };
                    cmd.SetRenderTarget(current);
                    cmd.ClearRenderTarget(true, true, new Color(-10000f, 0f, -1f, 0f));
                    cmd.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                    cmd.SetGlobalFloat(useId, layer > 0 ? 1f : 0f);
                    if (layer > 0)
                    {
                        cmd.SetGlobalTexture(prevId, previous);
                    }
                    for (int i = 0; i < renderers.Count; i++)
                    {
                        cmd.SetGlobalFloat(idId, i);
                        int subMeshes = meshes[i].subMeshCount;
                        for (int s = 0; s < subMeshes; s++)
                        {
                            cmd.DrawRenderer(renderers[i], material, s, 0);
                        }
                    }
                    Graphics.ExecuteCommandBuffer(cmd);
                    cmd.Release();

                    RenderTexture.active = current;
                    readback.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    RenderTexture.active = null;
                    var data = readback.GetRawTextureData<float>();
                    var ys = new float[n];
                    var ups = new bool[n];
                    var ids = new int[n];
                    for (int c = 0; c < n; c++)
                    {
                        ys[c] = data[c * 4];
                        ups[c] = data[c * 4 + 1] > 0.3f;
                        ids[c] = Mathf.RoundToInt(data[c * 4 + 2]);
                    }
                    layerY[layer] = ys;
                    layerUp[layer] = ups;
                    layerId[layer] = ids;

                    RenderTexture swap = previous;
                    previous = current;
                    current = swap;
                }
            }
            finally
            {
                RenderTexture.active = active;
                current.Release();
                previous.Release();
                UnityEngine.Object.DestroyImmediate(current);
                UnityEngine.Object.DestroyImmediate(previous);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        // 이 칸에 바닥~천장 사이를 가로막는 것이 있는가: 방 높이 한가운데에 면이 있거나, 그 높이에 걸친 키 큰 메쉬가 있다.
        private static bool Obstructs(float[][] layerY, int[][] layerId, float[] boundsMin, float[] boundsMax,
            int cell, float floor, float ceil, float minOverlap)
        {
            for (int k = 0; k < LayerCount; k++)
            {
                float y = layerY[k][cell];
                if (y <= NoSurface)
                {
                    break;
                }
                if (y > floor + 0.8f && y < ceil - 0.8f)
                {
                    return true;
                }
                int id = layerId[k][cell];
                if (id >= 0 && id < boundsMin.Length
                    && Mathf.Min(boundsMax[id], ceil) - Mathf.Max(boundsMin[id], floor) >= minOverlap)
                {
                    return true;
                }
            }
            return false;
        }

        private static int Count(bool[] mask)
        {
            int count = 0;
            for (int i = 0; i < mask.Length; i++)
            {
                if (mask[i])
                {
                    count++;
                }
            }
            return count;
        }

        // 이 칸이 벽인가: 이 칸에 있는 메쉬들의 높이 범위를 합친 것이 방 높이(floor~ceil)를 충분히 가리고,
        // 바닥에서 사람 키만큼은 올라와야 한다. 난간·화단·낮은 턱은 벽이 아니다.
        private static bool IsWall(float[][] layerY, int[][] layerId, float[] boundsMin, float[] boundsMax,
            int cell, float floor, float ceil, float[] lows, float[] highs)
        {
            int count = 0;
            for (int k = 0; k < LayerCount; k++)
            {
                if (layerY[k][cell] <= NoSurface)
                {
                    break;
                }
                int id = layerId[k][cell];
                if (id < 0 || id >= boundsMin.Length)
                {
                    continue;
                }
                float low = Mathf.Max(boundsMin[id], floor);
                float high = Mathf.Min(boundsMax[id], ceil);
                if (high <= low)
                {
                    continue;
                }
                // 낮은 쪽부터 차례로 끼워 넣는다
                int at = count;
                while (at > 0 && lows[at - 1] > low)
                {
                    lows[at] = lows[at - 1];
                    highs[at] = highs[at - 1];
                    at--;
                }
                lows[at] = low;
                highs[at] = high;
                count++;
            }
            if (count == 0)
            {
                return false;
            }
            float covered = 0f;
            float from = lows[0];
            float to = highs[0];
            for (int i = 1; i < count; i++)
            {
                if (lows[i] <= to)
                {
                    to = Mathf.Max(to, highs[i]);
                }
                else
                {
                    covered += to - from;
                    from = lows[i];
                    to = highs[i];
                }
            }
            covered += to - from;
            float height = ceil - floor;
            return covered >= Mathf.Min(WallMinCover, 0.5f * height)
                && to >= Mathf.Min(floor + WallMinHeight, ceil - 0.2f);
        }

        // 칸마다 둘레 radius 칸 안에 있는 방 칸의 값 중 가장 큰(또는 작은) 것. 방이 없으면 NoSurface 아래 값.
        private static float[] Spread(float[] values, bool[] room, int w, int h, int radius, bool largest)
        {
            const float none = -10000f;
            int n = w * h;
            var temp = new float[n];
            var result = new float[n];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float best = none;
                    int x1 = Mathf.Min(x + radius, w - 1);
                    for (int i = Mathf.Max(x - radius, 0); i <= x1; i++)
                    {
                        int c = y * w + i;
                        if (room[c] && (best <= none || (largest ? values[c] > best : values[c] < best)))
                        {
                            best = values[c];
                        }
                    }
                    temp[y * w + x] = best;
                }
            }
            for (int y = 0; y < h; y++)
            {
                int y0 = Mathf.Max(y - radius, 0);
                int y1 = Mathf.Min(y + radius, h - 1);
                for (int x = 0; x < w; x++)
                {
                    float best = none;
                    for (int j = y0; j <= y1; j++)
                    {
                        float v = temp[j * w + x];
                        if (v > none && (best <= none || (largest ? v > best : v < best)))
                        {
                            best = v;
                        }
                    }
                    result[y * w + x] = best;
                }
            }
            return result;
        }

        // 서로 붙은(상하좌우) 칸 덩어리 중 작은 것을 지운다.
        private static void RemoveSmallRegions(bool[] mask, int w, int h, float minCells)
        {
            int n = w * h;
            var visited = new bool[n];
            var queue = new int[n];
            for (int start = 0; start < n; start++)
            {
                if (!mask[start] || visited[start])
                {
                    continue;
                }
                int count = Flood(mask, visited, queue, start, w, h);
                if (count < minCells)
                {
                    for (int i = 0; i < count; i++)
                    {
                        mask[queue[i]] = false;
                    }
                }
            }
        }

        // start 에서 시작해 mask 가 참인 붙은 칸을 모두 queue 에 담고 개수를 돌려준다.
        private static int Flood(bool[] mask, bool[] visited, int[] queue, int start, int w, int h)
        {
            int head = 0;
            int tail = 0;
            queue[tail++] = start;
            visited[start] = true;
            while (head < tail)
            {
                int c = queue[head++];
                int x = c % w;
                int y = c / w;
                if (x > 0 && mask[c - 1] && !visited[c - 1]) { visited[c - 1] = true; queue[tail++] = c - 1; }
                if (x < w - 1 && mask[c + 1] && !visited[c + 1]) { visited[c + 1] = true; queue[tail++] = c + 1; }
                if (y > 0 && mask[c - w] && !visited[c - w]) { visited[c - w] = true; queue[tail++] = c - w; }
                if (y < h - 1 && mask[c + w] && !visited[c + w]) { visited[c + w] = true; queue[tail++] = c + w; }
            }
            return tail;
        }

        // 실틈 메우기: 반지름만큼 부풀렸다가 같은 만큼 깎는다(범위 밖은 빈 칸으로 본다).
        private static bool[] Close(bool[] mask, int w, int h, int radius)
        {
            int pw = w + radius * 2;
            int ph = h + radius * 2;
            var padded = new bool[pw * ph];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    padded[(y + radius) * pw + x + radius] = mask[y * w + x];
                }
            }
            bool[] grown = Box(padded, pw, ph, radius, true);
            bool[] shrunk = Box(grown, pw, ph, radius, false);
            var result = new bool[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    result[y * w + x] = shrunk[(y + radius) * pw + x + radius];
                }
            }
            return result;
        }

        // 네모 창으로 부풀리기(grow) 또는 깎기. 범위 밖은 빈 칸.
        // 깎았다가 다시 불려서, 지름 (radius × 2 + 1)칸보다 가는 돌출·외톨이 조각을 없앤다. 손으로 넣은 실내 상자는 그대로 둔다.
        private static bool[] Open(bool[] mask, bool[] keep, int w, int h, int radius)
        {
            int pw = w + radius * 2;
            int ph = h + radius * 2;
            var padded = new bool[pw * ph];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    padded[(y + radius) * pw + x + radius] = mask[y * w + x];
                }
            }
            bool[] shrunk = Box(padded, pw, ph, radius, false);
            bool[] grown = Box(shrunk, pw, ph, radius, true);
            var result = new bool[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int c = y * w + x;
                    result[c] = mask[c] && (keep[c] || grown[(y + radius) * pw + x + radius]);
                }
            }
            return result;
        }

        private static bool[] Box(bool[] src, int w, int h, int radius, bool grow)
        {
            var temp = new bool[w * h];
            var dst = new bool[w * h];
            var sum = new int[Mathf.Max(w, h) + 1];
            int window = radius * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                sum[0] = 0;
                for (int x = 0; x < w; x++)
                {
                    sum[x + 1] = sum[x] + (src[y * w + x] ? 1 : 0);
                }
                for (int x = 0; x < w; x++)
                {
                    int count = sum[Mathf.Min(x + radius + 1, w)] - sum[Mathf.Max(x - radius, 0)];
                    temp[y * w + x] = grow ? count > 0 : count == window;
                }
            }
            for (int x = 0; x < w; x++)
            {
                sum[0] = 0;
                for (int y = 0; y < h; y++)
                {
                    sum[y + 1] = sum[y] + (temp[y * w + x] ? 1 : 0);
                }
                for (int y = 0; y < h; y++)
                {
                    int count = sum[Mathf.Min(y + radius + 1, h)] - sum[Mathf.Max(y - radius, 0)];
                    dst[y * w + x] = grow ? count > 0 : count == window;
                }
            }
            return dst;
        }

        // 건물 범위에 완전히 둘러싸인 빈 자리를 모두 메우고, 메운 칸 수를 돌려준다.
        // 그런 자리는 건물 안쪽(벽 사이 틈, 천장 홈, 닫힌 칸)이라 실외로 치면 안 된다.
        private static int FillHoles(bool[] building, int w, int h)
        {
            int n = w * h;
            var empty = new bool[n];
            for (int c = 0; c < n; c++)
            {
                empty[c] = !building[c];
            }
            var outside = new bool[n];
            var queue = new int[n];
            // 가장자리와 이어진 빈 칸은 바깥
            for (int x = 0; x < w; x++)
            {
                if (empty[x] && !outside[x]) { Flood(empty, outside, queue, x, w, h); }
                int top = (h - 1) * w + x;
                if (empty[top] && !outside[top]) { Flood(empty, outside, queue, top, w, h); }
            }
            for (int y = 0; y < h; y++)
            {
                int left = y * w;
                if (empty[left] && !outside[left]) { Flood(empty, outside, queue, left, w, h); }
                int right = y * w + w - 1;
                if (empty[right] && !outside[right]) { Flood(empty, outside, queue, right, w, h); }
            }
            int filled = 0;
            for (int c = 0; c < n; c++)
            {
                if (empty[c] && !outside[c])
                {
                    building[c] = true;
                    filled++;
                }
            }
            return filled;
        }

        // 건물 범위 밖에서 안으로 depth 칸까지, 막히지 않은 칸을 따라 걷어낸다.
        private static void RemoveRim(bool[] building, bool[] blocked, bool[] manual, int w, int h, int depth)
        {
            int n = w * h;
            var frontier = new List<int>();
            for (int c = 0; c < n; c++)
            {
                if (!building[c])
                {
                    frontier.Add(c);
                }
            }
            var next = new List<int>();
            for (int step = 0; step < depth && frontier.Count > 0; step++)
            {
                next.Clear();
                for (int i = 0; i < frontier.Count; i++)
                {
                    int c = frontier[i];
                    int x = c % w;
                    int y = c / w;
                    if (x > 0) { TryRemove(c - 1, building, blocked, manual, next); }
                    if (x < w - 1) { TryRemove(c + 1, building, blocked, manual, next); }
                    if (y > 0) { TryRemove(c - w, building, blocked, manual, next); }
                    if (y < h - 1) { TryRemove(c + w, building, blocked, manual, next); }
                }
                List<int> swap = frontier;
                frontier = next;
                next = swap;
            }
        }

        private static void TryRemove(int c, bool[] building, bool[] blocked, bool[] manual, List<int> next)
        {
            if (building[c] && !blocked[c] && !manual[c])
            {
                building[c] = false;
                next.Add(c);
            }
        }

        // 칸마다 가장 가까운 '참' 칸까지의 거리(칸 단위). 참인 칸은 0.
        private static float[] DistanceToTrue(bool[] mask, int w, int h)
        {
            const double Inf = 1e20;
            int n = w * h;
            var squared = new double[n];
            for (int i = 0; i < n; i++)
            {
                squared[i] = mask[i] ? 0.0 : Inf;
            }
            int m = Mathf.Max(w, h);
            var f = new double[m];
            var d = new double[m];
            var v = new int[m];
            var z = new double[m + 1];
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++) { f[y] = squared[y * w + x]; }
                Transform1D(f, h, d, v, z);
                for (int y = 0; y < h; y++) { squared[y * w + x] = d[y]; }
            }
            var result = new float[n];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) { f[x] = squared[y * w + x]; }
                Transform1D(f, w, d, v, z);
                for (int x = 0; x < w; x++) { result[y * w + x] = (float)Math.Sqrt(Math.Min(d[x], 1e12)); }
            }
            return result;
        }

        // 한 줄 거리 변환(제곱 거리, Felzenszwalb–Huttenlocher).
        private static void Transform1D(double[] f, int count, double[] d, int[] v, double[] z)
        {
            const double Inf = 1e20;
            int k = -1;
            for (int q = 0; q < count; q++)
            {
                if (f[q] >= Inf)
                {
                    continue;
                }
                if (k < 0)
                {
                    k = 0;
                    v[0] = q;
                    z[0] = double.NegativeInfinity;
                    z[1] = double.PositiveInfinity;
                    continue;
                }
                double s;
                while (true)
                {
                    int p = v[k];
                    s = ((f[q] + (double)q * q) - (f[p] + (double)p * p)) / (2.0 * (q - p));
                    if (s <= z[k])
                    {
                        k--;
                    }
                    else
                    {
                        break;
                    }
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = double.PositiveInfinity;
            }
            if (k < 0)
            {
                for (int q = 0; q < count; q++) { d[q] = Inf; }
                return;
            }
            k = 0;
            for (int q = 0; q < count; q++)
            {
                while (z[k + 1] < q)
                {
                    k++;
                }
                int p = v[k];
                d[q] = (double)(q - p) * (q - p) + f[p];
            }
        }

        // 지도를 그림 파일로 저장하고 불러오기 설정을 맞춘다. 이미 연결된 지도가 있으면 그 파일을 덮어쓴다.
        private static string SaveMap(OutdoorFaceMap target, byte[] bytes, int w, int h)
        {
            string path = target.map != null ? AssetDatabase.GetAssetPath(target.map) : null;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                if (!AssetDatabase.IsValidFolder(MapFolder))
                {
                    string parent = Path.GetDirectoryName(MapFolder).Replace('\\', '/');
                    AssetDatabase.CreateFolder(parent, Path.GetFileName(MapFolder));
                }
                string sceneName = target.gameObject.scene.IsValid() && !string.IsNullOrEmpty(target.gameObject.scene.name)
                    ? target.gameObject.scene.name : "Scene";
                path = MapFolder + "/OutdoorFaceMap_" + sceneName + ".png";
            }
            var texture = new Texture2D(w, h, TextureFormat.R8, false, true);
            try
            {
                texture.SetPixelData(bytes, 0);
                texture.Apply(false, false);
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.SingleChannel;
                importer.sRGBTexture = false;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 8192;
                importer.isReadable = false;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return path;
        }
    }
}
