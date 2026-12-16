using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using PigPigMe.Core;

namespace PigPigMe.Desktop;

internal static class TranslationMathDocument
{
    private static readonly Lazy<string> Styles = new(() => Regex.Replace(
        Resource("katex.min.css"), @"src:url\(fonts/(KaTeX_[\w-]+\.woff2)\)[^}]+", match =>
        {
            using var font = Open(match.Groups[1].Value);
            using var bytes = new MemoryStream();
            font.CopyTo(bytes);
            return "src:url(data:font/woff2;base64," + Convert.ToBase64String(bytes.ToArray()) + ") format('woff2')";
        }));
    private static readonly Lazy<string> Script = new(() => Resource("katex.min.js"));

    private static Stream Open(string file) =>
        typeof(TranslationMathDocument).Assembly.GetManifestResourceStream("KaTeX/" + file)
        ?? throw new FileNotFoundException(file);

    private static string Resource(string file)
    {
        using var reader = new StreamReader(Open(file));
        return reader.ReadToEnd();
    }

    public static string Build(IReadOnlyList<ReadingSpan> spans)
    {
        // All translation content is text, including TeX. No remote resources or user HTML.
        var nonce = Guid.NewGuid().ToString("N");
        var html = new StringBuilder($$"""
            <!doctype html><html><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'nonce-{{nonce}}'; style-src 'unsafe-inline'; font-src data:; base-uri 'none'; form-action 'none'">
            <style>
            {{Styles.Value}}
            :root { color-scheme:dark; background:#151a20; color:#edf2f7; font:17.33px/1.75 'Inter','PingFang SC',sans-serif }
            body { margin:0; white-space:pre-wrap; overflow-wrap:anywhere }
            code { font:16px/1.6 Menlo,monospace; background:#1d242d }
            .quote { color:#adbac8 }
            .title { font-size:24px; font-weight:bold }
            .heading { font-size:20px; font-weight:bold }
            .formula { white-space:normal; overflow-wrap:normal; font-style:normal; font-weight:normal }
            .formula .katex { font-size:1.12em }
            .display { display:block; overflow-x:auto; padding:4px 0 }
            .display .katex-display { margin:.35em auto; width:max-content; min-width:100% }
            .display + br { display:none }
            .katex-error { white-space:pre-wrap; overflow-wrap:anywhere }
            </style></head><body>
            """);
        foreach (var span in spans)
        {
            var style = span.Style;
            if (style is ReadingStyle.LineBreak or ReadingStyle.ParagraphBreak) { html.Append("<br>"); continue; }
            var text = WebUtility.HtmlEncode(span.Text);
            if (style.HasFlag(ReadingStyle.Math))
            {
                var classes = style.HasFlag(ReadingStyle.DisplayMath) ? "formula display" : "formula";
                html.Append("<span class=\"").Append(classes).Append("\">").Append(text).Append("</span>");
                continue;
            }
            if (style.HasFlag(ReadingStyle.Code)) text = $"<code>{text}</code>";
            if (style.HasFlag(ReadingStyle.Bold)) text = $"<b>{text}</b>";
            if (style.HasFlag(ReadingStyle.Italic)) text = $"<i>{text}</i>";
            if (style.HasFlag(ReadingStyle.Quote)) text = $"<span class=\"quote\">{text}</span>";
            if (span.HeadingLevel > 0)
                text = $"<span class=\"{(span.HeadingLevel == 1 ? "title" : "heading")}\">{text}</span>";
            html.Append(text);
        }
        return html.Append($$"""
            <script nonce="{{nonce}}">{{Script.Value}}
            </script><script nonce="{{nonce}}">
            for (const node of document.querySelectorAll('.formula')) {
                const tex = node.textContent;
                try {
                    katex.render(tex, node, {
                        displayMode: node.classList.contains('display'),
                        trust: false, throwOnError: false, errorColor: '#ffca98',
                        maxExpand: 1000, maxSize: 20, strict: 'ignore'
                    });
                } catch { node.textContent = tex; }
            }
            </script></body></html>
            """).ToString();
    }
}
