using UnityEngine;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>
    /// 캡슐 탈출 연출의 캐릭터 자세를 코드로 만든다(눕기 → 앉기 → 다리 내리기 → 착지).
    /// 몸 전체는 골반을 축으로 기울이고, 다리·척추·팔·머리는 캐릭터 기준 축으로 굽혀 Biped 뼈의 로컬 축과 관계없이 동작한다.
    /// 치마 뼈는 같은 쪽 허벅지를 따라 들어 허벅지가 치마를 뚫지 않게 한다.
    /// TODO: 전용 기상·착지 애니메이션 클립이 생기면 교체.
    /// </summary>
    public sealed class PodEscapePose
    {
        /// <summary>한 순간의 자세. 각도는 도, 높이는 m.</summary>
        public struct Pose
        {
            /// <summary>몸이 뒤로 누운 각도. 0이면 똑바로 섬, 90이면 등을 대고 누움.</summary>
            public float Tilt;
            /// <summary>캐릭터 루트에서 골반까지의 높이.</summary>
            public float PelvisHeight;
            /// <summary>허벅지를 앞으로 든 각도.</summary>
            public float HipFlex;
            /// <summary>무릎을 굽힌 각도.</summary>
            public float KneeFlex;
            /// <summary>상체를 앞으로 숙인 각도.</summary>
            public float SpineCurl;
            /// <summary>고개를 오른쪽으로 돌린 각도.</summary>
            public float HeadYaw;
            /// <summary>오른쪽 허벅지만 더 드는 각도. 한쪽 다리가 앞서 움직이게 할 때 쓴다.</summary>
            public float RightLegLift;
            /// <summary>두 팔을 뒤로 뻗은 각도. 음수면 앞으로 든다.</summary>
            public float ArmSwing;
            /// <summary>두 팔을 몸 바깥으로 벌린 각도.</summary>
            public float ArmSpread;
            /// <summary>두 팔꿈치를 굽힌 각도.</summary>
            public float ElbowBend;

            public static Pose Lerp(Pose a, Pose b, float t)
            {
                return new Pose
                {
                    Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t),
                    PelvisHeight = Mathf.Lerp(a.PelvisHeight, b.PelvisHeight, t),
                    HipFlex = Mathf.Lerp(a.HipFlex, b.HipFlex, t),
                    KneeFlex = Mathf.Lerp(a.KneeFlex, b.KneeFlex, t),
                    SpineCurl = Mathf.Lerp(a.SpineCurl, b.SpineCurl, t),
                    HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, t),
                    RightLegLift = Mathf.Lerp(a.RightLegLift, b.RightLegLift, t),
                    ArmSwing = Mathf.Lerp(a.ArmSwing, b.ArmSwing, t),
                    ArmSpread = Mathf.Lerp(a.ArmSpread, b.ArmSpread, t),
                    ElbowBend = Mathf.Lerp(a.ElbowBend, b.ElbowBend, t)
                };
            }
        }

        /// <summary>선 자세에서 캐릭터 루트(발바닥)부터 골반까지의 높이(m).</summary>
        public const float StandingPelvisHeight = 0.97f;
        private const float ThighLength = 0.45f;
        private const float CalfLength = 0.45f;
        // 척추 세 마디에 나눠 숙이는 비율.
        private static readonly float[] SpineShare = { 0.4f, 0.3f, 0.3f };
        // 치마 아래쪽 정점은 치마 뼈 체인에만 붙어 있어, 허벅지를 든 만큼 앞 치마 뼈를 들어야 허벅지가 치마 앞판을 뚫지 않는다.
        private const float FrontSkirtFollow = 1f;
        // 앉으면 뒤 치마는 엉덩이 밑으로 조금만 말려 들어간다.
        private const float BackSkirtFollow = 0.3f;

        private readonly Transform _visual;
        private readonly Vector3 _restPosition;
        private readonly Quaternion _restRotation;
        private readonly Transform[] _spines;
        private readonly Transform[] _thighs;
        private readonly Transform[] _calves;
        private readonly Transform _head;
        // 아래 배열은 모두 [왼쪽, 오른쪽] 순서.
        private readonly Transform[] _upperArms;
        private readonly Transform[] _forearms;
        private readonly Transform[] _frontSkirts;
        private readonly Transform[] _backSkirts;
        private Transform[] _bones = System.Array.Empty<Transform>();
        private Quaternion[] _baseRotations = System.Array.Empty<Quaternion>();

        public PodEscapePose(Transform visual)
        {
            _visual = visual;
            _restPosition = visual.localPosition;
            _restRotation = visual.localRotation;
            _spines = new[] { FindBone("Bip001 Spine"), FindBone("Bip001 Spine1"), FindBone("Bip001 Spine2") };
            _thighs = new[] { FindBone("Bip001 L Thigh"), FindBone("Bip001 R Thigh") };
            _calves = new[] { FindBone("Bip001 L Calf"), FindBone("Bip001 R Calf") };
            _head = FindBone("Bip001 Head");
            _upperArms = new[] { FindBone("Bip001 L UpperArm"), FindBone("Bip001 R UpperArm") };
            _forearms = new[] { FindBone("Bip001 L Forearm"), FindBone("Bip001 R Forearm") };
            // 푸시아 치마 체인: Xtra04는 앞, Xtra05는 뒤, Opp가 붙은 쪽이 왼쪽.
            _frontSkirts = new[] { FindBone("Bip001 Xtra04Opp"), FindBone("Bip001 Xtra04") };
            _backSkirts = new[] { FindBone("Bip001 Xtra05Opp"), FindBone("Bip001 Xtra05") };
        }

        /// <summary>다리·척추·머리 뼈를 찾았는지. 못 찾으면 몸 기울기만 적용한다.</summary>
        public bool HasBones => _thighs[0] != null && _thighs[1] != null && _calves[0] != null && _calves[1] != null;

        /// <summary>무릎·허벅지를 굽혀도 발이 바닥에 닿도록 골반이 내려가야 하는 높이(m).</summary>
        public static float LegDip(float hipFlex, float kneeFlex)
        {
            float height = ThighLength * Mathf.Cos(hipFlex * Mathf.Deg2Rad) + CalfLength * Mathf.Cos((kneeFlex - hipFlex) * Mathf.Deg2Rad);
            return Mathf.Max(0f, ThighLength + CalfLength - height);
        }

        /// <summary>
        /// 지금 뼈 회전을 굽히기 전 기준 자세로 저장한다. Animator를 끈 직후 호출해,
        /// 이후 매 프레임 같은 기준에 굽힘을 더한다(누적되지 않음).
        /// </summary>
        public void CaptureBones()
        {
            var bones = new System.Collections.Generic.List<Transform>();
            bones.AddRange(_spines);
            bones.AddRange(_thighs);
            bones.AddRange(_calves);
            bones.Add(_head);
            bones.AddRange(_upperArms);
            bones.AddRange(_forearms);
            bones.AddRange(_frontSkirts);
            bones.AddRange(_backSkirts);
            bones.RemoveAll(bone => bone == null);
            _bones = bones.ToArray();
            _baseRotations = System.Array.ConvertAll(_bones, bone => bone.localRotation);
        }

        /// <summary>몸 기울기와 뼈 굽힘을 적용한다. frame은 캐릭터 루트(오른쪽·위 축 기준).</summary>
        public void Apply(Pose pose, Transform frame)
        {
            // 엉덩이를 축으로 몸을 뒤로 눕힌다(머리가 -Z, 얼굴이 위).
            Quaternion bend = Quaternion.Euler(-pose.Tilt, 0f, 0f);
            Vector3 hip = Vector3.up * StandingPelvisHeight;
            _visual.localRotation = bend * _restRotation;
            _visual.localPosition = _restPosition + Vector3.up * pose.PelvisHeight - bend * hip;
            if (_bones.Length == 0)
            {
                return;
            }
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _baseRotations[i];
            }
            Vector3 right = frame.right;
            // 오른쪽 축 기준 +각도: 위쪽이 앞으로(숙이기), 아래쪽이 뒤로(무릎 굽힘). -각도: 다리가 앞으로(허벅지 들기).
            for (int i = 0; i < _spines.Length; i++)
            {
                RotateWorld(_spines[i], pose.SpineCurl * SpineShare[i], right);
            }
            // 가슴 앞 방향: 몸을 뒤로 누인 만큼과 상체를 숙인 만큼 돌아가 있다.
            Vector3 chestForward = Quaternion.AngleAxis(pose.SpineCurl, right) * _visual.forward;
            for (int side = 0; side < 2; side++)
            {
                float hipFlex = side == 0 ? pose.HipFlex : pose.HipFlex + pose.RightLegLift;
                RotateWorld(_thighs[side], -hipFlex, right);
                RotateWorld(_calves[side], pose.KneeFlex, right);
                // 다리를 뒤로 뻗을 때는 치마가 따라가지 않는다.
                float lift = Mathf.Max(0f, hipFlex);
                RotateWorld(_frontSkirts[side], -FrontSkirtFollow * lift, right);
                RotateWorld(_backSkirts[side], -BackSkirtFollow * lift, right);
                // 팔: 뒤로 뻗고(+), 몸 바깥으로 벌리고, 벌린 팔의 경첩 축으로 팔꿈치를 굽힌다.
                float spread = (side == 0 ? -1f : 1f) * pose.ArmSpread;
                RotateWorld(_upperArms[side], pose.ArmSwing, right);
                RotateWorld(_upperArms[side], spread, chestForward);
                RotateWorld(_forearms[side], -pose.ElbowBend, Quaternion.AngleAxis(spread, chestForward) * right);
            }
            RotateWorld(_head, pose.HeadYaw, _visual.up);
        }

        /// <summary>몸 기울기를 처음 상태로 돌린다. 뼈는 Animator를 다시 켜면 돌아온다.</summary>
        public void ResetVisual()
        {
            _visual.localPosition = _restPosition;
            _visual.localRotation = _restRotation;
        }

        private static void RotateWorld(Transform bone, float degrees, Vector3 axis)
        {
            if (bone != null && degrees != 0f)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
            }
        }

        private Transform FindBone(string boneName)
        {
            foreach (Transform child in _visual.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == boneName)
                {
                    return child;
                }
            }
            Debug.LogWarning($"PodEscapePose: '{_visual.name}' 아래에서 뼈 '{boneName}'을 찾지 못했습니다.", _visual);
            return null;
        }
    }
}
