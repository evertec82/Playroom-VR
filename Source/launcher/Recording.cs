// Performance recordings and host memory. With "Record performance" on (Advanced), the game writes frame times and
// memory figures into Logs\measure_<date>; when it closes, report.txt there sums them up with this PC (CPU, RAM,
// graphics card, display) so a player can attach report.txt and frames.txt to a bug report. The report holds no
// folder paths. License: GPL-2.0-only (see LICENSE).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PlayroomNative
{
    static class HostMemory
    {
        [StructLayout(LayoutKind.Sequential)]
        sealed class MemoryStatus
        {
            public uint Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
            public uint MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);

        // Installed memory in GiB (rounded), 0 when Windows does not say.
        public static int TotalGiB()
        {
            var status = new MemoryStatus();
            return GlobalMemoryStatusEx(status) ? (int)Math.Round(status.TotalPhys / (1024.0 * 1024 * 1024)) : 0;
        }

        // PCs with 16 GB or less: the "auto" memory mode saves memory there (see Game.Environment).
        public static bool Small { get { var total = TotalGiB(); return total != 0 && total <= 20; } }

        // "auto" | "performance" | "saving" -> true when the game memory is mapped on demand.
        public static bool Saving(string mode)
        {
            mode = (mode ?? "").Trim().ToLowerInvariant();
            return mode == "saving" || (mode != "performance" && Small);
        }
    }

    static class Recording
    {
        const double SkipSeconds = 20;   // loading and the first shader compiles

        // Writes report.txt into the recording folder and returns its path; null when there is nothing to sum up.
        public static string Summarize(string folder, Settings settings)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            var text = new StringBuilder();
            text.AppendLine("PlayroomNative " + (Updater.Current() ?? "source build") + " performance recording, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            text.AppendLine();
            text.AppendLine("[pc]");
            var run = ReadLines(Path.Combine(folder, "run.log"));
            foreach (var key in new[] { "os", "cpu", "cpu_threads", "memory_mib", "device", "device_local_mib", "driver_info" })
            {
                var line = run.FirstOrDefault(l => l.StartsWith(key + ": ", StringComparison.Ordinal));
                if (line != null) text.AppendLine(line);
            }
            foreach (var line in run.Where(l => l.StartsWith("[videoout] vblank", StringComparison.Ordinal) || l.StartsWith("[memory] direct memory", StringComparison.Ordinal) || l.StartsWith("Vulkan memory:", StringComparison.Ordinal)).Distinct().Take(8))
                text.AppendLine(line);
            text.AppendLine();
            text.AppendLine("[settings]");
            foreach (var key in new[] { "resolution", "window", "upscaleType", "dlssMode", "frameGeneration", "presentMode", "fpsLimit", "memoryMode", "nativeRt", "hdr", "pipelines" })
                if (settings.Values.ContainsKey(key)) text.AppendLine(key + ": " + settings[key]);
            text.AppendLine();
            text.AppendLine("[frames]");
            text.AppendLine(FrameSummary(Path.Combine(folder, "frames.txt")));
            text.AppendLine();
            text.AppendLine("[memory]");
            text.AppendLine(MemorySummary(Path.Combine(folder, "session.log")));
            var report = Path.Combine(folder, "report.txt");
            File.WriteAllText(report, text.ToString(), new UTF8Encoding(false));
            return report;
        }

        static List<string> ReadLines(string path)
        {
            try
            {
                if (!File.Exists(path)) return new List<string>();
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var lines = new List<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null) lines.Add(line.Trim());
                    return lines;
                }
            }
            catch (IOException) { return new List<string>(); }
        }

        static string FrameSummary(string path)
        {
            var all = new List<double>();
            foreach (var line in ReadLines(path))
            {
                long micros;
                if (long.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out micros)) all.Add(micros / 1000.0);
            }
            double elapsed = 0;
            int start = all.Count;
            for (int index = 0; index < all.Count; ++index)
            {
                elapsed += all[index];
                if (elapsed >= SkipSeconds * 1000) { start = index + 1; break; }
            }
            var times = all.Skip(start).ToList();
            if (times.Count < 60) return "not enough frames (play at least a minute)";
            var ordered = times.OrderBy(t => t).ToList();
            double seconds = times.Sum() / 1000.0, minutes = seconds / 60.0;
            var worst = ordered.Skip((int)(ordered.Count * 0.99)).ToList();
            var lines = new StringBuilder();
            lines.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} frames over {1:0} s (first {2:0} s left out), average {3:0.0} fps", times.Count, seconds, SkipSeconds, times.Count / seconds));
            lines.AppendLine(string.Format(CultureInfo.InvariantCulture, "frame time median {0:0.00} ms, 99th percentile {1:0.0} ms, worst {2:0} ms, 1% low {3:0.0} fps",
                ordered[ordered.Count / 2], ordered[(int)(ordered.Count * 0.99)], ordered[ordered.Count - 1], 1000.0 / worst.Average()));
            lines.AppendLine(string.Format(CultureInfo.InvariantCulture, "frames within 14.5-19 ms: {0:0.0}%", 100.0 * times.Count(t => t >= 14.5 && t <= 19) / times.Count));
            foreach (var limit in new[] { 25, 34, 50, 100 })
            {
                var count = times.Count(t => t > limit);
                lines.AppendLine(string.Format(CultureInfo.InvariantCulture, "frames over {0} ms: {1} ({2:0.0} per minute)", limit, count, count / minutes));
            }
            // Where the late frames were: a 10 s window per line with any frame over 25 ms.
            lines.Append("late frames (over 25 ms) by 10 s window:");
            double clock = 0;
            var windows = new SortedDictionary<int, int>();
            foreach (var t in all)
            {
                clock += t;
                if (t > 25) { var window = (int)(clock / 10000); int count; windows.TryGetValue(window, out count); windows[window] = count + 1; }
            }
            foreach (var pair in windows) lines.Append(string.Format(CultureInfo.InvariantCulture, " {0}s:{1}", pair.Key * 10, pair.Value));
            return lines.ToString();
        }

        static string MemorySummary(string path)
        {
            var pattern = new Regex(@"\[kyty-memory\] private (\d+) MiB working set (\d+) MiB video (\d+) of (\d+) MiB host-visible (\d+) MiB");
            var samples = ReadLines(path).Select(l => pattern.Match(l)).Where(m => m.Success)
                .Select(m => Enumerable.Range(1, 5).Select(i => long.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray()).ToList();
            if (samples.Count == 0) return "no memory figures";
            var first = samples[0];
            Func<int, long> peak = i => samples.Max(s => s[i]);
            return string.Format(CultureInfo.InvariantCulture,
                "MiB, first / peak: private {0} / {1}, working set {2} / {3}, video {4} / {5} of {6}, host-visible {7} / {8}",
                first[0], peak(0), first[1], peak(1), first[2], peak(2), peak(3), first[4], peak(4));
        }
    }
}
