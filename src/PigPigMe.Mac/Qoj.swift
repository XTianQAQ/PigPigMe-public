import Cocoa
import WebKit
import CryptoKit

// Both entry points use the same website data store for the bound statistics account.
final class QojSession: NSObject, NSApplicationDelegate, WKNavigationDelegate {
    private static let loginURL = URL(string: "https://qoj.ac/login")!
    private let account: String
    private let interactive: Bool
    private var window: NSWindow!
    private var browser: WKWebView!
    private var verify: NSButton?
    private var message: NSTextField?
    private var navigation: WKNavigation?
    private var page = 1
    private var reading = false
    private var showingChallenge = false

    init(account: String, interactive: Bool) {
        self.account = account
        self.interactive = interactive
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let config = WKWebViewConfiguration()
        let digest = Array(SHA256.hash(data: Data(account.lowercased().utf8)))
        let id = UUID(uuid: (digest[0],digest[1],digest[2],digest[3],digest[4],digest[5],digest[6],digest[7],
                             digest[8],digest[9],digest[10],digest[11],digest[12],digest[13],digest[14],digest[15]))
        config.websiteDataStore = WKWebsiteDataStore(forIdentifier: id)
        browser = WKWebView(frame: NSRect(x: 0, y: 0, width: 1000, height: 660), configuration: config)
        browser.navigationDelegate = self
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1000, height: 740),
                          styleMask: [.titled, .closable, .resizable, .miniaturizable], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        if interactive {
            showLogin()
        } else {
            window.contentView = browser
            start()
        }
    }

    private func showLogin() {
        window.title = "PigPigMe · QOJ 登录授权"
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 12, left: 16, bottom: 16, right: 16)
        let prompt = NSTextField(wrappingLabelWithString: "统计账号：\(account)。请在 QOJ 登录并完成站点验证，然后验证授权。登录账号可以不同。")
        let button = NSButton(title: "验证并保存授权", target: self, action: #selector(start))
        button.isEnabled = false
        let reload = NSButton(title: "重新加载", target: self, action: #selector(reloadLoginPage))
        let actions = NSStackView(views: [button, reload])
        actions.spacing = 10
        message = prompt
        verify = button
        stack.addArrangedSubview(prompt)
        stack.addArrangedSubview(actions)
        stack.addArrangedSubview(browser)
        browser.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -32).isActive = true
        window.contentView = stack
        window.center()
        window.makeKeyAndOrderFront(nil)
        openLoginPage()
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    private func openLoginPage() {
        browser.load(URLRequest(url: Self.loginURL))
    }

    @objc private func reloadLoginPage() {
        guard !reading else { return }
        showingChallenge = false
        verify?.isEnabled = false
        message?.stringValue = "正在重新加载 QOJ 登录页…"
        openLoginPage()
    }

    @objc private func start() {
        guard !reading, !showingChallenge else { return }
        reading = true
        page = 1
        verify?.isEnabled = false
        message?.stringValue = "正在验证绑定账号的提交列表…"
        loadPage()
    }

    private func loadPage() {
        var url = URLComponents(string: "https://qoj.ac/submissions")!
        url.queryItems = [URLQueryItem(name: "submitter", value: account), URLQueryItem(name: "page", value: String(page))]
        navigation = browser.load(URLRequest(url: url.url!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 45))
        guard let loading = navigation else { fail("retry"); return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 45) { [weak self] in
            guard let self, self.navigation === loading else { return }
            self.fail("retry")
            self.browser.stopLoading()
        }
    }

    func webView(_ webView: WKWebView, didFinish completed: WKNavigation!) {
        guard reading, navigation === completed else { return }
        let current = browser.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }
        let path = current?.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        if path == "login" {
            fail("authorization-required")
            return
        }
        if path != "submissions" {
            fail("verification-required")
            return
        }
        browser.evaluateJavaScript("document.documentElement.outerHTML") { [weak self] result, error in
            guard let self, self.reading, self.navigation === completed else { return }
            guard error == nil, let html = result as? String, html.utf8.count <= 2_000_000 else {
                self.fail("retry")
                return
            }
            if !html.contains("/logout?_token=") {
                self.fail(html.range(of: "<tbody", options: .caseInsensitive) == nil ? "verification-required" : "authorization-required")
                return
            }
            self.navigation = nil
            self.send(["status": "page", "html": html])
            // The desktop parser decides when it has reached its saved checkpoint.
            DispatchQueue.global().async {
                let reply = readLine()
                DispatchQueue.main.async { self.advance(reply) }
            }
        }
    }

    private func advance(_ reply: String?) {
        switch reply {
        case "next" where !interactive && page < 100:
            page += 1
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { self.loadPage() }
        case "done", nil:
            NSApp.terminate(nil)
        default:
            fail("invalid-page")
        }
    }

    private func send(_ reply: [String: String]) {
        guard let data = try? JSONSerialization.data(withJSONObject: reply) else { return }
        FileHandle.standardOutput.write(data + Data([10]))
    }

    private func fail(_ status: String) {
        navigation = nil
        reading = false
        guard interactive else {
            send(["status": status])
            NSApp.terminate(nil)
            return
        }
        verify?.isEnabled = true
        switch status {
        case "authorization-required":
            message?.stringValue = "请先登录 QOJ，再点击验证。"
            if browser.url?.path != "/login" { openLoginPage() }
        case "verification-required":
            message?.stringValue = "请在此窗口完成 QOJ 站点验证，然后重试。"
        case "invalid-page":
            message?.stringValue = "无法识别提交列表。请检查统计账号，再重试。"
        default:
            message?.stringValue = "QOJ 页面加载失败，请检查网络后重试。"
        }
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation failed: WKNavigation!, withError error: Error) {
        if reading, navigation === failed { fail("retry") }
    }

    func webView(_ webView: WKWebView, didFail failed: WKNavigation!, withError error: Error) {
        if reading, navigation === failed { fail("retry") }
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        if reading { fail("retry") }
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        guard response.isForMainFrame, let http = response.response as? HTTPURLResponse else {
            decisionHandler(.allow)
            return
        }
        if http.value(forHTTPHeaderField: "cf-mitigated")?.lowercased() == "challenge" {
            if interactive {
                navigation = nil
                reading = false
                showingChallenge = true
                verify?.isEnabled = false
                message?.stringValue = "请完成下方 QOJ 安全验证。若页面一直没有变化，可点击「重新加载」。"
                decisionHandler(.allow)
            } else {
                decisionHandler(.cancel)
                fail("verification-required")
            }
            return
        }
        if interactive, !reading, (200..<400).contains(http.statusCode) {
            showingChallenge = false
            verify?.isEnabled = true
            message?.stringValue = "统计账号：\(account)。登录 QOJ 后，点击「验证并保存授权」。"
        }
        if reading {
            if http.statusCode == 401 {
                decisionHandler(.cancel)
                fail("authorization-required")
                return
            }
            // Let an interactive challenge render so the user can finish it in QOJ.
            if !interactive && http.statusCode == 403 {
                decisionHandler(.cancel)
                fail("verification-required")
                return
            }
            if http.statusCode == 429 || http.statusCode >= 500 {
                decisionHandler(.cancel)
                fail("retry")
                return
            }
        }
        decisionHandler(.allow)
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let allowed = Self.allowsNavigation(to: action.request.url, interactive: interactive,
            isSubframe: action.targetFrame?.isMainFrame == false,
            sourceHost: action.sourceFrame.securityOrigin.host)
        decisionHandler(allowed ? .allow : .cancel)
    }

    private static func allowsNavigation(to url: URL?, interactive: Bool, isSubframe: Bool, sourceHost: String) -> Bool {
        guard let url else { return false }
        if url.scheme == "https" && url.host == "qoj.ac" { return true }
        guard interactive, isSubframe,
              sourceHost == "qoj.ac" || sourceHost == "challenges.cloudflare.com" else { return false }
        // Turnstile uses local blank and srcdoc frames inside the interactive challenge.
        if url.absoluteString == "about:blank" || url.absoluteString == "about:srcdoc" { return true }
        return url.scheme == "https" && url.host == "challenges.cloudflare.com"
    }
}

guard CommandLine.arguments.count == 3,
      ["authorize", "sync"].contains(CommandLine.arguments[1]),
      CommandLine.arguments[2].range(of: "^[A-Za-z0-9_.-]{1,64}$", options: .regularExpression) != nil else { exit(2) }
let interactive = CommandLine.arguments[1] == "authorize"
let app = NSApplication.shared
let session = QojSession(account: CommandLine.arguments[2], interactive: interactive)
app.delegate = session
app.setActivationPolicy(interactive ? .regular : .accessory)
app.run()
