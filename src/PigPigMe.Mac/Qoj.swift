import Cocoa
import WebKit
import CryptoKit

// Separate website data store for each bound statistics account, never a shared Safari profile.
final class QojWindow: NSObject, NSApplicationDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    var window: NSWindow!
    var browser: WKWebView!
    var sync: NSButton!
    var message: NSTextField!
    var finished = false
    let account: String
    init(account: String) { self.account = account; super.init() }
    func applicationDidFinishLaunching(_ notification: Notification) {
        let config = WKWebViewConfiguration()
        let digest = Array(SHA256.hash(data: Data(account.lowercased().utf8)))
        let id = UUID(uuid: (digest[0],digest[1],digest[2],digest[3],digest[4],digest[5],digest[6],digest[7],digest[8],digest[9],digest[10],digest[11],digest[12],digest[13],digest[14],digest[15]))
        config.websiteDataStore = WKWebsiteDataStore(forIdentifier: id)
        config.userContentController.add(self, name: "pigpigme")
        browser = WKWebView(frame: .zero, configuration: config)
        browser.navigationDelegate = self
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1000, height: 740), styleMask: [.titled,.closable,.resizable,.miniaturizable], backing: .buffered, defer: false)
        window.title = "PigPigMe · QOJ 登录授权"
        let stack = NSStackView(); stack.orientation = .vertical; stack.spacing = 12; stack.edgeInsets = NSEdgeInsets(top: 12, left: 16, bottom: 16, right: 16)
        message = NSTextField(wrappingLabelWithString: "请先登录 QOJ。统计目标：\(account)；登录账号可以不同。登录成功后点击同步。")
        sync = NSButton(title: "同步绑定账号（最近 5 页）", target: self, action: #selector(synchronize))
        stack.addArrangedSubview(message); stack.addArrangedSubview(sync); stack.addArrangedSubview(browser)
        browser.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -32).isActive = true
        window.contentView = stack; window.center(); window.makeKeyAndOrderFront(nil)
        browser.load(URLRequest(url: URL(string:"https://qoj.ac/login")!))
        NSApp.activate(ignoringOtherApps: true)
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
    @objc func synchronize() {
        guard browser.url?.host == "qoj.ac" else { message.stringValue = "请返回 QOJ 网站完成登录。"; return }
        sync.isEnabled = false; message.stringValue = "正在读取绑定账号的提交…"
        let encoded = String(data: try! JSONSerialization.data(withJSONObject: [account]), encoding: .utf8)!
        let script = """
        (async () => {
          try {
            const account = \(encoded)[0], pages = [];
            for (let page = 1; page <= 5; page++) {
              const response = await fetch('https://qoj.ac/submissions?submitter=' + encodeURIComponent(account) + '&page=' + page, {credentials:'include'});
              if (!response.ok || !response.url.startsWith('https://qoj.ac/submissions')) throw new Error('请完成登录或站点验证后重试。');
              const html = await response.text();
              if (html.length > 2000000) throw new Error('返回页面过大。');
              pages.push(html);
              if (!html.includes('page=' + (page + 1))) break;
              await new Promise(resolve => setTimeout(resolve, 1200));
            }
            window.webkit.messageHandlers.pigpigme.postMessage({pages});
          } catch (_) { window.webkit.messageHandlers.pigpigme.postMessage({error:true}); }
        })();
        """
        browser.evaluateJavaScript(script) { _, error in
            if error != nil { self.sync.isEnabled = true; self.message.stringValue = "无法同步，请完成登录或验证后重试。" }
        }
    }
    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.frameInfo.isMainFrame, message.frameInfo.securityOrigin.host == "qoj.ac",
              let body = message.body as? [String:Any] else { return }
        guard let pages = body["pages"] as? [String], !pages.isEmpty, pages.count <= 5,
              pages.allSatisfy({$0.utf8.count <= 4000000}),
              let data = try? JSONSerialization.data(withJSONObject: pages) else {
            sync.isEnabled = true; self.message.stringValue = "同步失败，请完成登录或站点验证后重试。"; return
        }
        FileHandle.standardOutput.write(data); finished = true; NSApp.terminate(nil)
    }
    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard let url = navigationAction.request.url, url.scheme == "https", url.host == "qoj.ac" else { decisionHandler(.cancel); return }
        decisionHandler(.allow)
    }
}
guard CommandLine.arguments.count == 2, CommandLine.arguments[1].range(of: "^[A-Za-z0-9_.-]{1,64}$", options: .regularExpression) != nil else { exit(2) }
let app = NSApplication.shared
let delegate = QojWindow(account: CommandLine.arguments[1])
app.delegate = delegate; app.setActivationPolicy(.regular); app.run()
if !delegate.finished { exit(1) }
