using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 아이템 정보 데이터 (ScriptableObject). Assets/Resources/Items 안에 아이템마다 하나씩.
/// 이름과 사용법을 코드가 아니라 데이터 파일에서 읽어서, 인벤토리 툴팁 / 가방 설명에 씀.
/// 문구를 바꾸고 싶으면 에셋을 클릭해서 Inspector 에서 바로 고치면 됨 (코드 수정 X).
/// </summary>
[CreateAssetMenu(fileName = "Item_", menuName = "AnGrandma/Item Data")]
public class ItemData : ScriptableObject
{
    [Tooltip("아이템 id (ItemPickup.itemId 와 같아야 함)")]
    public string id;
    [Tooltip("툴팁에 보일 이름")]
    public string displayName;
    [Tooltip("툴팁에 보일 사용법")]
    [TextArea(2, 5)] public string usage;
    [Tooltip("한국어 사용법 (언어가 한국어일 때)")]
    [TextArea(2, 5)] public string usageKo;

    /// <summary>지금 언어의 사용법 (한국어가 비어 있으면 영어)</summary>
    public string LocalUsage => Loc.Korean && !string.IsNullOrEmpty(usageKo) ? usageKo : usage;
}

/// <summary>Resources/Items 의 ItemData 를 한 번 읽어서 id 로 찾아 줌</summary>
public static class ItemDatabase
{
    static Dictionary<string, ItemData> map;

    public static ItemData Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (map == null)
        {
            map = new Dictionary<string, ItemData>();
            foreach (var d in Resources.LoadAll<ItemData>("Items"))
                if (d != null && !string.IsNullOrEmpty(d.id)) map[d.id] = d;
        }
        return map.TryGetValue(id, out var data) ? data : null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => map = null;   // 플레이할 때마다 새로 읽음 (Inspector 에서 고친 문구 반영)
}
