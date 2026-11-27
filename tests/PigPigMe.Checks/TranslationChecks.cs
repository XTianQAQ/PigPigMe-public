using System.Net;
using System.Text;
using System.Text.Json;
using PigPigMe.Core;

internal static class TranslationChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        string? body = null;
        var stream = "data: {\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"PRIVATE_REASONING\"},\"finish_reason\":null}]}\n\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"你好\"},\"finish_reason\":null}]}\n\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"，世界\"},\"finish_reason\":\"stop\"}],\"usage\":{\"total_tokens\":42}}\n\n" +
            "data: [DONE]\n\n";
        bool auth = false;
        using (var service = new DeepSeekTranslationService(new Handler(async (request, ct) =>
        {
            auth = request.Headers.Authorization?.ToString() == "Bearer fake-test-key" && request.RequestUri?.AbsoluteUri == "https://api.deepseek.com/chat/completions";
            body = await request.Content!.ReadAsStringAsync(ct);
            return Events(stream);
        })))
        {
            var parts = new StringBuilder();
            var result = await service.TranslateAsync(new("Hello, world"), new(), "fake-test-key", new ProgressSink(x => parts.Append(x)), default);
            check(result.Text == "你好，世界" && parts.ToString() == result.Text && result.TotalTokens == 42, "Streaming preserves Unicode and token usage, ignoring reasoning fields");
            check(auth, "Requests use the official endpoint and request-scoped bearer authentication");
            using var json = JsonDocument.Parse(body!);
            check(json.RootElement.GetProperty("thinking").GetProperty("type").GetString() == "disabled" && !body!.Contains("fake-test-key"), "Translation disables thinking and never puts the key into its JSON body");
            var prompt = json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            check(prompt.Contains("自动识别原文语言") && prompt.Contains("翻译为简体中文"), "Default requests detect the source and translate into Simplified Chinese");

            await service.TranslateAsync(new("Hello"), new() { TargetLanguage = "荷兰语（比利时）" }, "fake-test-key", null, default);
            using var custom = JsonDocument.Parse(body!);
            var customPrompt = custom.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            check(customPrompt.Contains("自动识别原文语言") && customPrompt.Contains("翻译为荷兰语（比利时）"),
                "Automatic source detection works with a custom target language");

            foreach (var (source, target, text) in new[] { ("法语", "日本語", "Bonjour"), ("日本語", "法语", "こんにちは") })
            {
                await service.TranslateAsync(new(text) { SourceLanguage = source }, new() { TargetLanguage = target }, "fake-test-key", null, default);
                using var pair = JsonDocument.Parse(body!);
                var messages = pair.RootElement.GetProperty("messages");
                var instructions = messages[0].GetProperty("content").GetString()!;
                check(instructions.Contains($"原文语言是{source}") && instructions.Contains($"翻译为{target}") &&
                    messages[1].GetProperty("content").GetString() == text, $"DeepSeek request supports {source} → {target} and preserves the original text");
            }
        }
        using (var service = new DeepSeekTranslationService(new Handler(async (request, ct) =>
        {
            body = await request.Content!.ReadAsStringAsync(ct);
            return Events("data: {\"choices\":[{\"delta\":{\"content\":\"截图译文\"},\"finish_reason\":\"length\"}]}\n\ndata: [DONE]\n\n");
        })))
        {
            var result = await service.TranslateAsync(new("", [137, 80, 78, 71]), new() { BaseUrl = "https://api.deepseek.com/v1/" }, "fake-test-key", null, default);
            using var json = JsonDocument.Parse(body!);
            var image = json.RootElement.GetProperty("messages")[1].GetProperty("content")[1].GetProperty("image_url");
            check(image.GetProperty("url").GetString() == "data:image/png;base64,iVBORw==" && image.GetProperty("detail").GetString() == "original", "Screenshot requests carry inline PNG with original detail");
            check(result.Truncated, "Length-limited responses are visibly marked incomplete");
        }
        using (var service = new DeepSeekTranslationService(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("fake-test-key MUST NOT APPEAR") }))))
        {
            try { await service.TranslateAsync(new("hello"), new(), "fake-test-key", null, default); check(false, "401 should fail"); }
            catch (TranslationException e) { check(e.Message.Contains("API Key") && !e.Message.Contains("fake-test-key"), "Authentication errors do not echo the server body or the key"); }
        }
        using (var service = new DeepSeekTranslationService(new Handler((_, _) => Task.FromResult(Events("data: {\"choices\":[{\"delta\":{\"content\":\"部分\"}}]}\n\n")))))
        {
            var parts = new StringBuilder();
            try { await service.TranslateAsync(new("hi"), new(), "fake-test-key", new ProgressSink(x => parts.Append(x)), default); check(false, "Interrupted response should fail"); }
            catch (TranslationException) { check(parts.ToString() == "部分", "Interrupted streams preserve partial text and do not report success"); }
        }
        using (var service = new DeepSeekTranslationService(new Handler((_, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(Events(stream)); })))
        {
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await service.TranslateAsync(new("hi"), new(), "fake-test-key", null, cancelled.Token); check(false, "Cancelled request should stop"); }
            catch (OperationCanceledException) { check(true, "User cancellation remains distinguishable from network failure"); }
        }
        using (var service = new DeepSeekTranslationService(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"备用结果\"},\"finish_reason\":\"stop\"}]}", Encoding.UTF8, "application/json") }))))
        {
            var result = await service.TranslateAsync(new("hi"), new(), "fake-test-key", null, default);
            check(result.Text == "备用结果", "Compatible services may return a non-stream JSON result");
        }
        using (var service = new DeepSeekTranslationService(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)))))
        {
            try { await service.TranslateAsync(new("hi"), new(), "fake-test-key", null, default); check(false, "Redirect should fail"); }
            catch (TranslationException e) { check(e.Message.Contains("跳转"), "API redirects are rejected instead of forwarding the key"); }
        }
        using (var service = new DeepSeekTranslationService(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent("{\"data\":[{\"id\":\"deepseek-flash\"}]}", Encoding.UTF8, "application/json") }))))
        {
            var models = await service.CheckConnectionAsync(new(), "fake-test-key", default);
            check(models.SequenceEqual(["deepseek-flash"]), "Connection testing reads the model list without a translation request");
        }
        foreach (var address in new[] { "http://api.deepseek.com", "https://user:pass@api.deepseek.com", "https://api.deepseek.com?key=x" })
        {
            try { new TranslationOptions { BaseUrl = address }.Endpoint("models"); check(false, "Unsafe endpoint should fail"); }
            catch (TranslationException) { check(true, "Reject unsafe endpoint: " + address.Split('?')[0]); }
        }
    }

    private static HttpResponseMessage Events(string text)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Fragmented(Encoding.UTF8.GetBytes(text))) };
        response.Content.Headers.ContentType = new("text/event-stream"); return response;
    }
    private sealed class ProgressSink(Action<string> callback) : IProgress<string> { public void Report(string value) => callback(value); }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken); }
    private sealed class Fragmented(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
