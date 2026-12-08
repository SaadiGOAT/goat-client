using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

internal static class JavaReadiness {
    internal static string Check(CancellationToken token) {
        string vendor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft");
        if (Directory.Exists(vendor)) {
            foreach (string home in Directory.GetDirectories(vendor, "jdk-21*").OrderByDescending(p => p).Take(4)) {
                token.ThrowIfCancellationRequested();
                string exe = Path.Combine(home, "bin", "java.exe");
                string release = Path.Combine(home, "release");
                if (!File.Exists(exe) || !File.Exists(release)) continue;
                var properties = File.ReadAllLines(release);
                if (!properties.Contains("OS_ARCH=\"x86_64\"") && !properties.Contains("OS_ARCH=\"amd64\"")) continue;
                if (!properties.Any(p => p.StartsWith("JAVA_VERSION=\"21.") || p == "JAVA_VERSION=\"21\"")) continue;
                var info = new ProcessStartInfo(exe, "-version") {
                    WorkingDirectory = home, CreateNoWindow = true, UseShellExecute = false,
                    RedirectStandardError = true, RedirectStandardOutput = true
                };
                foreach(string key in new[]{"JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS","_JAVA_OPTIONS","CLASSPATH"})
                    info.EnvironmentVariables.Remove(key);
                using (var probe = Process.Start(info)) {
                    probe.BeginOutputReadLine();
                    probe.BeginErrorReadLine();
                    if (!probe.WaitForExit(3000)) {
                        try { probe.Kill(); } catch (InvalidOperationException) {}
                        return "Java: runtime probe timed out.";
                    }
                    token.ThrowIfCancellationRequested();
                    if (probe.ExitCode == 0) return "Java 21 x64 verified: " + exe;
                }
            }
        }
        return "Java: compatible Microsoft JDK 21 x64 not found in Program Files.";
    }
}
