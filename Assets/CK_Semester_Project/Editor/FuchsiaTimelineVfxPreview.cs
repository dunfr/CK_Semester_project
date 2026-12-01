using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Editor
{
    [InitializeOnLoad]
    internal static class FuchsiaTimelineVfxPreview
    {
        private static RefreshReason _pending;

        static FuchsiaTimelineVfxPreview()
        {
            Undo.postprocessModifications += OnInspectorChanged;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private static UndoPropertyModification[] OnInspectorChanged(UndoPropertyModification[] changes)
        {
            if (!IsPreviewingFuchsia()) return changes;

            var scene = TimelineEditor.inspectedDirector.gameObject.scene;
            foreach (var change in changes)
            {
                var target = change.currentValue?.target;
                if (target is Material or VolumeProfile or VolumeComponent)
                    QueueRefresh(RefreshReason.SceneNeedsUpdate);
                else if (target is Component component && component.gameObject.scene == scene
                    && (component is ParticleSystem or Renderer or Light or Volume
                        || component is Transform && component.GetComponentInChildren<ParticleSystem>(true)))
                    QueueRefresh(RefreshReason.ContentsModified);
            }

            return changes;
        }

        private static bool IsPreviewingFuchsia()
        {
            var director = TimelineEditor.inspectedDirector;
            return !EditorApplication.isPlayingOrWillChangePlaymode && director && director.playableGraph.IsValid()
                && AssetDatabase.GetAssetPath(director.playableAsset) == FuchsiaUltReferenceTimelineEditor.Folder
                    + "/TL_FuchsiaUlt_ReferenceEditable.playable";
        }

        private static void OnUndoRedo()
        {
            if (IsPreviewingFuchsia())
                QueueRefresh(RefreshReason.ContentsModified);
        }

        private static void QueueRefresh(RefreshReason reason)
        {
            if (_pending == 0)
                EditorApplication.delayCall += Refresh;
            _pending |= reason;
        }

        private static void Refresh()
        {
            var reason = _pending;
            _pending = 0;
            if (IsPreviewingFuchsia())
                TimelineEditor.Refresh(reason);
        }
    }
}
