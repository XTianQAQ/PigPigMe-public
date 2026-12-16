using System.Text;
using System.Text.RegularExpressions;

namespace PigPigMe.Core;

[Flags]
public enum ReadingStyle
{
    None = 0, Bold = 1, Italic = 2, Code = 4, Math = 8, Quote = 16,
    Superscript = 32, Subscript = 64, LineBreak = 128, ParagraphBreak = 256, DisplayMath = 512
}

public readonly record struct ReadingSpan(string Text, ReadingStyle Style, int HeadingLevel = 0);

public sealed record ReadableTranslation(string Rtf, string Text, bool HasUnrenderedMath)
{
    public IReadOnlyList<ReadingSpan> Spans { get; init; } = [];

    // Native RichEdit formatting: no browser, network assets or document editor are needed.
    public static ReadableTranslation Render(string markdown) => Render(markdown, includeSpans: false);

    public static ReadableTranslation Render(string markdown, bool includeSpans) =>
        Render(markdown, includeSpans, preserveTex: false);

    // Leave each complete expression intact for a full math typesetter, including its row separators.
    public static IReadOnlyList<ReadingSpan> ParseForTypesetting(string markdown) =>
        Render(markdown, includeSpans: true, preserveTex: true).Spans;

    private static ReadableTranslation Render(string markdown, bool includeSpans, bool preserveTex)
    {
        var writer = new Writer(includeSpans);
        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        char fence = '\0'; int fenceLength = 0;
        bool fallback = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i]; var trim = line.TrimStart();
            var fenceMatch = Regex.Match(line, @"^ {0,3}(`{3,}|~{3,})(.*)$");
            if (fence != '\0')
            {
                if (fenceMatch.Success && fenceMatch.Groups[1].Value[0] == fence &&
                    fenceMatch.Groups[1].Length >= fenceLength && string.IsNullOrWhiteSpace(fenceMatch.Groups[2].Value)) { fence = '\0'; continue; }
                writer.Group($@"\pard\li180\ri180\sa60\f1\fs{ReadingAppearance.CodeHalfPoints}\cf1\highlight3 ", () => writer.Write(line), ReadingStyle.Code); writer.Paragraph(); continue;
            }
            if (fenceMatch.Success) { fence = fenceMatch.Groups[1].Value[0]; fenceLength = fenceMatch.Groups[1].Length; continue; }
            if (line.StartsWith("    ", StringComparison.Ordinal) || line.StartsWith('\t'))
            {
                writer.Group($@"\pard\li180\sa60\f1\fs{ReadingAppearance.CodeHalfPoints}\cf1\highlight3 ", () => writer.Write(line.StartsWith('\t') ? line[1..] : line[4..]), ReadingStyle.Code);
                writer.Paragraph(); continue;
            }
            if (preserveTex) line = JoinMathLines(lines, ref i);
            else if (trim.StartsWith(@"\[", StringComparison.Ordinal) || trim.StartsWith("$$", StringComparison.Ordinal))
            {
                var end = trim.StartsWith("$$", StringComparison.Ordinal) ? "$$" : @"\]";
                while (line.IndexOf(end, line.IndexOf(trim, StringComparison.Ordinal) + 2, StringComparison.Ordinal) < 0 && i + 1 < lines.Length)
                    line += "\n" + lines[++i];
            }
            var last = line.Length - 1;
            while (last >= 0 && line[last] == '\\') last--;
            if ((line.Length - 1 - last) % 2 != 0) line = line[..^1];
            trim = line.TrimStart();
            var heading = Regex.Match(line, @"^ {0,3}(#{1,6})\s+(.+)$");
            var bullet = Regex.Match(line, @"^\s*(?:\\?-|[+*])\s+(.+)$");
            var quote = trim.StartsWith("> ", StringComparison.Ordinal);
            var content = heading.Success ? heading.Groups[2].Value : bullet.Success ? bullet.Groups[1].Value : quote ? trim[2..] : line;
            var style = heading.Success ? $@"\pard\sb180\sa140\b\cf4\fs{Math.Max(28, 38 - heading.Groups[1].Length * 2)} " :
                quote ? $@"\pard\li180\sa140\cf2\fs{ReadingAppearance.BodyHalfPoints} " :
                    $@"\pard\sa140\sl330\slmult1\cf1\fs{ReadingAppearance.BodyHalfPoints} ";
            var headingLevel = heading.Success ? heading.Groups[1].Length : trim.TrimEnd() switch
            {
                "输入" or "输入格式" or "输出" or "输出格式" or "样例" or "示例" or "说明" => 2,
                _ when i == 0 && Regex.IsMatch(trim, @"^[A-Z][0-9]*\.\s+\S") => 1,
                _ => 0
            };
            writer.Group(style, () =>
            {
                if (bullet.Success) writer.Write("•  ");
                Inline(content, writer, ref fallback, 0, preserveTex);
            }, quote ? ReadingStyle.Quote : ReadingStyle.None, headingLevel);
            writer.Paragraph();
        }
        return new(writer.Document(), writer.Text.ToString().TrimEnd('\n'), fallback) { Spans = writer.GetSpans() };
    }

    private static readonly Regex BlockStart = new(
        @"\${2,3}|\\{1,2}[\[(]|\\begin\{([a-zA-Z]+\*?)\}", RegexOptions.CultureInvariant);

    private static string JoinMathLines(string[] lines, ref int index)
    {
        // Only consume following lines when a matching delimiter exists before the next code fence.
        var line = lines[index];
        for (int start = 0; start < line.Length;)
        {
            var block = BlockStart.Match(line, start);
            if (!block.Success) break;
            var tick = line.IndexOf('`', start);
            if (tick >= 0 && tick < block.Index)
            {
                var endCode = line.IndexOf('`', tick + 1);
                if (endCode < 0) break;
                start = endCode + 1;
                continue;
            }
            var close = block.Value switch
            {
                "$$" or "$$$" => block.Value,
                @"\[" => @"\]",
                @"\\[" => @"\\]",
                @"\(" => @"\)",
                @"\\(" => @"\\)",
                _ => @"\end{" + block.Groups[1].Value + "}"
            };
            var end = FindClosing(line, close, block.Index + block.Length);
            if (end >= 0) { start = end + close.Length; continue; }
            for (var j = index + 1; j < lines.Length; j++)
            {
                if (Regex.IsMatch(lines[j], @"^ {0,3}(`{3,}|~{3,})")) break;
                if (FindClosing(lines[j], close, 0) < 0) continue;
                line = string.Join("\n", lines, index, j - index + 1);
                index = j;
                break;
            }
            break;
        }
        return line;
    }

    private static void Inline(string text, Writer writer, ref bool fallback, int depth, bool preserveTex)
    {
        if (depth > 16) { writer.Write(text); return; }
        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '`')
            {
                var count = 1; while (i + count < text.Length && text[i + count] == '`') count++;
                var marker = new string('`', count); var end = text.IndexOf(marker, i + count, StringComparison.Ordinal);
                if (end >= 0)
                {
                    var code = text[(i + count)..end]; writer.Group($@"\f1\fs{ReadingAppearance.CodeHalfPoints}\highlight3 ", () => writer.Write(code), ReadingStyle.Code);
                    i = end + count; continue;
                }
                writer.Write(marker); i += count; continue;
            }
            string? close = null; var opening = 0; var display = false;
            var environment = preserveTex && text.AsSpan(i).StartsWith(@"\begin{");
            var escapedMath = text.AsSpan(i).StartsWith(@"\\(") || text.AsSpan(i).StartsWith(@"\\[");
            if (environment && BlockStart.Match(text, i) is { Success: true } match && match.Index == i)
            {
                close = @"\end{" + match.Groups[1].Value + "}";
                opening = match.Length;
                display = true;
            }
            else if (escapedMath)
            {
                display = text[i + 2] == '[';
                close = display ? @"\\]" : @"\\)";
                opening = 3;
            }
            else if (text.AsSpan(i).StartsWith(@"\(")) { close = @"\)"; opening = 2; }
            else if (text.AsSpan(i).StartsWith(@"\[")) { close = @"\]"; opening = 2; display = true; }
            else if (preserveTex && text.AsSpan(i).StartsWith("$$$")) { close = "$$$"; opening = 3; display = true; }
            else if (text[i] == '$') { display = i + 1 < text.Length && text[i + 1] == '$'; close = display ? "$$" : "$"; opening = close.Length; }
            if (close != null)
            {
                var end = FindClosing(text, close, i + opening);
                var padded = preserveTex && opening == 1 && end > i + 2 &&
                    char.IsWhiteSpace(text[i + 1]) && char.IsWhiteSpace(text[end - 1]);
                if (opening == 1 && !padded && (i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1]) ||
                    (end >= 0 && (char.IsWhiteSpace(text[end - 1]) || end + 1 < text.Length && char.IsDigit(text[end + 1]))))) end = -1;
                if (end > i + opening)
                {
                    var formula = text.Substring(i + opening, end - i - opening);
                    if (escapedMath) formula = formula.Replace(@"\\", @"\", StringComparison.Ordinal);
                    if (preserveTex)
                    {
                        if (environment) formula = text[i..(end + close.Length)];
                        writer.Write(formula, style: display ? ReadingStyle.Math | ReadingStyle.DisplayMath : ReadingStyle.Math);
                        i = end + close.Length;
                        continue;
                    }
                    var math = writer.CreateBuffer(); var parser = new MathParser(formula, math); parser.Parse();
                    if (parser.Supported)
                    {
                        if (display) writer.Line();
                        writer.Group($@"\f2\fs{ReadingAppearance.MathHalfPoints + (display ? 2 : 0)} ", () => writer.Append(math), ReadingStyle.Math);
                        if (display) writer.Line();
                    }
                    else { writer.Write(text[i..(end + close.Length)]); fallback = true; }
                    i = end + close.Length; continue;
                }
            }
            var strong = text.AsSpan(i).StartsWith("**") || text.AsSpan(i).StartsWith("__");
            if (strong || text[i] == '*')
            {
                var marker = strong ? text.Substring(i, 2) : "*";
                var end = text.IndexOf(marker, i + marker.Length, StringComparison.Ordinal);
                if (end > i + marker.Length)
                {
                    var inner = writer.CreateBuffer(); Inline(text[(i + marker.Length)..end], inner, ref fallback, depth + 1, preserveTex);
                    writer.Group(strong ? @"\b " : @"\i ", () => writer.Append(inner), strong ? ReadingStyle.Bold : ReadingStyle.Italic); i = end + marker.Length; continue;
                }
            }
            if (text[i] == '\\' && i + 1 < text.Length && @"\`*{}[]()#+-!$_>".Contains(text[i + 1]))
            { writer.Write(text[i + 1].ToString()); i += 2; continue; }
            if (text[i] == '\n') writer.Line(); else writer.Write(text[i].ToString());
            i++;
        }
    }

    private static int FindClosing(string text, string marker, int start)
    {
        for (var i = start; i <= text.Length - marker.Length; i++)
        {
            if (text[i] == '\\' && marker[0] != '\\') { i++; continue; }
            if (text.AsSpan(i).StartsWith(marker)) return i;
        }
        return -1;
    }

    private sealed class MathParser(string source, Writer writer)
    {
        private int position;
        private bool italicVariables = true;
        public bool Supported { get; private set; } = true;
        private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
        {
            ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥", ["geq"] = "≥", ["ne"] = "≠", ["neq"] = "≠",
            ["lt"] = "<", ["gt"] = ">", ["approx"] = "≈", ["equiv"] = "≡", ["sim"] = "∼", ["simeq"] = "≃",
            ["times"] = "×", ["cdot"] = "·", ["div"] = "÷", ["pm"] = "±", ["mp"] = "∓", ["infty"] = "∞",
            ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["iint"] = "∬", ["oint"] = "∮",
            ["in"] = "∈", ["notin"] = "∉", ["subset"] = "⊂", ["subseteq"] = "⊆", ["supset"] = "⊃", ["supseteq"] = "⊇",
            ["cup"] = "∪", ["cap"] = "∩", ["setminus"] = "∖", ["emptyset"] = "∅", ["varnothing"] = "∅",
            ["forall"] = "∀", ["exists"] = "∃", ["neg"] = "¬", ["land"] = "∧", ["lor"] = "∨",
            ["oplus"] = "⊕", ["bigoplus"] = "⨁", ["wedge"] = "∧", ["vee"] = "∨",
            ["to"] = "→", ["rightarrow"] = "→", ["leftarrow"] = "←", ["leftrightarrow"] = "↔",
            ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐", ["Leftrightarrow"] = "⇔", ["implies"] = "⇒", ["iff"] = "⇔", ["mapsto"] = "↦",
            ["ldots"] = "…", ["dots"] = "…", ["cdots"] = "⋯", ["vdots"] = "⋮", ["ddots"] = "⋱",
            ["lceil"] = "⌈", ["rceil"] = "⌉", ["lfloor"] = "⌊", ["rfloor"] = "⌋", ["langle"] = "⟨", ["rangle"] = "⟩",
            ["mid"] = "∣", ["vert"] = "|", ["lvert"] = "|", ["rvert"] = "|", ["Vert"] = "‖", ["lVert"] = "‖", ["rVert"] = "‖",
            ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ϵ", ["varepsilon"] = "ε",
            ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ", ["vartheta"] = "ϑ", ["iota"] = "ι", ["kappa"] = "κ",
            ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ", ["pi"] = "π", ["rho"] = "ρ",
            ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ", ["phi"] = "ϕ", ["varphi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
            ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Xi"] = "Ξ", ["Pi"] = "Π", ["Sigma"] = "Σ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
            ["log"] = "log", ["ln"] = "ln", ["lg"] = "lg", ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan",
            ["min"] = "min", ["max"] = "max", ["gcd"] = "gcd", ["lcm"] = "lcm", ["lim"] = "lim", ["bmod"] = " mod ", ["mod"] = " mod ",
            ["quad"] = "  ", ["qquad"] = "    ", ["enspace"] = " ", ["space"] = " ",
            [","] = " ", [";"] = " ", [":"] = " ", ["!"] = "", [" "] = " ", ["{"] = "{", ["}"] = "}", ["_"] = "_", ["%"] = "%", ["$"] = "$", ["#"] = "#", ["&"] = "&", ["|"] = "‖"
        };

        public void Parse() { Sequence(writer, 0, false); }
        private void Sequence(Writer target, int depth, bool grouped)
        {
            if (depth > 32) { Supported = false; return; }
            while (position < source.Length && Supported)
            {
                if (source[position] == '}') { if (!grouped) Supported = false; else position++; return; }
                Atom(target, depth);
            }
            if (grouped) Supported = false;
        }

        private void Atom(Writer target, int depth)
        {
            if (depth > 32 || position >= source.Length) { Supported = false; return; }
            var c = source[position++];
            if (c == '{') { Sequence(target, depth + 1, true); return; }
            if (c is '^' or '_')
            {
                var argument = Argument(depth + 1);
                target.Group($@"{(c == '^' ? "\\super" : "\\sub")}\fs{ReadingAppearance.ScriptHalfPoints} ", () => target.Append(argument),
                    c == '^' ? ReadingStyle.Superscript : ReadingStyle.Subscript); return;
            }
            if (c != '\\')
            {
                if (italicVariables && (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))
                {
                    // Cambria Math provides designed mathematical italics rather than a slanted body font.
                    // Italic h is the Unicode exception at U+210E; U+1D455 is unassigned.
                    var codePoint = c == 'h' ? 0x210E : c >= 'a' ? 0x1D44E + c - 'a' : 0x1D434 + c - 'A';
                    target.Write(c.ToString(), char.ConvertFromUtf32(codePoint), ReadingStyle.Italic);
                }
                else target.Write(char.IsWhiteSpace(c) ? " " : c.ToString());
                return;
            }
            if (position >= source.Length) { Supported = false; return; }
            var start = position;
            if (char.IsLetter(source[position])) while (position < source.Length && char.IsLetter(source[position])) position++;
            else position++;
            var command = source[start..position];
            if (Symbols.TryGetValue(command, out var symbol)) { target.Write(symbol); return; }
            if (command is "left" or "right") { SkipSpace(); if (position < source.Length && source[position] == '.') position++; return; }
            if (command is "big" or "Big" or "bigg" or "Bigg" or "limits" or "nolimits" or "displaystyle" or "textstyle") return;
            if (command is "text" or "textrm" or "textnormal" or "operatorname") { target.Write(TextArgument()); return; }
            if (command is "mathrm" or "mathit" or "mathbf" or "mathsf" or "mathtt")
            {
                var argument = Argument(depth + 1, command == "mathit");
                target.Group(command == "mathbf" ? @"\b " : command == "mathtt" ? @"\f1 " : "", () => target.Append(argument),
                    command == "mathbf" ? ReadingStyle.Bold : command == "mathtt" ? ReadingStyle.Code : ReadingStyle.None); return;
            }
            if (command == "mathbb")
            {
                var argument = Argument(depth + 1, false);
                var letter = argument.Text.ToString();
                var replacement = letter switch { "N" => "ℕ", "Z" => "ℤ", "Q" => "ℚ", "R" => "ℝ", "C" => "ℂ", "P" => "ℙ", _ => null };
                if (replacement == null) Supported = false; else target.Write(replacement); return;
            }
            if (command is "frac" or "dfrac" or "tfrac")
            {
                var top = Argument(depth + 1); var bottom = Argument(depth + 1);
                FractionPart(target, top); target.Write(" / "); FractionPart(target, bottom); return;
            }
            if (command == "sqrt")
            {
                SkipSpace();
                if (position < source.Length && source[position] == '[') { Supported = false; return; }
                var argument = Argument(depth + 1); target.Write("√("); target.Append(argument); target.Write(")"); return;
            }
            if (command == "pmod") { target.Write(" (mod "); target.Append(Argument(depth + 1)); target.Write(")"); return; }
            Supported = false;
        }

        private Writer Argument(int depth, bool? useItalics = null)
        {
            SkipSpace(); var value = writer.CreateBuffer();
            var previous = italicVariables;
            if (useItalics.HasValue) italicVariables = useItalics.Value;
            try { Atom(value, depth); }
            finally { italicVariables = previous; }
            return value;
        }
        private void SkipSpace() { while (position < source.Length && char.IsWhiteSpace(source[position])) position++; }
        private string TextArgument()
        {
            SkipSpace();
            if (position >= source.Length || source[position++] != '{') { Supported = false; return ""; }
            var value = new StringBuilder(); var nesting = 1;
            while (position < source.Length)
            {
                var c = source[position++];
                if (c == '{') nesting++;
                if (c == '}') { nesting--; if (nesting == 0) return value.ToString(); }
                value.Append(c);
            }
            Supported = false; return "";
        }
        private static void FractionPart(Writer target, Writer part)
        {
            var parentheses = part.Text.Length > 1;
            if (parentheses) target.Write("("); target.Append(part); if (parentheses) target.Write(")");
        }
    }

    private sealed class Writer(bool includeSpans)
    {
        private readonly StringBuilder rtf = new();
        private readonly List<ReadingSpan>? spans = includeSpans ? [] : null;
        private readonly StringBuilder? spanText = includeSpans ? new() : null;
        public StringBuilder Text { get; } = new();

        public Writer CreateBuffer() => new(includeSpans);

        public IReadOnlyList<ReadingSpan> GetSpans()
        {
            FlushSpan();
            return spans?.AsReadOnly() ?? (IReadOnlyList<ReadingSpan>)[];
        }

        private void FlushSpan()
        {
            if (spanText is not { Length: > 0 }) return;
            spans!.Add(new(spanText.ToString(), ReadingStyle.None));
            spanText.Clear();
        }
        public void Write(string text, string? displayGlyphs = null, ReadingStyle style = ReadingStyle.None)
        {
            Text.Append(text);
            if (style != ReadingStyle.None && spans != null)
            {
                FlushSpan();
                spans.Add(new(text, style));
            }
            else spanText?.Append(text);
            foreach (var c in displayGlyphs ?? text)
            {
                if (c is '\\' or '{' or '}') rtf.Append('\\').Append(c);
                else if (c == '\t') rtf.Append(@"\tab ");
                else if (c < 32) rtf.Append(' ');
                else if (c <= 126) rtf.Append(c);
                else rtf.Append(@"\u").Append((short)c).Append('?');
            }
        }
        public void Group(string controls, Action content, ReadingStyle style = ReadingStyle.None, int headingLevel = 0)
        {
            var styled = spans != null && (style != ReadingStyle.None || headingLevel > 0);
            if (styled) FlushSpan();
            var start = spans?.Count ?? 0;
            rtf.Append('{').Append(controls);
            content();
            rtf.Append('}');
            if (!styled) return;

            FlushSpan();
            for (var i = start; i < spans!.Count; i++)
            {
                var span = spans[i];
                if (span.Style is ReadingStyle.LineBreak or ReadingStyle.ParagraphBreak) continue;
                spans[i] = span with { Style = span.Style | style, HeadingLevel = Math.Max(span.HeadingLevel, headingLevel) };
            }
        }

        public void Append(Writer other)
        {
            rtf.Append(other.rtf);
            Text.Append(other.Text);
            if (spans == null) return;
            FlushSpan();
            spans.AddRange(other.GetSpans());
        }

        public void Paragraph() => Break(@"\par ", ReadingStyle.ParagraphBreak);
        public void Line() => Break(@"\line ", ReadingStyle.LineBreak);

        private void Break(string control, ReadingStyle style)
        {
            rtf.Append(control);
            Text.Append('\n');
            FlushSpan();
            spans?.Add(new("", style));
        }
        private static string Color(int rgb) => $@"\red{(rgb >> 16) & 255}\green{(rgb >> 8) & 255}\blue{rgb & 255};";
        public string Document() => @"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Microsoft YaHei UI;}{\f1 Consolas;}{\f2 Cambria Math;}}{\colortbl;" +
            Color(ReadingAppearance.Text) + Color(ReadingAppearance.MutedText) + Color(ReadingAppearance.Surface) + Color(ReadingAppearance.Heading) +
            $@"}}\viewkind4\cf1\f0\fs{ReadingAppearance.BodyHalfPoints} " + rtf + "}";
    }
}
