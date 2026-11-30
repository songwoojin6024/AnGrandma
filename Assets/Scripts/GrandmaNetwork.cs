using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 멀티플레이: 할머니는 방장 컴퓨터에서만 생각하고 움직임.
///  - 방장: 할머니 위치 / 방향 / 애니메이션 상태 / 화났는지를 1초에 15번 참가자에게 보냄
///  - 참가자: GrandmaAI 를 멈추고(BecomePuppet) 받은 대로 부드럽게 따라 보여 줌
///  - 방장 할머니가 참가자를 잡으면 참가자 화면에 CAUGHT!
/// PlayerNetSync 가 멀티일 때만 할머니에 자동으로 붙임. 솔로에는 없음.
/// </summary>
public class GrandmaNetwork : MonoBehaviour
{
    const string MsgState = "AG_GrandmaState";
    const string MsgCaught = "AG_Caught";
    const string MsgEvent = "AG_GrandmaEvent";
    const string MsgWake = "AG_GrandmaWake";

    /// <summary>참가자 쪽에서 일어나 방장 할머니에게 전달하는 일</summary>
    public enum Ev : byte { Alert = 1, Noise, Plate, Egg, Trap, Music, Search, Hid }

    /// <summary>참가자: 방장 할머니가 지금 곰덫에 걸릴 수 있는 상태인지</summary>
    public bool HostCanBeTrapped { get; private set; }
    public float sendRate = 15f;
    public float smoothing = 12f;

    public static GrandmaNetwork Instance { get; private set; }

    GrandmaAI ai;
    Animator anim;
    NetworkManager nm;
    float sendTimer;

