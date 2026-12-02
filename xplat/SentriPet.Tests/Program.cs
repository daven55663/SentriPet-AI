using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace SentriPet
{
    /// <summary>
    /// Cross-platform self-test: every check that needs no UI, on Windows, macOS and Linux.
    ///   dotnet run -c Release --project xplat/SentriPet.Tests -- [report.txt]
    /// The exit code is the number of failures.
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            // the Codex tests start this program again as a stand-in for "codex app-server"
            if (args.Length > 0 && args[0] == "--fake-codex-app-server")
                return FakeCodexServer.Run(args.Length > 1 ? args[1] : null, Array.IndexOf(args, "--unit-params") > 1);
            // --phone-demo PORT SECONDS [HOST] [a|b|c|mix] [--relay URL]: the desktop's real phone server, on this computer only, with the
            // sample numbers — for trying the phone apps in an emulator (Android reaches this computer as 10.0.2.2) without a firewall
            // prompt; with --relay also "away from home" through that relay (#51), with a "done" notification every 30 s
            if (args.Length > 0 && args[0] == "--phone-demo")
                return PhoneDemo.Run(args);

            AppPaths.UseDevProfile();
            var t = new TestKit();
            var sw = Stopwatch.StartNew();
            AppPaths.DataDirOverride = t.TempDir("profile");   // settings and logs of this run go to a throwaway folder
            try
            {
                CoreSuite.Run(t);
            }
            finally
            {
                AppPaths.DataDirOverride = null;
                t.Cleanup();
            }
            string text = CoreSuite.Report(t, sw.Elapsed, "core tests");
            string outFile = args.Length > 0 ? args[0] : null;
            Console.OutputEncoding = Encoding.UTF8;
            if (outFile == null) Console.Write(text);
            else
            {
                // full report in the file; failures and the summary on the console
                File.WriteAllText(outFile, text, new UTF8Encoding(false));
                foreach (var line in text.Split('\n'))
                    if (line.StartsWith("FAIL ") || line.StartsWith("SKIP ") || line.StartsWith("ALL PASS") || line.Contains(" FAILED  ("))
                        Console.WriteLine(line.TrimEnd('\r'));
            }
            return t.Failed;
        }
    }

    static class PhoneDemo
    {
        public static int Run(string[] args)
        {
            int r = Array.IndexOf(args, "--relay");
            string relay = r > 0 && r + 1 < args.Length ? args[r + 1] : null;
            if (r > 0) args = args.Where((a, i) => i != r && i != r + 1).ToArray();
            int port = args.Length > 1 ? int.Parse(args[1]) : PhoneServer.DefaultPort;
            int seconds = args.Length > 2 ? int.Parse(args[2]) : 600;
            string host = args.Length > 3 ? args[3] : "10.0.2.2";
            // the sample set: a (default), b (running low), c (about to expire unused), mix (a plus b's Gemini and an AI without numbers)
            string set = args.Length > 4 ? args[4] : "a";
            string file = Path.Combine(Path.GetTempPath(), "SentriPet-phone-demo.json");
            var sync = new PhoneSync(file, System.Net.IPAddress.Loopback);
            sync.Apply(true, true, port, DateTime.UtcNow);
            if (relay != null)
            {
                sync.ApplyRemote(true, relay);
                if (sync.Remote(DateTime.UtcNow) == PhoneSync.RemoteState.NoRelay) { Console.Error.WriteLine("not a relay address: " + relay); return 1; }
            }
            if (!sync.ServerRunning) { Console.Error.WriteLine("port " + port + " is taken"); return 1; }
            var lan = new System.Collections.Generic.List<string> { host + ":" + port };
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine(PhonePairing.Link(sync.Pairing.Secret, "SentriPet demo", lan));
            Console.Out.Flush();
            var end = DateTime.UtcNow.AddSeconds(seconds);
            var nextNote = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < end)
            {
                if (relay != null && DateTime.UtcNow >= nextNote)
                {
                    sync.Notify(new AgentEvent { Source = "claude", Kind = AgentEvent.Done, At = DateTime.UtcNow, Seconds = 184 }, "Claude", DateTime.UtcNow);
                    nextNote = DateTime.UtcNow.AddSeconds(30);
                }
                // the sample numbers, with reset times moving along with the clock
                var now = DateTime.UtcNow;
                var views = set == "b" ? MockData.B() : set == "c" ? MockData.C() : MockData.A();
                if (set == "mix") views.AddRange(MockData.B().GetRange(2, 2));
                var events = new System.Collections.Generic.List<AgentEvent> { new AgentEvent { Source = "claude", Kind = AgentEvent.Done, At = now.AddMinutes(-3), Seconds = 184 } };
                sync.Update(views, events, lan, now);
                System.Threading.Thread.Sleep(1000);
            }
            Console.WriteLine("served " + sync.Served + " snapshot(s)" + (sync.Relay != null ? ", relay: " + sync.Relay.Uploads + " upload(s), " + sync.Relay.Notifications + " notification(s)" : ""));
            sync.Dispose();
            return 0;
        }
    }
}
