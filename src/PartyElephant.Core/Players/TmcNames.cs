using System.Globalization;
using System.Text;

namespace PartyElephant.Core;

/// <summary>
/// TMC mode (docs/TMC_LAPTOP_MODE.md): a signed-in player's name is their AD display name, never typed. It still has to fit the name width
/// budget of <see cref="NameRules"/> (labels over karts, the roster), so a wide name is shortened for display: the Chinese part of a mixed
/// name ("王小明 Ming Wang" → "王小明"), else "Given F." or the given name, else cut to the budget. Two people with the same short name are told
/// apart by the last digits of the employee ID.
/// </summary>
public static class TmcNames
{
    public const string KeyPrefix = "tmc:";

    /// <summary>The playerKey of a TMC player: "tmc:" + employee ID.</summary>
    public static string PlayerKey(string employeeId) => KeyPrefix + employeeId;

    /// <summary>The employee ID of a "tmc:" playerKey, or null.</summary>
    public static string? EmployeeIdOf(string? playerKey) =>
        playerKey is { Length: > 4 } k && k.StartsWith(KeyPrefix, StringComparison.Ordinal) ? k[KeyPrefix.Length..] : null;

    /// <summary>The display name that fits the budget (empty when the name has nothing usable).</summary>
    public static string Fit(string? displayName)
    {
        var s = NameRules.Clean(displayName);
        if (s.Length == 0 || NameRules.FitsBudget(s)) return s;
        // a mixed name: its Chinese (wide) run alone
        var wide = WideRun(s);
        if (wide.Length > 0 && NameRules.FitsBudget(wide)) return wide;
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Any(c => NameRules.IsWide(c))).ToArray();
        if (words.Length >= 2)
        {
            var initial = words[0] + " " + new StringInfo(words[^1]).SubstringByTextElements(0, 1) + ".";
            if (NameRules.FitsBudget(initial)) return initial;
        }
        if (words.Length >= 1 && NameRules.FitsBudget(words[0])) return words[0];
        return TrimToBudget(wide.Length > 0 ? wide : s);
    }

    /// <summary><paramref name="name"/> with a suffix (" 16"), the name part cut so the whole fits the budget.</summary>
    public static string WithSuffix(string name, string suffix)
    {
        var tail = " " + suffix;
        var head = NameRules.Clean(name);
        while (head.Length > 0 && !NameRules.FitsBudget(head + tail))
        {
            var info = new StringInfo(head);
            head = info.LengthInTextElements <= 1 ? "" : info.SubstringByTextElements(0, info.LengthInTextElements - 1).TrimEnd();
        }
        return head.Length == 0 ? TrimToBudget(suffix) : head + tail;
    }

    /// <summary>The longest leading part of the name that fits the budget.</summary>
    public static string TrimToBudget(string name)
    {
        var s = NameRules.Clean(name);
        var sb = new StringBuilder();
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext())
        {
            var next = sb.ToString() + (string)e.Current;
            if (!NameRules.FitsBudget(next)) break;
            sb.Append((string)e.Current);
        }
        return sb.ToString().TrimEnd();
    }

    private static string WideRun(string s)
    {
        var sb = new StringBuilder();
        foreach (var r in s.EnumerateRunes())
        {
            if (NameRules.IsWide(r.Value)) sb.Append(r.ToString());
            else if (sb.Length > 0) break;
        }
        return sb.ToString();
    }
}
