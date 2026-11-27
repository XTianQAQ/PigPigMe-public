using PigPigMe.Core;

internal static class ReadabilityChecks
{
    public static void Run(Action<bool, string> check)
    {
        var example = ReadableTranslation.Render(@"整数 \(t\)（\(1 \le t \le 10^4\)）。");
        check(!example.HasUnrenderedMath && example.Text == "整数 t（1 ≤ t ≤ 104）。" && example.Rtf.Contains(@"\super"),
            "Native reading view formats the user's integer constraint with a real superscript");
        var scripts = ReadableTranslation.Render(@"$a_{i+1} + \sum_{j=1}^{n} x_j$");
        check(!scripts.HasUnrenderedMath && scripts.Text.Contains("∑") && scripts.Rtf.Contains(@"\sub") && scripts.Rtf.Contains(@"\super"),
            "Multi-character subscripts and sum bounds retain their content");
        var fractions = ReadableTranslation.Render(@"\[\frac{a+b}{\sqrt{n}} \le \left\lceil n/2 \right\rceil\]");
        check(!fractions.HasUnrenderedMath && fractions.Text.Contains("(a+b) / (√(n)) ≤ ⌈ n/2 ⌉"),
            "Fractions retain grouping and roots and ceiling symbols remain readable");
        var code = "```cpp\nstd::string s = \"\\(t\\)\"; // \\le\n```\n`\\(x\\)`";
        var codeView = ReadableTranslation.Render(code);
        check(codeView.Text.Contains(@"\(t\)") && codeView.Text.Contains(@"\le") && codeView.Text.Contains(@"\(x\)") && !codeView.HasUnrenderedMath,
            "Fenced and inline code are never parsed as formulas");
        var complex = @"\(\begin{matrix}a&b\\c&d\end{matrix}\)";
        var unknown = ReadableTranslation.Render(complex);
        check(unknown.HasUnrenderedMath && unknown.Text == complex,
            "Unsupported complex formulas stay intact instead of silently losing commands");
        var invalid = ReadableTranslation.Render(@"\(x^{4\) and $unclosed");
        check(invalid.Text == @"\(x^{4\) and $unclosed", "Incomplete formula groups and delimiters preserve source text");
        var money = ReadableTranslation.Render("It costs $5 and $10.");
        check(money.Text == "It costs $5 and $10.", "Currency is not mistaken for an inline formula");
        var markdown = ReadableTranslation.Render("## 输入格式\n**测试用例** `a_i`\n- 一个整数\n");
        check(markdown.Text.Contains("输入格式\n测试用例 a_i\n•  一个整数") && markdown.Rtf.Contains(@"\b"),
            "Headings, emphasis, code and list markers receive native formatting");
        var problem = ReadableTranslation.Render("""
            B1. 紫和边界石（简单版本）\

            输入
            - 测试用例数 \(1 \le t \le 100\)，第 \(s_i\) 项和 \(10^4\)。
            \- 暂存 `x_i`。
            """, includeSpans: true);
        check(problem.Spans.Any(span => span.HeadingLevel == 1 && span.Text == "B1. 紫和边界石（简单版本）")
            && problem.Spans.Any(span => span.HeadingLevel == 2 && span.Text == "输入")
            && problem.Text.Contains("•  暂存 x_i"),
            "Contest headings, Markdown line breaks and escaped list markers receive reading styles");
        check(!problem.HasUnrenderedMath && problem.Text.Contains("1 ≤ t ≤ 100")
            && problem.Spans.Any(span => span.Text == "t" && span.Style == (ReadingStyle.Math | ReadingStyle.Italic))
            && problem.Spans.Any(span => span.Text == "i" && span.Style.HasFlag(ReadingStyle.Subscript))
            && problem.Spans.Any(span => span.Text == "4" && span.Style.HasFlag(ReadingStyle.Superscript)),
            "Reading spans preserve mathematical inequality, italics and baseline changes");
        var escapedMath = ReadableTranslation.Render(@"\\(1 \\le t \\le 100\\)", includeSpans: true);
        check(escapedMath.Text == "1 ≤ t ≤ 100" && escapedMath.Spans.All(span => !span.Text.Contains('\\')),
            "Markdown-escaped LaTeX delimiters produce the same reading view");
        var untrusted = ReadableTranslation.Render(@"{\rtf1\object data} 😀");
        check(untrusted.Rtf.Contains(@"\{\\rtf1\\object data\}") && untrusted.Text.Contains("😀"),
            "Source RTF commands are escaped and Unicode surrogate pairs are retained");
    }
}
