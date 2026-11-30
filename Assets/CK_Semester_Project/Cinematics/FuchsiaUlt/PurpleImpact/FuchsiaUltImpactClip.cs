using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    public sealed class FuchsiaUltImpactClip : ControlPlayableAsset
    {
        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            Playable control = base.CreatePlayable(graph, owner);
            GameObject source = sourceGameObject.Resolve(graph.GetResolver());
            if (!active || !source || prefabGameObject || postPlayback != ActivationControlPlayable.PostPlaybackState.Inactive)
                return control;

            // Unity's activation playable skips restoration if the graph was scrubbed but never played.
            var cleanup = ScriptPlayable<ResetPreview>.Create(graph);
            cleanup.GetBehaviour().Source = source;
            control.AddInput(cleanup, 0, 1f);
            return control;
        }

        private sealed class ResetPreview : PlayableBehaviour
        {
            public GameObject Source;

            public override void OnPlayableDestroy(Playable playable)
            {
                if (Source)
                    Source.SetActive(false);
            }
        }
    }
}
