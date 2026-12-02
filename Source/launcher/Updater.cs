// Updates for release packages: the launcher asks GitHub for the latest PlayroomNative release, downloads its Windows
// package (checked against the SHA-256 GitHub publishes for it) and installs it over this folder once the launcher has
// closed: saves, trophies, settings and the converted game (Output) are not touched. The launcher then starts again with
// --updated and refreshes the converted game. Not offered in a source build or when RecompLauncher manages the game
// (it updates it itself). License: GPL-2.0-only (see LICENSE).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PlayroomNative
{
    sealed class ReleaseInfo
    {
        public string Tag = "", ZipName = "", ZipUrl = "", Sha256 = "", Page = "";
        public long Size;
    }

    static class Updater
    {
        const string Repository = "KakaoXI/PlayroomNative";
        const string DownloadPrefix = "https://github.com/" + Repository + "/releases/download/";

        // The version of this package ("v0.3.1-preview"), from the first line of its README.txt; null in a source build.
        public static string Current()
        {
            try
            {
                var readme = Path.Combine(Game.Root, "README.txt");
                if (!File.Exists(readme)) return null;
                var parts = (File.ReadLines(readme).FirstOrDefault() ?? "").Split(' ');
                return parts.Length > 1 && parts[0] == "PlayroomNative" && parts[1].StartsWith("v", StringComparison.Ordinal) ? parts[1] : null;
            }
            catch (Exception) { return null; }
        }

        public static bool ManagedByRecompLauncher
        {
            get { return !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE")); }
        }

        // Updates can be installed here: a release package not managed by RecompLauncher.
        public static bool Available { get { return Current() != null && !ManagedByRecompLauncher && NativePrepare.Available; } }

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "PlayroomNative-launcher";
            request.Accept = "application/vnd.github+json";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            return request;
        }

        public static ReleaseInfo Latest()
        {
            string text;
            using (var response = Request("https://api.github.com/repos/" + Repository + "/releases/latest").GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                text = reader.ReadToEnd();
            var release = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(text);
            var info = new ReleaseInfo { Tag = System.Convert.ToString(release["tag_name"]), Page = System.Convert.ToString(release["html_url"]) };
            foreach (Dictionary<string, object> asset in (System.Collections.ArrayList)release["assets"])
            {
                var name = System.Convert.ToString(asset["name"]);
                if (!name.EndsWith("-Windows-x64.zip", StringComparison.OrdinalIgnoreCase)) continue;
                info.ZipName = name;
                info.ZipUrl = System.Convert.ToString(asset["browser_download_url"]);
                info.Size = System.Convert.ToInt64(asset["size"], CultureInfo.InvariantCulture);
                object digest;
                if (asset.TryGetValue("digest", out digest) && digest != null && System.Convert.ToString(digest).StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    info.Sha256 = System.Convert.ToString(digest).Substring(7).ToLowerInvariant();
            }
            return info;
        }

        // v0.3.10 is newer than v0.3.9; a suffix such as -preview does not count.
        public static bool Newer(string candidate, string current)
        {
            var a = Numbers(candidate);
            var b = Numbers(current);
            for (int index = 0; index < Math.Max(a.Count, b.Count); ++index)
            {
                var x = index < a.Count ? a[index] : 0;
                var y = index < b.Count ? b[index] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        static List<int> Numbers(string version)
        {
            var core = (version ?? "").TrimStart('v', 'V').Split('-')[0];
            var numbers = new List<int>();
            foreach (var part in core.Split('.'))
            {
                int value;
                numbers.Add(int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value) ? value : 0);
            }
            return numbers;
        }

        // Downloads the package into %TEMP%\PlayroomNative-update and checks it; returns its path.
        public static string Download(ReleaseInfo release, Action<int> percent)
        {
            if (!release.ZipUrl.StartsWith(DownloadPrefix, StringComparison.Ordinal) || release.ZipName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("unexpected download address " + release.ZipUrl);
            var folder = Path.Combine(Path.GetTempPath(), "PlayroomNative-update");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, release.ZipName);
            var partial = target + ".part";
            using (var sha = SHA256.Create())
            {
                using (var response = Request(release.ZipUrl).GetResponse())
                using (var input = response.GetResponseStream())
                using (var output = File.Create(partial))
                {
                    var buffer = new byte[1 << 16];
                    long done = 0;
                    int read, shown = -1;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        sha.TransformBlock(buffer, 0, read, null, 0);
                        done += read;
                        var now = release.Size > 0 ? (int)(done * 100 / release.Size) : 0;
                        if (now != shown) { shown = now; percent(now); }
                    }
                    if (release.Size > 0 && done != release.Size) throw new InvalidDataException("the download stopped early");
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                var hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                if (release.Sha256.Length != 0 && hash != release.Sha256)
                {
                    File.Delete(partial);
                    throw new InvalidDataException("the download does not match GitHub's SHA-256");
                }
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(partial, target);
            return target;
        }

        // Starts a hidden PowerShell that waits for this launcher to close, installs the package over this folder and
        // starts the launcher again. The caller closes the launcher right after.
        public static void Install(string zip)
        {
            var folder = Path.Combine(Path.GetTempPath(), "PlayroomNative-update");
            Directory.CreateDirectory(folder);
            var script = Path.Combine(folder, "install-update.ps1");
            File.WriteAllText(script, @"param([int]$LauncherId, [string]$Zip, [string]$Root)
$ErrorActionPreference = 'Stop'
try { Wait-Process -Id $LauncherId -Timeout 120 } catch { }
$work = Join-Path ([IO.Path]::GetTempPath()) 'PlayroomNative-update\extracted'
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
Expand-Archive -LiteralPath $Zip -DestinationPath $work -Force
$package = Get-ChildItem -LiteralPath $work -Directory | Select-Object -First 1
if (-not $package -or -not (Test-Path -LiteralPath (Join-Path $package.FullName 'PlayroomNative.exe'))) { throw 'not a PlayroomNative package' }
# Saves, trophies and the converted game live in Output; the settings stay as they are. robocopy matches /XD paths
# against the package (the source), and any _sd_mem or _trophy folder is left out as well.
& robocopy.exe $package.FullName $Root /E /R:3 /W:1 /XD (Join-Path $package.FullName 'Output') _sd_mem _trophy /XF PlayroomNative.settings.json /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw ""copying the update failed (robocopy $LASTEXITCODE)"" }
Remove-Item -LiteralPath $work -Recurse -Force
Remove-Item -LiteralPath $Zip -Force
Start-Process -FilePath (Join-Path $Root 'PlayroomNative.exe') -ArgumentList '--updated' -WorkingDirectory $Root
", new UTF8Encoding(true));
            var arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" -LauncherId " +
                            Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + " -Zip \"" + zip + "\" -Root \"" + Game.Root + "\"";
            Process.Start(new ProcessStartInfo("powershell.exe", arguments) { UseShellExecute = false, CreateNoWindow = true });
        }
    }
}
