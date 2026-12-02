// A small progress window for a conversion that starts without the launcher window: RecompLauncher starts the game
// with --play, and after an update the game is converted again first (NativePrepare.RuntimeChanged). Progress also goes
// to the console as "progress <fraction> <text>" lines. License: GPL-2.0-only (see LICENSE).
using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace PlayroomNative
{
    static class ConvertWindow
    {
        public static int Run(string dump)
        {
            int code = 1;
            var form = new Form
            {
                Text = L.S("convert.title"), FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, TopMost = true,
                StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(480, 92), Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(22, 26, 46), ForeColor = Color.White
            };
            var bar = new ProgressBar { Maximum = 1000 };
            bar.SetBounds(14, 14, 452, 22);
            var line = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Color.White };
            line.SetBounds(14, 46, 452, 38);
            form.Controls.AddRange(new Control[] { bar, line });
            form.Shown += delegate
            {
                new Thread(() =>
                {
                    try
                    {
                        code = NativePrepare.Run(dump, (fraction, text) =>
                        {
                            Console.WriteLine("progress " + fraction.ToString("0.00", CultureInfo.InvariantCulture) + " " + text);
                            form.BeginInvoke((MethodInvoker)delegate
                            {
                                bar.Value = (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * 1000);
                                line.Text = text;
                            });
                        }, Console.WriteLine);
                    }
                    catch (Exception error) { Console.Error.WriteLine("The conversion failed: " + error.Message); code = 1; }
                    form.BeginInvoke((MethodInvoker)delegate { form.Close(); });
                }) { IsBackground = true }.Start();
            };
            Application.Run(form);
            form.Dispose();
            return code;
        }
    }
}
