using System.Globalization;
using System.Text;

namespace YoursRemotely.Core;

/// <summary>A text transformation for the local practice field. No hooks, input history or outbound data.</summary>
public static class KeyboardMess
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyz";
    private const string Marks = "ąćęłńóśźż";
    private const string Digits = "0123456789";

    public static string Transform(string text)
    {
        var result = new StringBuilder(text.Length);
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var first = Rune.GetRuneAt(element, 0);
            if (Rune.IsDigit(first) && element.Length == first.Utf16SequenceLength)
                result.Append(Pick(Digits, first));
            else if (Rune.IsLetter(first))
            {
                var lower = Rune.ToLowerInvariant(first);
                var accented = Marks.Contains(lower.ToString(), StringComparison.Ordinal)
                    || element.Normalize(NormalizationForm.FormD).EnumerateRunes().Any(r =>
                        Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark);
                var next = Pick(accented ? Marks : Letters, lower);
                result.Append(Rune.IsUpper(first) ? char.ToUpperInvariant(next) : next);
            }
            else result.Append(element);
        }
        return result.ToString();
    }

    private static char Pick(string alphabet, Rune original)
    {
        var index = alphabet.IndexOf(original.ToString(), StringComparison.Ordinal);
        if (index < 0) return alphabet[Random.Shared.Next(alphabet.Length)];
        var next = Random.Shared.Next(alphabet.Length - 1);
        return alphabet[next < index ? next : next + 1];
    }
}
