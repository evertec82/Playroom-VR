// NVIDIA's development nvngx_dlss.dll draws "DLSS SDK - DO NOT DISTRIBUTE" over the game (DlssProfiles.DevelopmentDll).
// When Play finds one, the player can swap it for NVIDIA's release DLL, downloaded from NVIDIA's own GitHub repository:
// it must carry a valid NVIDIA Authenticode signature and no watermark, and the development DLL is kept beside it as
// nvngx_dlss.development.dll. Nothing of NVIDIA's is shipped or changed. License: GPL-2.0-only (see LICENSE).
using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Windows.Forms;

namespace PlayroomNative
{
    static class DlssFix
    {
        const string ReleaseUrl = "https://raw.githubusercontent.com/NVIDIA/DLSS/main/lib/Windows_x86_64/rel/nvngx_dlss.dll";

        // Asks, downloads with a progress window and tells how it went. Does nothing for a release DLL.
        public static void Offer(IWin32Window owner, string folder)
        {
            if (!DlssProfiles.DevelopmentDll(folder)) return;
            if (MessageBox.Show(owner, L.S("dlss.devdll"), "PlayroomNative", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var dialog = new Form
            {
                Text = "NVIDIA DLSS", FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, TopMost = owner == null,
                StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
                ClientSize = new Size(460, 70), Font = new Font("Segoe UI", 9.5f)
            };
            var bar = new ProgressBar { Maximum = 100 };
            bar.SetBounds(14, 14, 432, 22);
            dialog.Controls.Add(bar);
            string failure = null;
            dialog.Shown += delegate
            {
                new Thread(() =>
                {
                    try { Replace(folder, percent => dialog.BeginInvoke((MethodInvoker)delegate { bar.Value = Math.Max(0, Math.Min(100, percent)); })); }
                    catch (Exception error) { failure = error.Message; }
                    dialog.BeginInvoke((MethodInvoker)delegate { dialog.Close(); });
                }) { IsBackground = true }.Start();
            };
            if (owner != null) dialog.ShowDialog(owner); else Application.Run(dialog);
            dialog.Dispose();
            if (failure == null) MessageBox.Show(owner, L.S("dlss.fixed"), "PlayroomNative", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show(owner, L.F("dlss.fixfailed", failure), "PlayroomNative", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static void Replace(string folder, Action<int> percent)
        {
            // PLAYROOM_DLSS_URL: another source for tests (a file:// address of a release DLL).
            var configured = System.Environment.GetEnvironmentVariable("PLAYROOM_DLSS_URL");
            var url = string.IsNullOrWhiteSpace(configured) ? ReleaseUrl : configured.Trim();
            var target = Path.Combine(folder, "nvngx_dlss.dll");
            var download = target + ".download";
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = WebRequest.Create(url);
            request.Timeout = 30000;
            var http = request as HttpWebRequest;
            if (http != null) { http.UserAgent = "PlayroomNative-launcher"; http.ReadWriteTimeout = 60000; }
            using (var response = request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var output = File.Create(download))
            {
                var total = response.ContentLength;
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    done += read;
                    if (total > 0) percent((int)(done * 100 / total));
                }
            }
            try
            {
                if (new FileInfo(download).Length < 10L * 1024 * 1024) throw new InvalidDataException("the download is not a DLSS DLL");
                if (!SignedByNvidia(download)) throw new InvalidDataException("the download has no valid NVIDIA signature");
                if (DlssProfiles.ContainsWatermark(download)) throw new InvalidDataException("the download is a development DLL too");
                var kept = Path.Combine(folder, "nvngx_dlss.development.dll");
                if (File.Exists(kept)) File.Delete(kept);
                File.Move(target, kept);
                File.Move(download, target);
            }
            finally { if (File.Exists(download)) File.Delete(download); }
        }

        static bool SignedByNvidia(string path)
        {
            if (WinTrust.Verify(path) != 0) return false;
            try { return X509Certificate.CreateFromSignedFile(path).Subject.IndexOf("O=NVIDIA Corporation", StringComparison.OrdinalIgnoreCase) >= 0; }
            catch (System.Security.Cryptography.CryptographicException) { return false; }
        }

        static class WinTrust
        {
            static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            sealed class FileInfo
            {
                public uint Size = (uint)Marshal.SizeOf(typeof(FileInfo));
                public string Path;
                public IntPtr File = IntPtr.Zero;
                public IntPtr KnownSubject = IntPtr.Zero;
            }

            [StructLayout(LayoutKind.Sequential)]
            sealed class Data
            {
                public uint Size = (uint)Marshal.SizeOf(typeof(Data));
                public IntPtr PolicyCallbackData = IntPtr.Zero;
                public IntPtr SipClientData = IntPtr.Zero;
                public uint UiChoice = 2;            // WTD_UI_NONE
                public uint RevocationChecks = 0;    // WTD_REVOKE_NONE
                public uint UnionChoice = 1;         // WTD_CHOICE_FILE
                public IntPtr FileInfo;
                public uint StateAction = 0;
                public IntPtr StateData = IntPtr.Zero;
                public IntPtr UrlReference = IntPtr.Zero;
                public uint ProviderFlags = 0x1000;  // WTD_CACHE_ONLY_URL_RETRIEVAL
                public uint UiContext = 0;
                public IntPtr SignatureSettings = IntPtr.Zero;
            }

            [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
            static extern int WinVerifyTrust(IntPtr window, [MarshalAs(UnmanagedType.LPStruct)] Guid action, Data data);

            public static int Verify(string path)
            {
                var file = new FileInfo { Path = path };
                var pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
                try
                {
                    Marshal.StructureToPtr(file, pointer, false);
                    return WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, new Data { FileInfo = pointer });
                }
                finally
                {
                    Marshal.DestroyStructure(pointer, typeof(FileInfo));
                    Marshal.FreeHGlobal(pointer);
                }
            }
        }
    }
}
