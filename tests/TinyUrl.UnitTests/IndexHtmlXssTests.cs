using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TinyUrl.UnitTests;

public sealed class IndexHtmlXssTests
{
    [Fact]
    public async Task RefreshStats_Should_Render_Referer_And_UserAgent_Safely_Without_InnerHtml_Xss()
    {
        string repoRoot = FindRepoRoot();
        string indexHtmlPath = Path.Combine(repoRoot, "src", "TinyUrl.Api", "wwwroot", "index.html");
        string html = await File.ReadAllTextAsync(indexHtmlPath);

        var scriptMatch = Regex.Match(html, @"<script>([\s\S]*?)</script>", RegexOptions.IgnoreCase);
        Assert.True(scriptMatch.Success, "index.html içinde <script> bloğu bulunamadı.");
        string scriptSource = scriptMatch.Groups[1].Value;

        string nodePath = ResolveNodeExecutable();
        string runnerScript = $$"""
            const vm = require('vm');
            const fs = require('fs');

            const scriptSource = fs.readFileSync(process.argv[2], 'utf8');

            function createElement(tag) {
              const el = {
                tagName: tag.toUpperCase(),
                children: [],
                _text: '',
                innerHtmlCalls: [],
                style: {},
                get textContent() {
                  return this._text + this.children.map(c => c.textContent).join('');
                },
                set textContent(v) {
                  this._text = String(v ?? '');
                  this.children = [];
                },
                set innerHTML(v) {
                  this.innerHtmlCalls.push(String(v));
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
              return el;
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
                createTextNode: (text) => ({ nodeType: 3, textContent: String(text ?? '') })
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
              console.log(JSON.stringify({
                innerHtmlCallCount: breakdown.innerHtmlCalls.length,
                childCount: breakdown.children.length,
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
            int innerHtmlCallCount = doc.RootElement.GetProperty("innerHtmlCallCount").GetInt32();
            int childCount = doc.RootElement.GetProperty("childCount").GetInt32();
            string textContent = doc.RootElement.GetProperty("textContent").GetString() ?? string.Empty;

            Assert.Equal(0, innerHtmlCallCount);
            Assert.Equal(2, childCount);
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

    private static string ResolveNodeExecutable()
    {
        var nvmRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nvm", "versions", "node");
        if (Directory.Exists(nvmRoot))
        {
            var candidate = Directory.GetDirectories(nvmRoot)
                .OrderByDescending(d => d)
                .Select(d => Path.Combine(d, "bin", "node"))
                .FirstOrDefault(File.Exists);
            if (candidate is not null)
                return candidate;
        }

        return "node";
    }
}
