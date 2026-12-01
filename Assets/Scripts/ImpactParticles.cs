using UnityEngine;

/// <summary>
/// 부딪힐 때 잠깐 튀는 Particle System 효과 (달걀 노른자 방울 / 접시 가루·반짝이 / 판자 나무 먼지).
/// 기존 효과(얼룩, 조각, 떨어지는 판자) 위에 얹기만 함. 보이기만 하는 효과라 게임 진행에는 영향 없음.
/// 파티클 오브젝트는 다 끝나면 스스로 지워짐 (stopAction = Destroy).
/// </summary>
public static class ImpactParticles
{
    public enum Kind { Egg, Plate, Wood }

    static Material mat;

    public static void Burst(Kind kind, Vector3 pos, Vector3 normal)
    {
        if (normal.sqrMagnitude < 1e-4f) normal = Vector3.up;
        var go = new GameObject("FX_" + kind);
        go.transform.SetPositionAndRotation(pos + normal.normalized * 0.03f, Quaternion.LookRotation(normal.normalized));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // 설정 끝난 뒤에 재생

        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.maxParticles = 40;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var size = ps.sizeOverLifetime;
        size.enabled = true;

        switch (kind)
        {
            case Kind.Egg:   // 노른자 방울 + 흰자
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.15f), new Color(1f, 0.97f, 0.85f));
                main.gravityModifier = 1.6f;
                shape.angle = 55f; shape.radius = 0.03f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
                col.color = Fade(1f);
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
                break;

            case Kind.Plate:   // 하얀 가루 + 반짝이
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.92f, 0.92f, 0.88f), new Color(0.85f, 0.95f, 1f));
                main.gravityModifier = 1.2f;
                shape.angle = 70f; shape.radius = 0.05f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });
                col.color = Fade(1f);
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
                break;

            case Kind.Wood:   // 나무 먼지 (천천히 퍼지면서 커짐)
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0.34f, 0.22f, 0.45f), new Color(0.6f, 0.5f, 0.36f, 0.35f));
                main.gravityModifier = -0.03f;
                shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.25f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
                col.color = Fade(0.6f);
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));
                break;
        }

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.material = GetMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        ps.Play();
    }

    // 처음엔 진하게, 끝으로 갈수록 투명하게
    static ParticleSystem.MinMaxGradient Fade(float startAlpha)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(startAlpha, 0.6f), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }

    // 동그랗고 가장자리가 부드러운 점 (한 번만 만들어 둠)
    static Material GetMaterial()
    {
        if (mat != null) return mat;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FX_SoftDot" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
            }
        tex.Apply();
        var shader = Shader.Find("Sprites/Default");   // 알파 섞기 + 파티클 색이 그대로 나옴 (URP 에서도 동작)
        mat = new Material(shader) { name = "FX_Particles", mainTexture = tex };
        return mat;
    }
}
