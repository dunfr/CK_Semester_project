using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    public sealed class FuchsiaOrbVisibilityControlClip : ControlPlayableAsset
    {
        [SerializeField, Min(0f)] private double hideFrom;
        [SerializeField, Min(0f)] private double hideUntil;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var control = base.CreatePlayable(graph, owner);
            var source = sourceGameObject.Resolve(graph.GetResolver());
            if (source == null || hideUntil <= hideFrom)
                return control;

            var visibility = ScriptPlayable<OrbVisibility>.Create(graph);
            var behaviour = visibility.GetBehaviour();
            behaviour.Renderers = source.GetComponentsInChildren<ParticleSystemRenderer>(true);
            behaviour.HideFrom = hideFrom;
            behaviour.HideUntil = hideUntil;
            control.AddInput(visibility, 0, 1f);
            return control;
        }

        private sealed class OrbVisibility : PlayableBehaviour
        {
            public ParticleSystemRenderer[] Renderers;
            public double HideFrom;
            public double HideUntil;

            private readonly List<ParticleSystemRenderer> _hiddenRenderers = new();
            private bool _hidden;

            public override void PrepareFrame(Playable playable, FrameData info)
            {
                double time = playable.GetTime();
                bool hide = time >= HideFrom && time < HideUntil;
                if (hide == _hidden)
                    return;

                if (hide)
                {
                    // Keep the control clip simulating so the particles retain their playback state.
                    foreach (var renderer in Renderers)
                    {
                        if (renderer == null || renderer.forceRenderingOff)
                            continue;
                        renderer.forceRenderingOff = true;
                        _hiddenRenderers.Add(renderer);
                    }
                    _hidden = true;
                }
                else
                {
                    RestoreVisibility();
                }
            }

            public override void OnPlayableDestroy(Playable playable) => RestoreVisibility();

            private void RestoreVisibility()
            {
                foreach (var renderer in _hiddenRenderers)
                    if (renderer != null)
                        renderer.forceRenderingOff = false;

                _hiddenRenderers.Clear();
                _hidden = false;
            }
        }
    }
}
