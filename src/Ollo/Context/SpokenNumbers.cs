using System.Globalization;
using System.Text;

namespace Ollo.Context;

/// <summary>Numbers as speech recognition may spell them: "two thirty eight" (238), "two hundred and four", "twelve oh one".</summary>
public static class SpokenNumbers
{
    private static readonly Dictionary<string, int> Ones = new(StringComparer.Ordinal)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16,
        ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new(StringComparer.Ordinal)
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    /// <summary>The number spelled from <paramref name="at"/> on and how many words it took; null when none starts there.</summary>
    public static (int Value, int Words)? Read(IReadOnlyList<string> words, int at)
    {
        var digits = new StringBuilder();
        var i = at;
        while (i < words.Count && digits.Length < 7)
        {
            var w = words[i];
            if (Ones.TryGetValue(w, out var one))
            {
                i++;
                if (one < 10 && i < words.Count && words[i] is "hundred")
                {
                    i++;
                    if (i < words.Count && words[i] is "and")
                        i++;
                    var (rest, used) = UpToNinetyNine(words, i);
                    i += used;
                    digits.Append((one * 100 + rest).ToString(CultureInfo.InvariantCulture));
                }
                else
                    digits.Append(one.ToString(CultureInfo.InvariantCulture));
            }
            else if (Tens.ContainsKey(w))
            {
                var (value, used) = UpToNinetyNine(words, i);
                i += used;
                digits.Append(value.ToString(CultureInfo.InvariantCulture));
            }
            else if (w is "oh" or "zero" && digits.Length > 0)
            {
                digits.Append('0');
                i++;
            }
            else
                break;
        }
        return digits.Length > 0 && int.TryParse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? (n, i - at) : null;
    }

    private static (int Value, int Words) UpToNinetyNine(IReadOnlyList<string> words, int at)
    {
        if (at >= words.Count)
            return (0, 0);
        if (Tens.TryGetValue(words[at], out var ten))
            return at + 1 < words.Count && Ones.TryGetValue(words[at + 1], out var one) && one < 10 ? (ten + one, 2) : (ten, 1);
        return Ones.TryGetValue(words[at], out var small) ? (small, 1) : (0, 0);
    }
}
