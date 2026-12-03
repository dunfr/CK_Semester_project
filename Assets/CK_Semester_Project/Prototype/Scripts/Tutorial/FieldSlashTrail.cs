using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 필드 선제공격 때 칼날이 지나간 자리를 띠 모양으로 잠깐 남긴다.
    /// 칼날의 손잡이 쪽·칼끝 위치를 프레임마다 기록해 월드 좌표 띠 메시를 만든다.
    /// 게임 시간 기준이라 히트스톱 동안에는 궤적도 멈춰 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FieldSlashTrail : MonoBehaviour
    {
        private const string BladeSocketName = "BladeSocket";
        private const float Lifetime = 0.16f;
        private const int MaxSamples = 48;
        private const int Subdivisions = 4;

        // BladeSocket 부모(칼 뼈) 기준 칼날 범위. 칼 전체 1.38m 중 손잡이 쪽 약 0.3m를 뺀 부분(FuchsiaUpdatedAnimated에서 측정).
        private static readonly Vector3 BladeBase = new Vector3(-1.05f, 0.03f, 0f);
        private static readonly Vector3 BladeTip = new Vector3(0.02f, 0.04f, 0f);

        private readonly List<Vector3> _bases = new List<Vector3>();
        private readonly List<Vector3> _tips = new List<Vector3>();
        private readonly List<float> _times = new List<float>();
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();
        private Transform _blade;
        private Mesh _mesh;
        private bool _isEmitting;

        /// <summary>캐릭터 안의 BladeSocket을 찾아 궤적을 만든다. 칼이나 재질이 없으면 null.</summary>
        public static FieldSlashTrail Create(Transform character, Material material)
        {
            Transform blade = FindBlade(character);
            if (blade == null || material == null)
            {
                return null;
            }
            var trailObject = new GameObject("Field Slash Trail", typeof(MeshFilter), typeof(MeshRenderer));
            var renderer = trailObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var trail = trailObject.AddComponent<FieldSlashTrail>();
            trail._blade = blade;
            trail._mesh = new Mesh { name = "Field Slash Trail" };
            trail._mesh.MarkDynamic();
            trailObject.GetComponent<MeshFilter>().sharedMesh = trail._mesh;
            trail.enabled = false;
            return trail;
        }

        /// <summary>지금부터 칼 궤적을 그린다.</summary>
        public void Begin()
        {
            _bases.Clear();
            _tips.Clear();
            _times.Clear();
            _isEmitting = true;
            enabled = true;
        }

        /// <summary>새 궤적은 그만 그리고, 남은 궤적은 흐려지며 사라진다.</summary>
        public void Stop()
        {
            _isEmitting = false;
        }

        // Animator가 자세를 계산한 뒤에 칼 위치를 읽는다.
        private void LateUpdate()
        {
            float now = Time.time;
            if (_isEmitting && _blade != null)
            {
                _bases.Add(_blade.TransformPoint(BladeBase));
                _tips.Add(_blade.TransformPoint(BladeTip));
                _times.Add(now);
            }
            int expired = 0;
            while (expired < _times.Count && (now - _times[expired] > Lifetime || _times.Count - expired > MaxSamples))
            {
                expired++;
            }
            _bases.RemoveRange(0, expired);
            _tips.RemoveRange(0, expired);
            _times.RemoveRange(0, expired);
            RebuildMesh(now);
            if (!_isEmitting && _times.Count == 0)
            {
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        private void RebuildMesh(float now)
        {
            _mesh.Clear();
            if (_times.Count < 2)
            {
                return;
            }
            _vertices.Clear();
            _uvs.Clear();
            _triangles.Clear();
            int last = _times.Count - 1;
            for (int i = 0; i < last; i++)
            {
                // 칼이 빨리 돌면 프레임 사이 간격이 커서 각져 보이므로 기록한 점 사이를 곡선으로 메운다.
                int previous = Mathf.Max(i - 1, 0);
                int next = Mathf.Min(i + 2, last);
                for (int step = 0; step < Subdivisions; step++)
                {
                    float t = step / (float)Subdivisions;
                    AddEdge(CatmullRom(_bases[previous], _bases[i], _bases[i + 1], _bases[next], t),
                        CatmullRom(_tips[previous], _tips[i], _tips[i + 1], _tips[next], t),
                        Mathf.Lerp(_times[i], _times[i + 1], t), now);
                }
            }
            AddEdge(_bases[last], _tips[last], _times[last], now);
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        private void AddEdge(Vector3 bladeBase, Vector3 bladeTip, float time, float now)
        {
            float age = Mathf.Clamp01((now - time) / Lifetime);
            _vertices.Add(bladeBase);
            _vertices.Add(bladeTip);
            _uvs.Add(new Vector2(age, 0f));
            _uvs.Add(new Vector2(age, 1f));
            int current = _vertices.Count - 2;
            if (current == 0)
            {
                return;
            }
            _triangles.Add(current - 2);
            _triangles.Add(current - 1);
            _triangles.Add(current);
            _triangles.Add(current);
            _triangles.Add(current - 1);
            _triangles.Add(current + 1);
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t)
                + (3f * p1 - p0 - 3f * p2 + p3) * (t * t * t));
        }

        private static Transform FindBlade(Transform character)
        {
            foreach (Transform child in character.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == BladeSocketName)
                {
                    return child.parent;
                }
            }
            return null;
        }
    }
}
