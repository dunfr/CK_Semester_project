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

        internal Material Material => _material;

        public override double duration => (_frames?.Length ?? 0) / 30d;
        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<Frame>.Create(graph);
            playable.GetBehaviour().Clip = this;
            return playable;
        }

        internal bool TrySample(double time, out Texture2D mask, out bool inverted)
        {
            mask = null;
            inverted = false;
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
        }
    }
}
