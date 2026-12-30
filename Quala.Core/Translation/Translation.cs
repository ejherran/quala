// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.RegularExpressions;

namespace Quala.Core;

public static class Translation
{
    // Keep the editable source intact. Only reflow probable soft wraps for inference.
    public static string[] Phrases(string source)
    {
        var result = new List<string>();
        using var reader = new StringReader(source);
        string previous = "";
        while (reader.ReadLine() is { } row)
        {
            string line = row.Trim();
            if (line.Length > 0)
            {
                if (previous.Length == 0 || !Continues(previous, line)) result.Add(line);
                else if (previous[^1] == '\u00ad') result[^1] = result[^1][..^1] + line;
                else if (previous[^1] == '-') result[^1] += line;
                else result[^1] += " " + line;
            }
            previous = line;
        }
        return result.ToArray();
    }

    static bool Continues(string previous, string next)
    {
        // New labels, list items, dialogue turns and tabular rows have their own layout.
        if (previous.Contains('\t') || next.Contains('\t') || next[0] == '[' ||
            Regex.IsMatch(next, @"^(?:[-*•‣–—]|\(?(?:\d+|[a-zA-Z])[.)])\s")) return false;
        char last = previous[^1];
        if (last is '-' or '\u00ad')
            return previous.Length > 1 && char.IsLetter(previous[^2]) && char.IsLower(next[0]);
        if (last is ',' or ';') return char.IsLetterOrDigit(next[0]);
        if (!char.IsLetterOrDigit(last) || !previous.Contains(' ')) return false;
        // A line in title case or capitals is more likely a heading than prose.
        if (!Regex.IsMatch(previous, @"(?:^|\s)[a-z]") ||
            Regex.IsMatch(previous, @"^[A-Z]\w*(?: (?:of|and|the|in|for|to|or|[A-Z]\w*))* [A-Z]\w*$")) return false;
        return char.IsLower(next[0]) || Regex.IsMatch(next, @"^I(?:\s|['’])") ||
            Regex.IsMatch(previous, @"\b(?:to|of|for|from|at|by|with|and|or|in|on|the|a|an)$");
    }
}
