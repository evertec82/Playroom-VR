// Conversion of the player's dump with the prebuilt runtime of a release package (runtime\ beside PlayroomNative.exe):
// the same steps as Tools\build_anykyty_game.ps1, without Python or a compiler. The dump is only read.
//
// A dump can be:
//   - a folder with eboot.bin, sce_module\, sce_sys\ and the game data (the data folders are linked into app0\);
//   - a single .zar archive (ZArchive) of that folder: eboot.bin, sce_module\ and sce_sys\ are copied out of it with
//     runtime\zarextract.exe and the archive itself is placed beside app0\ as app0.zar, which AnyKyty reads directly;
//   - a folder with eboot.bin, sce_module\ and sce_sys\ loose and a .zar holding the rest of the data.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PlayroomNative
{
    // Where the files of a dump come from.
    sealed class DumpSource
    {
        public string Loose;   // folder whose files and data folders are used directly (null: everything is in Zar)
        public string Zar;     // archive with the game data, placed as app0.zar (null for a plain folder)
        public string Files;   // folder holding eboot.bin, sce_module\ and sce_sys\ (Loose, or what was copied from Zar)

        public static string ZarTool
        {
            get
            {
                var packaged = Path.Combine(NativePrepare.RuntimeDir, "zarextract.exe");
                return File.Exists(packaged) ? packaged : Path.Combine(Game.Root, "Build", "anykyty", "zarextract.exe");
            }
        }

        // Works out the source of the chosen path. Throws RefusedException with a reason a player can act on.
        public static DumpSource Find(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) throw new RefusedException("No dump chosen.");
            input = Path.GetFullPath(input.Trim().Trim('"'));
            var source = new DumpSource();
            if (File.Exists(input))
            {
                if (!input.EndsWith(".zar", StringComparison.OrdinalIgnoreCase)) throw new RefusedException("Choose your dump folder or its .zar archive.");
                source.Zar = input;
                return source;
            }
            if (!Directory.Exists(input)) throw new RefusedException("The folder does not exist.");
            var archives = Directory.GetFiles(input, "*.zar");
            if (archives.Length > 1)
                source.Zar = archives.FirstOrDefault(a => Path.GetFileName(a).Equals("app0.zar", StringComparison.OrdinalIgnoreCase));
            else if (archives.Length == 1) source.Zar = archives[0];
            if (archives.Length > 1 && source.Zar == null) throw new RefusedException("More than one .zar archive in this folder: choose the archive itself.");
            if (File.Exists(Path.Combine(input, "eboot.bin"))) source.Loose = input;
            if (source.Loose == null && source.Zar == null) throw new RefusedException("No eboot.bin and no .zar archive in this folder.");
            if (source.Loose != null && Directory.Exists(Path.Combine(input, "sce_sys"))) source.Files = input;
            return source;
        }

        static string RunTool(string arguments, out int exitCode)
        {
            var tool = ZarTool;
            if (!File.Exists(tool)) throw new RefusedException(".zar archives need runtime\\zarextract.exe from the release package.");
            var info = new ProcessStartInfo(tool, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            using (var process = Process.Start(info))
            {
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                exitCode = process.ExitCode;
                return output;
            }
        }

        static string Quote(string value) { return "\"" + value.TrimEnd('\\') + "\""; }

        // The archive must hold the game's files at its top, as the dump folder does (AnyKyty reads it as app0).
        void CheckArchiveLayout()
        {
            int code;
            var top = RunTool("list " + Quote(Zar), out code);
            if (code == 2) throw new RefusedException(Path.GetFileName(Zar) + " is not a readable .zar archive.");
            var names = top.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(new[] { ' ' }, 3)).Where(p => p.Length >= 2).ToList();
            if (names.Any(p => p[0] == "file" && p[1].Equals("eboot.bin", StringComparison.OrdinalIgnoreCase))) return;
            if (Loose != null) return;   // eboot.bin is loose beside a data-only archive
            var folders = names.Where(p => p[0] == "dir").Select(p => p[1]).ToList();
            throw new RefusedException(folders.Count == 1
                ? "The archive keeps the game inside a folder (" + folders[0] + "): pack the contents of the dump folder, with eboot.bin at the top."
                : "No eboot.bin at the top of the archive.");
        }

        // Copies eboot.bin, sce_module\, sce_sys\ and the small top-level files out of the archive into folder.
        public void Extract(string folder, Action<string> log)
        {
            CheckArchiveLayout();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);   // a work folder of ours, never the dump
            Directory.CreateDirectory(folder);
            int code;
            var output = RunTool("extract " + Quote(Zar) + " " + Quote(folder) + " eboot.bin sce_sys sce_module", out code);
            if (code == 2) throw new RefusedException("Cannot read the .zar archive: " + output.Trim());
            output = RunTool("rootfiles " + Quote(Zar) + " " + Quote(folder) + " " + (64L * 1024 * 1024).ToString(CultureInfo.InvariantCulture), out code);
            if (code == 2) throw new RefusedException("Cannot read the .zar archive: " + output.Trim());
            if (!File.Exists(Path.Combine(folder, "eboot.bin")) || !Directory.Exists(Path.Combine(folder, "sce_sys")))
                throw new RefusedException("The archive has no eboot.bin or sce_sys at its top.");
            Files = folder;
            log("copied eboot.bin, sce_module and sce_sys out of " + Path.GetFileName(Zar));
        }

        // Reads sce_sys\param.json of an archive into a temporary folder, for the quick check of the window.
        public string ParamJsonFromArchive()
        {
            CheckArchiveLayout();
            var folder = Path.Combine(Path.GetTempPath(), "playroomnative-check");
            Directory.CreateDirectory(folder);
            int code;
            RunTool("extract " + Quote(Zar) + " " + Quote(folder) + " sce_sys/param.json", out code);
            return Path.Combine(folder, "sce_sys", "param.json");
        }
    }

    static class NativePrepare
    {
        public static string RuntimeDir { get { return Path.Combine(Game.Root, "runtime"); } }
        public static bool Available { get { return File.Exists(Path.Combine(RuntimeDir, "relinker.exe")); } }

        // The runtime a converted game was made with, written beside it (Output\anykyty\PlayroomNative.runtime). An
        // update of the package (from this launcher, RecompLauncher or by hand) leaves the converted game, and with it
        // the engine libraries it runs, as they were; a different runtime makes Play convert the game again first, so
        // the game never runs an earlier version's engine. Conversions made before this stamp existed count as different.
        static string StampPath { get { return Path.Combine(Game.GameDir, "PlayroomNative.runtime"); } }

        public static string RuntimeFingerprint()
        {
            var text = new StringBuilder(Updater.Current() ?? "source");
            foreach (var name in new[] { "relinker.exe", Path.Combine("patches", "PPSA01325.toml") })
            {
                var file = new FileInfo(Path.Combine(RuntimeDir, name));
                text.Append(' ').Append(file.Exists ? file.Length : -1);
            }
            long total = 0;
            int count = 0;
            var libs = new DirectoryInfo(Path.Combine(RuntimeDir, "libs"));
            if (libs.Exists) foreach (var file in libs.GetFiles()) { total += file.Length; ++count; }
            text.Append(' ').Append(count).Append('/').Append(total);
            return text.ToString();
        }

        public static bool RuntimeChanged
        {
            get
            {
                if (!Available || !Game.Converted) return false;
                try { return !File.Exists(StampPath) || File.ReadAllText(StampPath).Trim() != RuntimeFingerprint(); }
                catch (IOException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern byte CreateSymbolicLink(string link, string target, int flags);

        // report(fraction, text) prints one "progress" line; log(text) any other line. Returns 0 when it worked.
        public static int Run(string dump, Action<double, string> report, Action<string> log)
        {
            FileStream conversionLock = null;
            try
            {
                conversionLock = OpenConversionLock();
                report(0.02, "Checking your dump");
                var source = DumpSource.Find(dump);
                if (source.Files == null)
                {
                    report(0.03, "Reading eboot.bin, sce_module and sce_sys from the .zar archive");
                    source.Extract(Path.Combine(Game.Root, "Build", "zar-files"), log);
                }
                var problem = Game.CheckParamJson(Path.Combine(source.Files, "sce_sys", "param.json"));
                if (problem != null) { log(problem); return 1; }
                var files = source.Files;
                var work = Path.Combine(Game.Root, "Build", "elf-input");
                Directory.CreateDirectory(Path.Combine(work, "sce_module"));
                var output = Game.GameDir;
                Directory.CreateDirectory(Path.Combine(output, "libs"));

                report(0.05, "Unwrapping eboot.bin");
                var eboot = Path.Combine(work, "eboot.elf");
                log("wrote eboot.elf, " + UnwrapOrCopyElf(Path.Combine(files, "eboot.bin"), eboot) + " bytes");
                report(0.15, "Unwrapping the game's bundled modules");
                foreach (var old in Directory.GetFiles(Path.Combine(work, "sce_module"), "*.prx")) File.Delete(old);
                var modules = Path.Combine(files, "sce_module");
                if (Directory.Exists(modules))
                    foreach (var prx in Directory.GetFiles(modules, "*.prx"))
                        log("wrote " + Path.GetFileName(prx) + ", " + UnwrapOrCopyElf(prx, Path.Combine(work, "sce_module", Path.GetFileName(prx))) + " bytes");
                report(0.20, "Preparing the game code for the patches");
                log(SelfUnwrap.PrepareEboot(eboot));

                report(0.25, "Relinking the game for Windows (a few minutes)");
                Directory.CreateDirectory(Game.LogDir);
                RelinkGame(Path.Combine(RuntimeDir, "relinker.exe"), eboot,
                    Path.Combine(RuntimeDir, "patches", "PPSA01325.toml"), Game.Exe,
                    Path.Combine(Game.LogDir, "relink_anykyty.log"), log,
                    seconds => report(Math.Min(0.75, 0.25 + seconds / 600), "Relinking the game for Windows (a few minutes)"));

                report(0.80, "Copying the system libraries");
                int copied = 0;
                foreach (var file in Directory.GetFiles(Path.Combine(RuntimeDir, "libs")))
                    if (CopyIfChanged(file, Path.Combine(output, "libs", Path.GetFileName(file)))) copied++;
                log(copied + " library files updated");

                report(0.86, "Linking the game data from your dump");
                var app0 = Path.Combine(output, "app0");
                Directory.CreateDirectory(app0);
                File.Copy(Path.Combine(files, "eboot.bin"), Path.Combine(app0, "eboot.bin"), true);
                CopyTree(Path.Combine(files, "sce_sys"), Path.Combine(app0, "sce_sys"));
                var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (source.Loose != null)
                    foreach (var directory in Directory.GetDirectories(source.Loose))
                    {
                        var name = Path.GetFileName(directory);
                        if (name.Equals("sce_sys", StringComparison.OrdinalIgnoreCase) || name.Equals("sce_module", StringComparison.OrdinalIgnoreCase)) continue;
                        Junction(Path.Combine(app0, name), directory);
                        wanted.Add(name);
                    }
                // Links left from an earlier dump that is no longer used go away (only the links, never their targets).
                foreach (var directory in Directory.GetDirectories(app0))
                    if (IsLink(directory) && !wanted.Contains(Path.GetFileName(directory))) Directory.Delete(directory, false);
                foreach (var file in Directory.GetFiles(files))
                {
                    var name = Path.GetFileName(file);
                    if (!name.Equals("eboot.bin", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".zar", StringComparison.OrdinalIgnoreCase) && new FileInfo(file).Length < 64L * 1024 * 1024)
                        File.Copy(file, Path.Combine(app0, name), true);
                }
                var archive = Path.Combine(output, "app0.zar");
                if (source.Zar != null)
                {
                    report(0.90, "Placing your .zar archive beside the game");
                    PlaceArchive(source.Zar, archive, log);
                }
                else if (File.Exists(archive)) File.Delete(archive);   // a link or copy made for an earlier .zar dump

                report(0.95, "Fonts and keyboard/mouse profile");
                File.Copy(Path.Combine(RuntimeDir, "input", Game.InputProfile), Path.Combine(output, Game.InputProfile), true);
                var fonts = Path.Combine(output, "anyps5-fonts");
                Directory.CreateDirectory(fonts);
                foreach (var font in Directory.GetFiles(Path.Combine(RuntimeDir, "fonts"), "*.ttf")) CopyIfChanged(font, Path.Combine(fonts, Path.GetFileName(font)));
                if (!File.Exists(Game.Exe)) { log("The relinker did not write AstroPlayroom.exe."); return 1; }
                File.WriteAllText(StampPath, RuntimeFingerprint(), new UTF8Encoding(false));
                report(1.0, "Ready");
                return 0;
            }
            catch (RefusedException error) { log("Your dump was refused: " + error.Message); return 1; }
            catch (Exception error) { log("The conversion failed: " + error.Message); return 1; }
            finally { if (conversionLock != null) conversionLock.Dispose(); }
        }

        public static FileStream OpenConversionLock()
        {
            var build = Path.Combine(Game.Root, "Build");
            Directory.CreateDirectory(build);
            try { return File.Open(Path.Combine(build, "conversion.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException error)
            {
                if ((error.HResult & 0xffff) != 32) throw;
                throw new InvalidOperationException("Another launcher is preparing this game. Wait for it to finish and try again.", error);
            }
        }

        static long UnwrapOrCopyElf(string input, string output)
        {
            using (var stream = File.OpenRead(input))
            {
                if (stream.ReadByte() == 0x7f && stream.ReadByte() == 'E' && stream.ReadByte() == 'L' && stream.ReadByte() == 'F')
                {
                    File.Copy(input, output, true);
                    return stream.Length;
                }
            }
            return SelfUnwrap.Unwrap(input, output);
        }

        public static void RelinkGame(string relinker, string eboot, string patches, string output, string logPath,
            Action<string> log, Action<double> report)
        {
            var relink = new ProcessStartInfo(relinker,
                "--windows --registry --patches \"" + patches + "\" --to-intel \"" + eboot + "\" \"" + output + "\"");
            relink.UseShellExecute = false;
            relink.RedirectStandardOutput = true;
            relink.RedirectStandardError = true;
            relink.CreateNoWindow = true;
            relink.EnvironmentVariables["PATH"] = Path.Combine(RuntimeDir, "libs") + Path.PathSeparator +
                Path.Combine(Game.GameDir, "libs") + Path.PathSeparator + relink.EnvironmentVariables["PATH"];
            using (var relinkLog = new StreamWriter(logPath, false))
            using (var process = Process.Start(relink))
            {
                var gate = new object();
                DataReceivedEventHandler sink = (sender, e) =>
                {
                    if (e.Data == null) return;
                    lock (gate)
                    {
                        relinkLog.WriteLine(e.Data);
                        if (log != null && (e.Data.StartsWith("Patch:") || e.Data.StartsWith("error") || e.Data.Contains("FAIL"))) log(e.Data);
                    }
                };
                process.OutputDataReceived += sink;
                process.ErrorDataReceived += sink;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var started = Stopwatch.StartNew();
                while (!process.WaitForExit(15000))
                    if (report != null) report(started.Elapsed.TotalSeconds);
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("The relinker stopped with code " + process.ExitCode + ". See " + logPath);
            }
        }

        static bool IsLink(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }

        // AnyKyty reads Output\anykyty\app0.zar. The player's archive is not moved: a hard link when it is on the same
        // drive, else a symbolic link (allowed without administrator rights in Windows' developer mode), else a copy.
        static void PlaceArchive(string zar, string target, Action<string> log)
        {
            if (File.Exists(target))
            {
                if (string.Equals(Path.GetFullPath(zar), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
                File.Delete(target);   // our earlier link or copy; the player's archive itself is elsewhere
            }
            if (CreateHardLink(target, zar, IntPtr.Zero)) { log("app0.zar: hard link to " + zar); return; }
            if (CreateSymbolicLink(target, zar, 0x2) != 0 && File.Exists(target)) { log("app0.zar: symbolic link to " + zar); return; }
            var size = new FileInfo(zar).Length;
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target))).AvailableFreeSpace;
            if (free < size + 1024L * 1024 * 1024)
                throw new RefusedException("The .zar archive is on another drive and cannot be linked, and a copy (" + (size >> 30) +
                    " GB) does not fit. Put PlayroomNative on the same drive as the archive, or turn on Windows' developer mode.");
            log("app0.zar: the archive is on another drive; copying it (" + (size >> 30) + " GB). Putting PlayroomNative on the same drive avoids the copy.");
            File.Copy(zar, target, true);
        }

        static bool CopyIfChanged(string source, string target)
        {
            var from = new FileInfo(source);
            var to = new FileInfo(target);
            if (to.Exists && to.Length == from.Length && to.LastWriteTimeUtc == from.LastWriteTimeUtc) return false;
            File.Copy(source, target, true);
            File.SetLastWriteTimeUtc(target, from.LastWriteTimeUtc);
            return true;
        }

        static void CopyTree(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            foreach (var directory in Directory.GetDirectories(source)) CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }

        // A directory junction to a data folder of the dump (no copy, no administrator rights). An old junction is
        // replaced, so a dump that moved is followed; a real folder in its place is left alone.
        static void Junction(string link, string target)
        {
            if (Directory.Exists(link))
            {
                if (!IsLink(link)) return;
                Directory.Delete(link, false);   // removes the junction only, never the dump's files
            }
            var info = new ProcessStartInfo("cmd.exe", "/d /c mklink /J \"" + link + "\" \"" + target + "\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            using (var process = Process.Start(info))
            {
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new IOException("cannot link " + link + " to " + target);
            }
        }
    }
}