    // 참가자: 받은 값
    bool got;
    Vector3 tPos; Quaternion tRot = Quaternion.identity;
    int tState, curState;
    float tSpeed, tAnimSpeed = 1f;
    bool tAngry;

    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Start()
    {
        nm = NetworkManager.Singleton;
        ai = GetComponent<GrandmaAI>();
        anim = GetComponentInChildren<Animator>();
        if (!PlayerNetSync.Active || nm.CustomMessagingManager == null || ai == null || anim == null) { enabled = false; return; }
        Instance = this;
        if (!nm.IsServer) ai.BecomePuppet();
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgState, OnState);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgCaught, OnCaught);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgEvent, OnEvent);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgWake, OnWake);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (nm != null && nm.CustomMessagingManager != null)
        {
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgState);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgCaught);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgEvent);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgWake);
        }
    }

    void Update()
    {
        if (nm == null || !nm.IsListening) return;
        if (nm.IsServer)
        {
            sendTimer -= Time.deltaTime;
            if (sendTimer <= 0f) { sendTimer = 1f / Mathf.Max(1f, sendRate); SendState(); }
            return;
        }
        if (!got) return;

        // 참가자: 따라가기
        float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        if ((transform.position - tPos).sqrMagnitude > 4f) transform.SetPositionAndRotation(tPos, tRot);   // 의자에 앉기 등 순간이동
        else transform.SetPositionAndRotation(Vector3.Lerp(transform.position, tPos, k), Quaternion.Slerp(transform.rotation, tRot, k));
        if (tState != 0 && tState != curState)
        {
            curState = tState;
            anim.CrossFadeInFixedTime(tState, 0.2f, 0);
        }
        anim.SetFloat(SpeedHash, tSpeed, 0.1f, Time.deltaTime);
        anim.speed = tAnimSpeed;
        ai.SetAngryLook(tAngry);
    }

    void SendState()
    {
        var cmm = nm.CustomMessagingManager;
        if (cmm == null) return;
        // 넘어가는 중이면 넘어갈 상태를 보냄 (참가자도 같은 상태로 넘어가게)
        var st = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
        using var w = new FastBufferWriter(64, Allocator.Temp);
        w.WriteValueSafe(transform.position);
        w.WriteValueSafe(transform.rotation);
        w.WriteValueSafe(st.fullPathHash);
        w.WriteValueSafe(anim.GetFloat(SpeedHash));
        w.WriteValueSafe(anim.speed);
        w.WriteValueSafe(ai.IsAngry);
        w.WriteValueSafe(ai.CanBeTrapped);
        foreach (var id in nm.ConnectedClientsIds)
            if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgState, id, w, NetworkDelivery.UnreliableSequenced);
    }

    void OnState(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out tPos);
        r.ReadValueSafe(out tRot);
        r.ReadValueSafe(out tState);
        r.ReadValueSafe(out tSpeed);
        r.ReadValueSafe(out tAnimSpeed);
        r.ReadValueSafe(out tAngry);
        r.ReadValueSafe(out bool canTrap);
        HostCanBeTrapped = canTrap;
        if (!got) transform.SetPositionAndRotation(tPos, tRot);
        got = true;
    }

    // ------------------------------------------------------------------ 잡힘
    /// <summary>방장: 할머니가 참가자를 잡음 → 참가자 화면에서 CAUGHT!</summary>
    public void SendCaughtRemote()
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null) return;
        using var w = new FastBufferWriter(8, Allocator.Temp);
        w.WriteValueSafe((byte)1);
        foreach (var id in nm.ConnectedClientsIds)
            if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgCaught, id, w, NetworkDelivery.Reliable);
    }

    void OnCaught(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte _);
        if (ai != null) ai.CaughtByHost();
    }

    // ------------------------------------------------------------------ 참가자 → 방장: 할머니가 반응할 일
    /// <summary>참가자 화면에서 일어난 일 (지팡이 줍기, 접시 / 계란, 덫, 오르골, 큰 소리 등)을 방장 할머니에게 전달</summary>
    public void Forward(Ev ev, Vector3 pos, float value, bool flag)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null || nm.IsServer) return;
        using var w = new FastBufferWriter(32, Allocator.Temp);
        w.WriteValueSafe((byte)ev);
        w.WriteValueSafe(pos);
        w.WriteValueSafe(value);
        w.WriteValueSafe(flag);
        cmm.SendNamedMessage(MsgEvent, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
    }

    void OnEvent(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte evb);
        r.ReadValueSafe(out Vector3 pos);
        r.ReadValueSafe(out float value);
        r.ReadValueSafe(out bool flag);
        if (ai == null || !nm.IsServer) return;
        switch ((Ev)evb)
        {
            case Ev.Alert:  ai.Alert(pos); break;
            case Ev.Noise:  ai.HearNoise(pos, value); break;
            case Ev.Plate:  ai.HearPlate(pos, value); break;
            case Ev.Egg:    ai.HitByEgg(flag, pos); break;
            case Ev.Trap:   if (ai.CanBeTrapped) ai.StepOnTrap(pos, value); break;
            case Ev.Search: ai.SearchArea(pos, value); break;
            case Ev.Music:  { var box = Nearest<MusicBox>(pos); if (box != null) ai.HearMusic(box); break; }
            case Ev.Hid:    { var spot = Nearest<HidingSpot>(pos); if (spot != null) ai.OnPlayerHid(spot); break; }
        }
    }

    static T Nearest<T>(Vector3 pos) where T : Component
    {
        T best = null; float bd = 4f;   // 2m 안에서 가장 가까운 것
        foreach (var c in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            float d = (c.transform.position - pos).sqrMagnitude;
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    // ------------------------------------------------------------------ 방장 → 참가자: 깨어나는 컷신
    public void SendWake(bool seated)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null || !nm.IsServer) return;
        using var w = new FastBufferWriter(8, Allocator.Temp);
        w.WriteValueSafe(seated);
        foreach (var id in nm.ConnectedClientsIds)
            if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgWake, id, w, NetworkDelivery.Reliable);
    }

    void OnWake(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out bool seated);
        if (ai != null) ai.PlayWakeCutscene(seated);
    }
}
