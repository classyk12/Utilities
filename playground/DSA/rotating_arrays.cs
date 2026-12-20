class RotatingArrays
{
    public int[] solution(int[] A, int K)
    {
        int n = A.Length;
        if (n == 0) return A;           // empty array: nothing to rotate

        int shift = K % n;              // K full rotations are a no-op
        int[] result = new int[n];

        for (int i = 0; i < n; i++)
        {
            // var index = (i + shift) % n;
            // var a = result[index];
            result[(i + shift) % n] = A[i];
        }

        return result;
    }
}