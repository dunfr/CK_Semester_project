#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;

namespace CK.SemesterProject.Battle.Tests
{
    public sealed class EnemySkillSequenceTeleportTests
    {
        private const string SequenceFolder = "Assets/CK_Semester_Project/Data/SkillSequences";

        // 순간이동 머티리얼이 비어 있으면 오류 없이 순간이동만 꺼져 몬스터가 미끄러지듯 접근하므로 에셋 단계에서 막는다.
        [Test]
        public void EnemyMovementSequencesHaveTeleportMaterials()
        {
            string[] guids = AssetDatabase.FindAssets("t:SkillSequenceAsset", new[] { SequenceFolder });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var sequence = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));
                if (!sequence.FindProperty("_isEnemySkill").boolValue || !sequence.FindProperty("_useMovement").boolValue)
                {
                    continue;
                }
                Assert.That(sequence.FindProperty("_enemyTeleport.Body").objectReferenceValue, Is.Not.Null, path);
                Assert.That(sequence.FindProperty("_enemyTeleport.Particles").objectReferenceValue, Is.Not.Null, path);
                // 순간이동 중에는 몬스터 자체 공격 모션이 꺼지므로, 시퀀스 클립이 없으면 선 자세로만 베기 이펙트가 나온다.
                Assert.That(sequence.FindProperty("_casterClip").objectReferenceValue, Is.Not.Null, path);
            }
        }
    }
}
#endif
