using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>
/// Underline, strikethrough, text size and web links in an article's text. The pages show them (marks.ts). Here they only have to come out,
/// where an article is quoted in plain words. None of them uses braces, so they can't get in the way of removing DM-only notes.
/// </summary>
public static partial class Marks
{
    /// <summary>Takes out the sizes, whose letters would count as part of the text.</summary>
    public static string Unsized(string text) => SizePattern().Replace(text, "$1");

    /// <summary>Only the words.</summary>
    public static string Plain(string text) => LinePattern().Replace(WebLinkPattern().Replace(Unsized(text), "$1"), "$2");

    /// <summary>Takes out markings whose other end isn't in this piece of text.</summary>
    public static string Halves(string text) => HalfPattern().Replace(text, "");

    [GeneratedRegex(@"==(?:S|L|XL): |(?<=\S)==|(?<!\w)\+\+(?=\S)|(?<=\S)\+\+(?!\w)|~~")] private static partial Regex HalfPattern();
    [GeneratedRegex(@"==(?:S|L|XL): (.*?)==", RegexOptions.Singleline)] private static partial Regex SizePattern();
    [GeneratedRegex(@"(?<!!)\[([^\]\n]*)\]\([^)\s]*\)")] private static partial Regex WebLinkPattern();
    [GeneratedRegex(@"(\+\+|~~)(?=\S)(.+?)(?<=\S)\1")] private static partial Regex LinePattern();
}
