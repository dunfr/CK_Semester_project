using CK.SemesterProject.UIAnimation;
using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Battle;
using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투 중 몬스터를 클릭/타겟팅했을 때 렌더러 하이라이트(림·아웃라인·클릭 플래시)를 표시한다.
    /// 조준 표시는 몸통의 BattleLockOnReticle 하나만 쓴다(발밑 링 제거, AD 협의).
    /// 강조 값은 재질 칸(서브메시)별 블록에 넣는다. 한 렌더러에 재질이 여럿이면(보스 상의: 옷·피부·금속) 기본색이 서로 달라서,
    /// 렌더러 블록 하나로 덮으면 첫 재질의 색이 나머지 칸까지 칠해진다(텍스처 없는 금속이 하얗게 뜬다).
    /// 렌더러 블록은 건드리지 않으므로 캐릭터 조명(CharacterLighting)과 머리 기준축(FuchsiaStyleAxes)이 매 프레임 넣는 값도 그대로 산다.
    /// </summary>
    public sealed class TutorialBattleTargetHighlight : IDisposable
    {
        private const float PulseDuration = 0.35f;

        private readonly int _baseColorId = Shader.PropertyToID("_BaseColor");
        private readonly int _colorId = Shader.PropertyToID("_Color");
        private readonly int _rimColorId = Shader.PropertyToID("_RimColor");
        private readonly int _rimStrengthId = Shader.PropertyToID("_RimStrength");
        private readonly int _rimPowerId = Shader.PropertyToID("_RimPower");
        private readonly int _depthRimColorId = Shader.PropertyToID("_DepthRimColor");
        private readonly int _depthRimStrengthId = Shader.PropertyToID("_DepthRimStrength");
        private readonly int _outlineColorId = Shader.PropertyToID("_OutlineColor");
        private readonly int _outlineWidthId = Shader.PropertyToID("_OutlineWidth");
        private readonly int _litBrightnessId = Shader.PropertyToID("_LitBrightness");

        private Transform _currentTarget;
        private Renderer[] _targetRenderers = Array.Empty<Renderer>();
        // 렌더러마다 강조 블록을 넣어 둔 재질 칸 수. 복원할 때 그 칸만 비운다.
        private int[] _appliedMaterialCounts = Array.Empty<int>();
        private readonly List<Material> _materials = new List<Material>();
        // MonoBehaviour 필드 초기화 중에는 만들 수 없으므로 처음 쓸 때 만든다.
        private MaterialPropertyBlock _block;
        private bool _hasAppliedBlocks;
        private float _pulseStartTime = -10f;

        public void TriggerSelectPulse(Transform target)
        {
            if (target != _currentTarget)
            {
                BindTarget(target);
            }
            _pulseStartTime = UIAnimationTime.Now;
        }

        public void UpdateHighlight(Transform target, BattleElement element, bool isVisible, bool applyRendererHighlight)
        {
            if (!isVisible || target == null || !target.gameObject.activeInHierarchy)
            {
                RestoreRenderers();
                return;
            }

            if (target != _currentTarget)
            {
                BindTarget(target);
                _pulseStartTime = UIAnimationTime.Now;
            }

            Color primaryColor = GetElementHighlightColor(element);
            float elapsed = UIAnimationTime.Now;
            float pulseAge = Mathf.Max(0f, elapsed - _pulseStartTime);
            float pulseNormalized = Mathf.Clamp01(pulseAge / PulseDuration);
            float clickFlash = 1f - Mathf.SmoothStep(0f, 1f, pulseNormalized);
            float breathe = 0.5f + 0.5f * Mathf.Sin(elapsed * 5.2f);

            // 몬스터 렌더러 림/아웃라인/클릭 플래시 하이라이트 갱신
            if (!applyRendererHighlight)
            {
                RestoreRenderers();
                return;
            }

            ApplyRendererHighlight(primaryColor, breathe, clickFlash);
        }

        public void Clear()
        {
            RestoreRenderers();
            _currentTarget = null;
            _targetRenderers = Array.Empty<Renderer>();
            _appliedMaterialCounts = Array.Empty<int>();
        }

        public void Dispose()
        {
            Clear();
        }

        private void BindTarget(Transform target)
        {
            RestoreRenderers();
            _currentTarget = target;
            if (target == null)
            {
                _targetRenderers = Array.Empty<Renderer>();
                _appliedMaterialCounts = Array.Empty<int>();
                return;
            }

            _targetRenderers = target.GetComponentsInChildren<Renderer>(true)
                .Where(r => r != null && !(r is ParticleSystemRenderer) && !(r is LineRenderer)
                    && r.GetComponent<TMPro.TMP_Text>() == null && r.GetComponent<TextMesh>() == null)
                .ToArray();
            _appliedMaterialCounts = new int[_targetRenderers.Length];
        }

        private void ApplyRendererHighlight(Color elementColor, float breathe, float clickFlash)
        {
            if (_targetRenderers.Length == 0)
            {
                return;
            }
            _hasAppliedBlocks = true;
            _block ??= new MaterialPropertyBlock();
            Color rimColor = Color.Lerp(elementColor, Color.white, 0.35f + clickFlash * 0.45f);
            float rimStrength = Mathf.Lerp(0.55f, 0.92f, breathe) + clickFlash * 0.45f;
            float rimPower = Mathf.Lerp(3.2f, 2.1f, clickFlash);
            float tintAmount = Mathf.Lerp(0.08f, 0.16f, breathe) + clickFlash * 0.38f;
            Color tintTarget = Color.Lerp(elementColor, Color.white, 0.45f);
            float depthRimStrength = Mathf.Lerp(0.75f, 1.2f, breathe) + clickFlash * 0.4f;
            float outlineBlend = 0.65f + clickFlash * 0.35f;
            float outlineScale = 1.18f + clickFlash * 0.35f;
            float brightnessScale = 1.08f + 0.08f * breathe + clickFlash * 0.28f;

            for (int i = 0; i < _targetRenderers.Length; i++)
            {
                Renderer r = _targetRenderers[i];
                if (r == null)
                {
                    continue;
                }
                // 지금의 렌더러 블록(다른 시스템이 매 프레임 넣는 조명 값 등)을 바탕으로 깔고, 재질 칸마다 그 재질의 원래 값에서 강조 값을 만든다.
                r.GetPropertyBlock(_block);
                _block.SetColor(_rimColorId, rimColor);
                _block.SetFloat(_rimStrengthId, rimStrength);
                _block.SetFloat(_rimPowerId, rimPower);
                _block.SetColor(_depthRimColorId, rimColor);
                _block.SetFloat(_depthRimStrengthId, depthRimStrength);
                r.GetSharedMaterials(_materials);
                for (int m = 0; m < _materials.Count; m++)
                {
                    Material mat = _materials[m];
                    Color baseColor = mat != null && mat.HasProperty(_baseColorId) ? mat.GetColor(_baseColorId)
                        : mat != null && mat.HasProperty(_colorId) ? mat.GetColor(_colorId) : Color.white;
                    Color outlineColor = mat != null && mat.HasProperty(_outlineColorId) ? mat.GetColor(_outlineColorId) : new Color(0.35f, 0.3f, 0.4f, 1f);
                    float outlineWidth = mat != null && mat.HasProperty(_outlineWidthId) ? mat.GetFloat(_outlineWidthId) : 1.25f;
                    float litBrightness = mat != null && mat.HasProperty(_litBrightnessId) ? mat.GetFloat(_litBrightnessId) : 1f;
                    Color tintedBase = Color.Lerp(baseColor, tintTarget, tintAmount);
                    _block.SetColor(_baseColorId, tintedBase);
                    _block.SetColor(_colorId, tintedBase);
                    _block.SetColor(_outlineColorId, Color.Lerp(outlineColor, rimColor, outlineBlend));
                    _block.SetFloat(_outlineWidthId, outlineWidth * outlineScale);
                    _block.SetFloat(_litBrightnessId, litBrightness * brightnessScale);
                    r.SetPropertyBlock(_block, m);
                }
                _appliedMaterialCounts[i] = _materials.Count;
            }
        }

        private void RestoreRenderers()
        {
            if (!_hasAppliedBlocks)
            {
                return;
            }
            for (int i = 0; i < _targetRenderers.Length && i < _appliedMaterialCounts.Length; i++)
            {
                Renderer r = _targetRenderers[i];
                if (r == null)
                {
                    continue;
                }
                // 재질 칸 블록만 비우면 렌더러 블록(원래 값)이 다시 쓰인다. 그 사이 재질 수가 줄었으면 남은 칸까지만 비운다.
                r.GetSharedMaterials(_materials);
                int count = Mathf.Min(_appliedMaterialCounts[i], _materials.Count);
                for (int m = 0; m < count; m++)
                {
                    r.SetPropertyBlock(null, m);
                }
                _appliedMaterialCounts[i] = 0;
            }
            _hasAppliedBlocks = false;
        }

        internal static Color GetElementHighlightColor(BattleElement element)
        {
            switch (element)
            {
                case BattleElement.Afterimage:
                    return new Color(0.25f, 0.9f, 1f, 1f);
                case BattleElement.Imprint:
                    return new Color(1f, 0.32f, 0.56f, 1f);
                case BattleElement.Oblivion:
                    return new Color(0.75f, 0.42f, 1f, 1f);
                default:
                    return new Color(0.45f, 0.92f, 1f, 1f);
            }
        }
    }
}
