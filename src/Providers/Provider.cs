using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SentriPet
{
    /// <summary>
    /// A source of usage data for one AI tool. Detect() must be cheap; Fetch() runs on a worker thread.
    /// </summary>
    abstract class Provider : IDisposable
    {
        public string Id;
        public string Name;
        public string Mascot = "antenna";   // sparkle | prompt | goggles | llama | antenna | cat
        public Rgba Color = Rgba.SlateGray;
        public bool BuiltIn = true;
        public string Origin;               // plugin file for custom providers

        public virtual int IntervalSeconds { get { return 30; } }

        public abstract Detection Detect();

        /// <param name="force">true when the user pressed "refresh now".</param>
        public abstract Snapshot Fetch(bool force, AppSettings settings);

        public virtual void Dispose() { }
    }

    /// <summary>Watches a folder for writes so the pet can show "working" while an AI is busy.</summary>
    class ActivityWatcher : IDisposable
    {
        readonly string dir;
        readonly string filter;
        FileSystemWatcher watcher;
        DateTime lastTry = DateTime.MinValue;
        public DateTime LastChangeUtc = DateTime.MinValue;
        public event Action<string> Changed;

        public ActivityWatcher(string dir, string filter)
        {
            this.dir = dir;
            this.filter = filter;
            Ensure();
        }

        /// <summary>(Re)creates the watcher if the folder appeared later or the watcher died.</summary>
        public void Ensure()
        {
            if (watcher != null) return;
            if ((DateTime.UtcNow - lastTry).TotalSeconds < 60) return;
            lastTry = DateTime.UtcNow;
            try
            {
                if (!Directory.Exists(dir)) return;
                var w = new FileSystemWatcher(dir, filter);
                w.IncludeSubdirectories = true;
                w.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                w.InternalBufferSize = 32 * 1024;
                w.Changed += OnEvent;
                w.Created += OnEvent;
                w.Renamed += (s, e) => OnEvent(s, e);
                w.Error += (s, e) =>
                {
                    try { w.Dispose(); } catch { }
                    watcher = null;
                };
                w.EnableRaisingEvents = true;
                watcher = w;
            }
            catch (Exception ex)
            {
                Log.Warn("watcher failed for " + dir + ": " + ex.Message);
            }
        }

        void OnEvent(object sender, FileSystemEventArgs e)
        {
            LastChangeUtc = DateTime.UtcNow;
            var h = Changed;
            if (h != null) h(e.FullPath);
        }

        public bool ActiveWithin(int seconds)
        {
            return (DateTime.UtcNow - LastChangeUtc).TotalSeconds < seconds;
        }

        public void Dispose()
        {
            if (watcher != null) { try { watcher.Dispose(); } catch { } watcher = null; }
        }
    }

    static class ProviderRegistry
    {
        public static List<Provider> CreateAll() { return CreateAll(null); }

        /// <summary>The built-in providers, the plugins, and (with the settings) the terminal's Claude account (#36) and the other accounts (#26).</summary>
        public static List<Provider> CreateAll(AppSettings settings)
        {
            var list = new List<Provider>
            {
                new ClaudeProvider(),
                new CodexProvider(),
                new CopilotProvider(),
                new OllamaProvider(),
                new GrokProvider(),   // (#46)
            };
            if (settings != null && settings.ClaudeCliSeparate) list.Insert(1, ClaudeProvider.ForCli());   // (#36) next to the desktop app's
            // tools whose quota comes through their own status line, from the catalog (#42)
            foreach (var c in Catalog.Entries)
                if (c.StatusLine != null && !list.Any(p => p.Id == c.Id)) list.Add(new StatusLineProvider(c));
            if (settings != null)
                foreach (var a in settings.Accounts)
                    list.Add(a.Kind == "claude" ? (Provider)new ClaudeProvider(a) : new CodexProvider(a));
            foreach (var cp in CustomProvider.LoadAll())
            {
                list.RemoveAll(p => p.Id == cp.Id);   // a plugin may override a built-in
                list.Add(cp);
            }
            return list;
        }
    }
}
