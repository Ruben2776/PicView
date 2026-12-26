namespace PicView.Core.FileSorting;

/// <summary>
/// Natural (alphanumeric) string comparison that sorts runs of digits by their
/// numeric value instead of by character code. This makes file names such as
/// "img2", "img10" or "968", "969", "9681" sort the way a human expects,
/// matching the behavior Windows already gets from StrCmpLogicalW.
/// </summary>
public static class NaturalStringComparer
{
    public static int Compare(string? a, string? b)
    {
        if (ReferenceEquals(a, b))
        {
            return 0;
        }

        if (a is null)
        {
            return b is null ? 0 : -1;
        }

        if (b is null)
        {
            return 1;
        }

        var i = 0;
        var j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                var startA = i;
                while (i < a.Length && char.IsDigit(a[i]))
                {
                    i++;
                }

                var startB = j;
                while (j < b.Length && char.IsDigit(b[j]))
                {
                    j++;
                }

                // Strip leading zeros, then compare by digit count first
                // (fewer digits == smaller), then digit by digit.
                var numA = a.AsSpan(startA, i - startA).TrimStart('0');
                var numB = b.AsSpan(startB, j - startB).TrimStart('0');
                var lengthCompare = numA.Length.CompareTo(numB.Length);
                if (lengthCompare != 0)
                {
                    return lengthCompare;
                }

                for (var k = 0; k < numA.Length; k++)
                {
                    if (numA[k] != numB[k])
                    {
                        return numA[k] < numB[k] ? -1 : 1;
                    }
                }

                // Numeric parts are equal; continue with the remaining text.
            }
            else
            {
                var ca = a[i];
                var cb = b[j];

                // Case-insensitive comparison first, matching StrCmpLogicalW.
                var caseCompare = char.ToLowerInvariant(ca).CompareTo(char.ToLowerInvariant(cb));
                if (caseCompare != 0)
                {
                    return caseCompare;
                }

                i++;
                j++;
            }
        }

        if (i < a.Length)
        {
            return 1;
        }

        if (j < b.Length)
        {
            return -1;
        }

        var finalLengthCompare = a.Length.CompareTo(b.Length);
        return finalLengthCompare != 0 ? finalLengthCompare : string.CompareOrdinal(a, b);
    }
}
