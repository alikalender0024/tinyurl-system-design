using System.Diagnostics;
using System.Text.Json;

namespace TinyUrl.UnitTests;

public sealed class IndexHtmlXssTests
{
    private static readonly string[] AllowedTags = ["LI", "DIV", "SPAN"];

    [NodeRequiredFact]
    public async Task AnalyticsPanel_Should_Render_Payloads_As_Text_Without_Executable_Dom_Elements()
    {
        string nodePath = NodeExecutableResolver.Resolve()
            ?? throw new InvalidOperationException("CI ortamında Node.js bulunamadı; DOM XSS testi çalıştırılamadı.");

        string repoRoot = FindRepoRoot();
        string appJsPath = Path.Combine(repoRoot, "src", "TinyUrl.Api", "wwwroot", "app.js");
        Assert.True(File.Exists(appJsPath), $"app.js bulunamadı: {appJsPath}");

        // Çalıştırıcı: app.js'i sahte bir DOM içinde yükler, kayıtlı oturumla bir linke "tıklar",
        // böylece uygulama kendi polling akışıyla analitik verisini çekip DOM'a yazar.
        string runnerScript = """
const vm = require('vm');
const fs = require('fs');
const scriptSource = fs.readFileSync(process.argv[2], 'utf8');
const flags = { innerHtmlAssigned: false };

class MockElement {
  constructor(tag) {
    this.nodeType = 1; this.tagName = String(tag).toUpperCase();
    this.children = []; this._text = ''; this.style = {}; this.dataset = {};
    this.attrs = {}; this.listeners = {}; this.hidden = false;
  }
  get textContent() { return this._text + this.children.map(c => c.textContent).join(''); }
  set textContent(v) { this._text = String(v ?? ''); this.children = []; }
  set innerHTML(v) { flags.innerHtmlAssigned = true; }
  replaceChildren(...nodes) { this._text = ''; this.children = [...nodes]; }
  append(...nodes) { this.children.push(...nodes); }
  appendChild(node) { this.children.push(node); return node; }
  setAttribute(k, v) { this.attrs[k] = v; }
  addEventListener(type, fn) { this.listeners[type] = fn; }
  closest(sel) { return sel === '[data-copy]' ? null : this; }
  focus() {}
}

const elements = new Map();
const getEl = (id) => { if (!elements.has(id)) elements.set(id, new MockElement('div')); return elements.get(id); };
const createTextNode = (t) => ({ nodeType: 3, tagName: '#TEXT', textContent: String(t ?? '') });
const collectTags = (n, acc = []) => { if (n.nodeType === 1) acc.push(n.tagName); (n.children || []).forEach(c => collectTags(c, acc)); return acc; };

const store = {
  tinyurl_token: 'fake-jwt-token',
  tinyurl_email: 'test@example.com',
  tinyurl_links: JSON.stringify([{ code: '4c92', url: 'https://example.com', createdAt: 1 }])
};

const sandbox = {
  window: { location: { origin: 'http://localhost:5080' }, setInterval: () => 1, clearInterval: () => {}, setTimeout: () => 1 },
  document: { hidden: false, getElementById: getEl, createElement: (t) => new MockElement(t), createTextNode, addEventListener: () => {} },
  sessionStorage: { getItem: (k) => store[k] ?? null, setItem: () => {}, removeItem: () => {} },
  navigator: { clipboard: { writeText: async () => {} } },
  Element: MockElement,
  fetch: async (url) => {
    const body = String(url).includes('/analytics')
      ? { totalClicks: 2, last24HoursClicks: 2, lastClickedAtUtc: null,
          topReferers: [{ name: '<img src=x onerror=alert(1)>', count: 1 }],
          topUserAgents: [{ name: '<script>alert(1)</script>', count: 1 }] }
      : {};
    return { ok: true, status: 200, headers: { get: () => null }, json: async () => body };
  },
  console
};

vm.createContext(sandbox);
vm.runInContext(scriptSource, sandbox);

(async () => {
  const target = new MockElement('button');
  target.dataset.code = '4c92';
  const handler = getEl('linkList').listeners.click;
  if (!handler) throw new Error('linkList click handler bulunamadı');
  await handler({ target });
  for (let i = 0; i < 20; i++) await new Promise(r => setTimeout(r, 5));

  const ref = getEl('refererList'), agent = getEl('agentList');
  console.log(JSON.stringify({
    innerHtmlAssigned: flags.innerHtmlAssigned,
    refererTags: ref.children.flatMap(c => collectTags(c)),
    agentTags: agent.children.flatMap(c => collectTags(c)),
    refererText: ref.textContent,
    agentText: agent.textContent,
    totalClicks: getEl('totalClicks').textContent
  }));
})().catch(e => { console.error(e); process.exit(1); });

""";

        string tempRunnerFile = Path.Combine(Path.GetTempPath(), $"app_xss_runner_{Guid.NewGuid():N}.js");
        try
        {
            await File.WriteAllTextAsync(tempRunnerFile, runnerScript);

            var psi = new ProcessStartInfo(nodePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add(tempRunnerFile);
            psi.ArgumentList.Add(appJsPath);

            using var process = Process.Start(psi)!;
            string stdout = await process.StandardOutput.ReadToEndAsync();
            string stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            Assert.True(process.ExitCode == 0, $"Node çalıştırma hatası: {stderr}");

            using var doc = JsonDocument.Parse(stdout);
            var root = doc.RootElement;

            string[] refererTags = root.GetProperty("refererTags").EnumerateArray().Select(x => x.GetString()!).ToArray();
            string[] agentTags = root.GetProperty("agentTags").EnumerateArray().Select(x => x.GetString()!).ToArray();
            string refererText = root.GetProperty("refererText").GetString() ?? string.Empty;
            string agentText = root.GetProperty("agentText").GetString() ?? string.Empty;

            // Akışın gerçekten çalıştığını doğrula (aksi halde test yanlışlıkla geçebilir).
            Assert.Equal("2", root.GetProperty("totalClicks").GetString());

            // Güvenlik davranışı: innerHTML kullanılmamalı, yalnızca güvenli elementler oluşmalı.
            Assert.False(root.GetProperty("innerHtmlAssigned").GetBoolean(), "app.js innerHTML atamış.");
            Assert.All(refererTags.Concat(agentTags),
                tag => Assert.True(AllowedTags.Contains(tag), $"Beklenmeyen DOM elementi: <{tag}>"));
            Assert.DoesNotContain("IMG", refererTags.Concat(agentTags));
            Assert.DoesNotContain("SCRIPT", refererTags.Concat(agentTags));

            // Payload'lar çalıştırılmak yerine düz metin olarak görünmeli.
            Assert.Contains("<img src=x onerror=alert(1)>", refererText);
            Assert.Contains("<script>alert(1)</script>", agentText);
        }
        finally
        {
            if (File.Exists(tempRunnerFile)) File.Delete(tempRunnerFile);
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TinyUrl.slnx")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new DirectoryNotFoundException("TinyUrl.slnx bulunamadı.");
    }

    private sealed class NodeRequiredFactAttribute : FactAttribute
    {
        public NodeRequiredFactAttribute()
        {
            if (NodeExecutableResolver.Resolve() is null && !IsCiEnvironment())
            {
                Skip = "Node.js yerel ortamda bulunamadığı için test atlandı (CI=true iken zorunludur).";
            }
        }

        private static bool IsCiEnvironment()
            => string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static class NodeExecutableResolver
    {
        public static string? Resolve()
        {
            var nvmRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nvm", "versions", "node");
            if (Directory.Exists(nvmRoot))
            {
                var nvmNode = Directory.GetDirectories(nvmRoot)
                    .OrderByDescending(d => d)
                    .Select(d => Path.Combine(d, "bin", "node"))
                    .FirstOrDefault(File.Exists);
                if (nvmNode is not null)
                    return nvmNode;
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string exeName = OperatingSystem.IsWindows() ? "node.exe" : "node";
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }
    }
}
