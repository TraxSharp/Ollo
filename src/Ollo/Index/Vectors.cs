namespace Ollo.Index;

/// <summary>Arithmetic on embedding vectors, which are kept at length 1 so that similarity is a dot product.</summary>
public static class Vectors
{
    public static float[] Unit(float[] v)
    {
        var length = Math.Sqrt(v.Sum(x => (double)x * x));
        return length is 0 or double.NaN ? v : v.Select(x => (float)(x / length)).ToArray();
    }

    /// <summary>Cosine similarity of two unit vectors: 1 is the same direction, 0 unrelated. 0 when the sizes differ.</summary>
    public static double Similarity(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0)
            return 0;
        double sum = 0;
        for (var i = 0; i < a.Length; i++)
            sum += a[i] * b[i];
        return sum;
    }
}
