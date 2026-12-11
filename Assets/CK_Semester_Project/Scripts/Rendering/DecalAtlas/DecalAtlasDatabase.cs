using System;
using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 데칼 아틀라스 표. 원래 데칼 재질 하나가 아틀라스 재질의 어느 칸에 들어갔는지 적어 둔다.
    /// 메뉴 CK/데칼/아틀라스 굽기 가 만들고, 빌드·플레이 시작 때 씬 처리기가 읽어서
    /// 데칼 프로젝터의 재질을 아틀라스 재질로 바꾼다(씬 파일은 그대로).
    /// </summary>
    public sealed class DecalAtlasDatabase : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public Material source;
            public Material atlas;
            public Vector2 scale;
            public Vector2 bias;
            [Tooltip("구울 때의 원본 텍스처 해시. 원본이 바뀌면 이 칸은 쓰지 않는다.")]
            public string sourceTextureHash;
        }

        public List<Entry> entries = new List<Entry>();
    }
}
