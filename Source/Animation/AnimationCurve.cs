namespace RayQueryLab.Animation;

public readonly record struct CurveKey(float Time, float Value, float InTangent = 0, float OutTangent = 0);

public sealed class AnimationCurve
{
    private readonly List<CurveKey> _keys = [];

    public IReadOnlyList<CurveKey> Keys => _keys;

    public AnimationCurve(params CurveKey[] keys)
    {
        foreach (CurveKey key in keys)
            AddKey(key);
    }

    public void AddKey(CurveKey key)
    {
        Validate(key);

        int index = _keys.FindIndex(k => k.Time >= key.Time);

        if (index < 0)
            _keys.Add(key);
        else if (_keys[index].Time == key.Time)
            _keys[index] = key;
        else
            _keys.Insert(index, key);
    }

    public void SetKey(int index, CurveKey key)
    {
        Validate(key);

        if (index > 0 && key.Time <= _keys[index - 1].Time)
            throw new ArgumentOutOfRangeException(nameof(key));

        if (index < _keys.Count - 1 && key.Time >= _keys[index + 1].Time)
            throw new ArgumentOutOfRangeException(nameof(key));

        _keys[index] = key;
    }

    public float Evaluate(float time)
    {
        if (_keys.Count == 0) return 0;

        if (time <= _keys[0].Time) return _keys[0].Value;
        if (time >= _keys[^1].Time) return _keys[^1].Value;

        int low = 0;
        int high = _keys.Count - 1;

        while (high - low > 1)
        {
            int middle = (low + high) / 2;

            if (_keys[middle].Time <= time)
                low = middle;
            else
                high = middle;
        }

        CurveKey a = _keys[low];
        CurveKey b = _keys[high];

        float duration = b.Time - a.Time;
        float t = (time - a.Time) / duration;

        return Hermite(a.Value, a.OutTangent * duration, b.Value, b.InTangent * duration, t);
    }

    private static float Hermite(float a, float tangentA, float b, float tangentB, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        float h00 = 2 * t3 - 3 * t2 + 1;
        float h10 = t3 - 2 * t2 + t;
        float h01 = -2 * t3 + 3 * t2;
        float h11 = t3 - t2;

        return h00 * a + h10 * tangentA + h01 * b + h11 * tangentB;
    }

    private static void Validate(CurveKey key)
    {
        if (!float.IsFinite(key.Time) || !float.IsFinite(key.Value) || !float.IsFinite(key.InTangent) || !float.IsFinite(key.OutTangent))
            throw new ArgumentOutOfRangeException(nameof(key));
    }
}