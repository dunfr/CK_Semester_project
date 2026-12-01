using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [Serializable]
    public sealed class FuchsiaMonochromeImpactClip : PlayableAsset, ITimelineClipAsset
    {
        [SerializeField] private Material _material;
        [SerializeField] private Texture2D[] _frames;
        [SerializeField] private int[] _invertedFrames;
        [SerializeField, Min(0)] private int _proceduralFrameCount;
        [SerializeField] private ExposedReference<GameObject> _expandingDome;

        [SerializeField] private bool _sakuraBurst;
        internal bool SakuraBurst => _sakuraBurst;
        internal Material Material => _material;

        public override double duration => _sakuraBurst ? 21d / 30d : (_proceduralFrameCount > 0 ? _proceduralFrameCount : _frames?.Length ?? 0) / 30d;
        [SerializeField] private bool _allowSpeedMultiplier;
        public ClipCaps clipCaps => _allowSpeedMultiplier ? ClipCaps.SpeedMultiplier : ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<Frame>.Create(graph);
            playable.GetBehaviour().Clip = this;
            playable.GetBehaviour().ExpandingDome = _expandingDome.Resolve(graph.GetResolver());
            return playable;
        }

        internal bool TrySample(double time, out Texture2D mask, out bool inverted)
        {
            mask = null;
            inverted = false;
            if (_proceduralFrameCount > 0)
            {
                mask = Texture2D.whiteTexture;
                return _material != null && time >= 0d && time < duration;
            }
            if (_frames == null || _frames.Length == 0)
                return false;
            int index = (int)Math.Floor(Math.Max(0d, time) * 30d + .000001d);
            if (index >= _frames.Length)
                return false;
            mask = _frames[index];
            inverted = _invertedFrames != null && Array.IndexOf(_invertedFrames, index) >= 0;
            return mask && _material;
        }

        internal sealed class Frame : PlayableBehaviour
        {
            public FuchsiaMonochromeImpactClip Clip;
            public GameObject ExpandingDome;
        }
    }
}
