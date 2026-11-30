/// <summary>
/// 아이템 랜덤 배치용 난수 (GameSetup 이 사용).
/// 멀티에서는 두 컴퓨터가 같은 씨앗(방 코드)으로 시작해서 아이템이 똑같은 자리에 놓임.
/// 다른 스크립트가 UnityEngine.Random 을 써도 영향을 안 받게 따로 둠.
/// </summary>
public static class GameRng
{
    static System.Random rng = new System.Random();

    public static void Seed(int seed) => rng = new System.Random(seed);
    public static void Randomize() => rng = new System.Random();

    /// <summary>0~1</summary>
    public static float Value => (float)rng.NextDouble();
    public static float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    /// <summary>min 이상 max 미만 (UnityEngine.Random.Range(int,int) 와 같음)</summary>
    public static int Range(int min, int max) => max <= min ? min : rng.Next(min, max);

    /// <summary>문자열(방 코드)로 씨앗 만들기 (컴퓨터마다 같은 값)</summary>
    public static int SeedFrom(string s)
    {
        unchecked
        {
            int h = 17;
            foreach (char c in s ?? "") h = h * 31 + c;
            return h;
        }
    }
}
