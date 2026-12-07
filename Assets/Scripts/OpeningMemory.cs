using System.Collections;
using UnityEngine;

/// <summary>
/// 1층 거울. [E] 를 누르면 속마음이 한 줄씩 나온다. 다 나오면 안내가 사라진다.
/// Mirror_1F_4, Mirror_1F_3, Mirror_1F_2, Mirror_1F_1 에 서로 다른 문장을 붙인다.
/// </summary>
public class OpeningMemory : MonoBehaviour
{
    public const string LineWhere = "Where... where am I..";
    public const string LineForget = "I can't remember..";
    public const string LineFind = "I think I was supposed to find something..";
    public const string LineCane = "Right.. it was that cane coming into the house";
    public const string LineStrange = "That's what made Grandma strange..";
    public const string LineControlled = "I'm being controlled..";
    public const string LineChair = "I have to wait until Grandma goes back to her chair..";
    public const string LineEscape = "I have to escape this house with the cane..";
    public const string LookLabel = "Look";

    string[] lines;

    public bool Playing { get; private set; }
    public bool Finished { get; private set; }
    public bool Available => !Playing && !Finished;

    public Vector3 PromptPosition
    {
        get
        {
            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return transform.position;
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }
    }

    /// <summary>거울마다 문장을 붙여 둔다. DoorInteractor 가 호출.</summary>
    public static void AttachToMirror()
    {
        Attach("Mirror_1F_4", new[] { LineWhere, LineForget, LineFind });
        Attach("Mirror_1F_3", new[] { LineCane, LineStrange });
        Attach("Mirror_1F_2", new[] { LineControlled, LineChair });
        Attach("Mirror_1F_1", new[] { LineEscape });
    }

    static void Attach(string name, string[] text)
    {
        var go = GameObject.Find(name);
        if (go == null) { Debug.LogWarning("[OpeningMemory] " + name + " 를 찾지 못함"); return; }
        var memory = go.GetComponent<OpeningMemory>();
        if (memory == null) memory = go.AddComponent<OpeningMemory>();
        memory.lines = text;
    }

    void Awake()
    {
        if (GetComponentInChildren<Collider>() != null) return;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
            var box = mf.gameObject.AddComponent<BoxCollider>();
            box.center = mf.sharedMesh.bounds.center;
            box.size = mf.sharedMesh.bounds.size;
        }
    }

    public void Play()
    {
        if (!Available) return;
        Playing = true;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        if (lines == null) { Playing = false; yield break; }
        for (int i = 0; i < lines.Length; i++)
        {
            AmbientMessage.Show(Loc.T(lines[i]));
            if (i < lines.Length - 1) yield return new WaitForSeconds(AmbientMessage.ReadTime);
        }
        Playing = false;
        Finished = true;
    }
}
