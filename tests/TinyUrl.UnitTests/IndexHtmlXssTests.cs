using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TinyUrl.UnitTests;

public sealed class IndexHtmlXssTests
{
    [NodeRequiredFact]
    public async Task RefreshStats_Should_Render_Payloads_As_Text_Without_Executable_Dom_Elements()
    {
        string nodePath = NodeExecutableResolver.Resolve()
            ?? throw new InvalidOperationException("CI ortamında Node.js bulunamadı; DOM XSS testi çalıştırılamadı.");

        string repoRoot = FindRepoRoot();
        string indexHtmlPath = Path.Combine(repoRoot, "src", "TinyUrl.Api", "wwwroot", "index.html");
        string html = await File.ReadAllTextAsync(indexHtmlPath);

        var scriptMatch = Regex.Match(html, @"<script>([\s\S]*?)</script>", RegexOptions.IgnoreCase);
        Assert.True(scriptMatch.Success, "index.html içinde <script> bloğu bulunamadı.");
        string scriptSource = scriptMatch.Groups[1].Value;

        string runnerScript = """
            const vm = require('vm');
            const fs = require('fs');

            const scriptSource = fs.readFileSync(process.argv[2], 'utf8');

            // innerHTML atandığında HTML etiketlerini gerçek DOM düğümlerine çeviren davranışsal mock
            function parseHtmlFragment(markup) {
              const nodes = [];
              const tokenRegex = /<\/?([a-zA-Z0-9-]+)([^>]*)>|([^<]+)/g;
              const stack = [{ children: nodes }];
              let match;
              while ((match = tokenRegex.exec(markup)) !== null) {
                if (match[3]) {
                  stack[stack.length - 1].children.push({ nodeType: 3, tagName: '#TEXT', textContent: match[3] });
                } else {
                  const full = match[0];
                  const tag = match[1].toUpperCase();
                  const isClosing = full.startsWith('</');
                  const isSelfClosing = full.endsWith('/>') || tag === 'IMG' || tag === 'BR' || tag === 'INPUT';
                  if (isClosing) {
                    if (stack.length > 1) stack.pop();
                  } else {
                    const node = createElement(tag.toLowerCase());
                    stack[stack.length - 1].children.push(node);
                    if (!isSelfClosing) stack.push(node);
                  }
                }
              }
              return nodes;
            }

            function createElement(tag) {
              return {
                nodeType: 1,
                tagName: tag.toUpperCase(),
                children: [],
                _text: '',
                style: {},
                get textContent() {
                  return this._text + this.children.map(c => c.textContent).join('');
                },
                set textContent(v) {
                  this._text = String(v ?? '');
                  this.children = [];
                },
                set innerHTML(v) {
                  this._text = '';
                  this.children = parseHtmlFragment(String(v ?? ''));
                },
                replaceChildren(...nodes) {
                  this._text = '';
                  this.children = [...nodes];
                },
                append(...nodes) {
                  this.children.push(...nodes);
                },
                appendChild(node) {
                  this.children.push(node);
                  return node;
                }
              };
            }

            function collectTagNames(node, acc = []) {
              if (node.nodeType === 1) acc.push(node.tagName);
              for (const child of node.children || []) collectTagNames(child, acc);
              return acc;
            }

            const elements = new Map();
            const getEl = (id) => {
              if (!elements.has(id)) elements.set(id, createElement('div'));
              return elements.get(id);
            };

            const sandbox = {
              window: { location: { origin: 'http://localhost:5080' } },
              localStorage: { getItem: () => 'fake-jwt-token', setItem: () => {} },
              document: {
                getElementById: getEl,
                createElement,
                createTextNode: (text) => ({ nodeType: 3, tagName: '#TEXT', textContent: String(text ?? '') })
              },
              fetch: async (url) => {
                if (url === '/health') return { ok: true, json: async () => ({}) };
                return {
                  ok: true,
                  json: async () => ({
                    totalClicks: 2,
                    last24HoursClicks: 2,
                    lastClickedAtUtc: null,
                    topReferers: [{ name: '<img src=x onerror=alert(1)>', count: 1 }],
                    topUserAgents: [{ name: '<script>alert(1)</script>', count: 1 }]
                  })
                };
              },
              setInterval: () => 0,
              clearInterval: () => {},
              alert: () => {},
              navigator: { clipboard: { writeText: async () => {} } },
              Date,
              console
            };

            vm.createContext(sandbox);
            vm.runInContext(scriptSource + '\n;globalThis.__trigger = async () => { activeCode = "4c92"; await refreshStats(); };', sandbox);
            sandbox.globalThis = sandbox;
            sandbox.__trigger().then(() => {
              const breakdown = getEl('breakdown');
              const descendantTags = breakdown.children.flatMap(c => collectTagNames(c));
              console.log(JSON.stringify({
                topLevelTags: breakdown.children.map(c => c.tagName),
                descendantTags,
                textContent: breakdown.textContent
              }));
            }).catch((err) => {
              console.error(err);
              process.exit(1);
            });
            """;

        string tempScriptFile = Path.Combine(Path.GetTempPath(), $"index_xss_check_{Guid.NewGuid():N}.js");
        string tempRunnerFile = Path.Combine(Path.GetTempPath(), $"index_xss_runner_{Guid.NewGuid():N}.js");
        try
        {
            await File.WriteAllTextAsync(tempScriptFile, scriptSource);
            await File.WriteAllTextAsync(tempRunnerFile, runnerScript);

            var psi = new ProcessStartInfo(nodePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add(tempRunnerFile);
            psi.ArgumentList.Add(tempScriptFile);

            using var process = Process.Start(psi)!;
            string stdout = await process.StandardOutput.ReadToEndAsync();
            string stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            Assert.True(process.ExitCode == 0, $"Node çalıştırma hatası: {stderr}");

            using var doc = System.Text.Json.JsonDocument.Parse(stdout);
            var topLevelTags = doc.RootElement.GetProperty("topLevelTags")
                .EnumerateArray().Select(x => x.GetString()!).ToArray();
            var descendantTags = doc.RootElement.GetProperty("descendantTags")
                .EnumerateArray().Select(x => x.GetString()!).ToArray();
            string textContent = doc.RootElement.GetProperty("textContent").GetString() ?? string.Empty;

            // Davranışsal doğrulama: DOM'da yalnızca güvenli <li> ve <b> düğümleri oluşmalı; <img>/<script> oluşturulmamalı
            Assert.Equal(["LI", "LI"], topLevelTags);
            Assert.All(descendantTags, tag => Assert.True(tag is "LI" or "B", $"Beklenmeyen DOM elementi: <{tag}>"));
            Assert.DoesNotContain("IMG", descendantTags);
            Assert.DoesNotContain("SCRIPT", descendantTags);
            Assert.Contains("<img src=x onerror=alert(1)>", textContent);
            Assert.Contains("<script>alert(1)</script>", textContent);
        }
        finally
        {
            if (File.Exists(tempScriptFile)) File.Delete(tempScriptFile);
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
