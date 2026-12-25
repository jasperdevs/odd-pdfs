namespace OddPdfs.Engine.Editing;

/// <summary>
/// Finds what two long lists have in common, in the same order. First the parts that are there only once in both, which is
/// quick for whole books, and then what is between them, word by word.
/// </summary>
internal static class WordDiff
{
    /// <summary>So many differences in one place that nobody would call it the same text any more.</summary>
    private const int MostDifferences = 2000;
    private const int Small = 400;

    /// <returns>For each word of the first list its place in the second one, or -1. The places only go up.</returns>
    public static int[] Match(int[] a, int[] b, CancellationToken stop = default)
    {
        var match = new int[a.Length];
        Array.Fill(match, -1);
        // Not by calling itself, because a book can have more of these gaps in each other than a thread has room for.
        var waiting = new Stack<(int ALow, int AHigh, int BLow, int BHigh)>();
        waiting.Push((0, a.Length, 0, b.Length));
        while (waiting.TryPop(out var part))
        {
            stop.ThrowIfCancellationRequested();
            var (aLow, aHigh, bLow, bHigh) = part;
            while (aLow < aHigh && bLow < bHigh && a[aLow] == b[bLow])
                match[aLow++] = bLow++;
            while (aLow < aHigh && bLow < bHigh && a[aHigh - 1] == b[bHigh - 1])
                match[--aHigh] = --bHigh;
            if (aLow == aHigh || bLow == bHigh)
                continue;
            if (aHigh - aLow + (bHigh - bLow) <= Small)
            {
                Closely(a, b, aLow, aHigh, bLow, bHigh, match);
                continue;
            }

            // Several words in a row say more than one, so a word that is there by chance doesn't lead astray.
            var fixedPoints = Once(a, b, aLow, aHigh, bLow, bHigh, 4);
            if (fixedPoints.Count == 0)
                fixedPoints = Once(a, b, aLow, aHigh, bLow, bHigh, 1);
            if (fixedPoints.Count == 0)
            {
                Closely(a, b, aLow, aHigh, bLow, bHigh, match);
                continue;
            }

            int atA = aLow, atB = bLow;
            foreach (var (pointA, pointB) in fixedPoints)
            {
                if (pointA < atA || pointB < atB)
                    continue;
                int startA = pointA, startB = pointB, endA = pointA, endB = pointB;
                while (startA > atA && startB > atB && a[startA - 1] == b[startB - 1])
                    (startA, startB) = (startA - 1, startB - 1);
                while (endA < aHigh && endB < bHigh && a[endA] == b[endB])
                    (endA, endB) = (endA + 1, endB + 1);
                for (int i = startA; i < endA; i++)
                    match[i] = startB + i - startA;
                if (startA > atA && startB > atB)
                    waiting.Push((atA, startA, atB, startB));
                (atA, atB) = (endA, endB);
            }

            if (atA < aHigh && atB < bHigh)
                waiting.Push((atA, aHigh, atB, bHigh));
        }

        return match;
    }

    /// <summary>Where so many words in a row are that are there exactly once in both parts. As many of them as are in the same order.</summary>
    private static List<(int A, int B)> Once(int[] a, int[] b, int aLow, int aHigh, int bLow, int bHigh, int length)
    {
        var seen = new Dictionary<ulong, (int A, int B)>();
        const int none = -1, many = -2;
        ulong Sum(int[] list, int at)
        {
            ulong sum = 0;
            for (int i = 0; i < length; i++)
                sum = (sum ^ (uint)list[at + i]) * 0x9E3779B97F4A7C15 + (sum >> 29);
            return sum;
        }

        for (int i = aLow; i + length <= aHigh; i++)
        {
            ref var place = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(seen, Sum(a, i), out bool isThere);
            place = isThere ? (many, none) : (i, none);
        }

        for (int i = bLow; i + length <= bHigh; i++)
        {
            ref var place = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(seen, Sum(b, i));
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref place))
                place.B = place.B == none ? i : many;
        }

        var points = seen.Values.Where(place => place.A >= 0 && place.B >= 0 && a.AsSpan(place.A, length).SequenceEqual(b.AsSpan(place.B, length))).ToList();
        points.Sort();
        return Rising(points);
    }

    /// <summary>The longest part of the list where both numbers only go up.</summary>
    private static List<(int A, int B)> Rising(List<(int A, int B)> points)
    {
        var ends = new List<int>();
        var before = new int[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            int low = 0, high = ends.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (points[ends[middle]].B < points[i].B)
                    low = middle + 1;
                else
                    high = middle;
            }

            before[i] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count)
                ends.Add(i);
            else
                ends[low] = i;
        }

        var result = new List<(int, int)>();
        for (int i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = before[i])
            result.Add(points[i]);
        result.Reverse();
        return result;
    }

    /// <summary>The way of Eugene Myers: with as few words as possible that are gone or new.</summary>
    private static void Closely(int[] a, int[] b, int aLow, int aHigh, int bLow, int bHigh, int[] match)
    {
        int n = aHigh - aLow, m = bHigh - bLow, most = Math.Min(n + m, MostDifferences);
        var reached = new int[most * 2 + 3];
        var steps = new List<int[]>();
        int middle = most + 1;
        for (int d = 0; d <= most; d++)
        {
            steps.Add(reached[(middle - d - 1)..(middle + d + 2)]);
            for (int k = -d; k <= d; k += 2)
            {
                int x = k == -d || k != d && reached[middle + k - 1] < reached[middle + k + 1] ? reached[middle + k + 1] : reached[middle + k - 1] + 1, y = x - k;
                while (x < n && y < m && a[aLow + x] == b[bLow + y])
                    (x, y) = (x + 1, y + 1);
                reached[middle + k] = x;
                if (x < n || y < m)
                    continue;
                // Back the way it came.
                for (int step = d; x > 0 || y > 0; step--)
                {
                    var known = steps[step];
                    int zero = step + 1, line = x - y;
                    int from = line == -step || line != step && known[zero + line - 1] < known[zero + line + 1] ? line + 1 : line - 1;
                    int fromX = step == 0 ? 0 : known[zero + from], fromY = step == 0 ? 0 : fromX - from;
                    while (x > fromX && y > fromY)
                        match[aLow + --x] = bLow + --y;
                    (x, y) = (fromX, fromY);
                }

                return;
            }
        }
    }
}
