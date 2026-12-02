// Trophy notices over the game: the launcher watches AnyKyty's trophy record while the game runs and shows each new
// trophy in a small window in the top right corner of the game, with the trophy's own icon from the player's game, a
// cup in the trophy's grade colour and its name in the launcher's language. The window never takes the focus.
// License: GPL-2.0-only (see LICENSE).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PlayroomNative
{
    sealed class TrophyWatcher : IDisposable
    {
        readonly Settings settings;
        readonly Timer timer = new Timer { Interval = 1000 };
        readonly Queue<TrophyEntry> waiting = new Queue<TrophyEntry>();
        HashSet<int> known;
        DateTime seen;
        TrophyBook book;
        TrophyToast shown;

        public TrophyWatcher(Settings settings)
        {
            this.settings = settings;
            timer.Tick += delegate { Poll(); };
        }

        public void Start()
        {
            var record = TrophyBook.RecordPath();
            known = new HashSet<int>(TrophyBook.ReadUnlocks(record).Keys);
            seen = record != null ? File.GetLastWriteTimeUtc(record) : DateTime.MinValue;
            timer.Start();
        }

        void Poll()
        {
            try
            {
                var record = TrophyBook.RecordPath();
                if (record == null) return;
                var stamp = File.GetLastWriteTimeUtc(record);
                if (stamp == seen) return;
                seen = stamp;
                var fresh = TrophyBook.ReadUnlocks(record).Keys.Where(id => !known.Contains(id)).OrderBy(id => id == 0 ? 1 : 0).ToList();
                if (fresh.Count == 0) return;
                if (book == null) book = TrophyBook.Load(settings["dumpDir"], L.Code);
                foreach (var id in fresh)
                {
                    known.Add(id);
                    var entry = book != null ? book.Find(id) : null;
                    waiting.Enqueue(entry ?? new TrophyEntry { Id = id });
                }
                ShowNext();
            }
            catch (Exception) { }   // a record being written; the next tick reads it again
        }

        public void Show(TrophyEntry entry)
        {
            if (book == null) book = TrophyBook.Load(settings["dumpDir"], L.Code);
            waiting.Enqueue(entry);
            ShowNext();
        }

        void ShowNext()
        {
            if (shown != null || waiting.Count == 0) return;
            var entry = waiting.Dequeue();
            Image icon = null;
            try { if (book != null) icon = book.LoadIcon(entry.Id); } catch (Exception) { }
            shown = new TrophyToast(entry, icon, GameWindow());
            shown.FormClosed += delegate { shown = null; ShowNext(); };
            shown.Appear();
        }

        // The game's own window (AstroPlayroom.exe or a DLSS copy of it), when it has one.
        static IntPtr GameWindow()
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (process.ProcessName.StartsWith("AstroPlayroom", StringComparison.OrdinalIgnoreCase) && process.MainWindowHandle != IntPtr.Zero)
                        return process.MainWindowHandle;
                }
                catch (Exception) { }
                finally { process.Dispose(); }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            timer.Stop();
            timer.Dispose();
            if (shown != null && !shown.IsDisposed) shown.Close();
        }
    }

    sealed class TrophyToast : Form
    {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        struct Rect { public int Left, Top, Right, Bottom; }

        static readonly IntPtr TopMostWindow = new IntPtr(-1);
        const uint NoSize = 0x1, NoMove = 0x2, NoActivate = 0x10, ShowWindowFlag = 0x40;
        static readonly TimeSpan In = TimeSpan.FromMilliseconds(260), Hold = TimeSpan.FromSeconds(5.5), Out = TimeSpan.FromMilliseconds(320);

        readonly TrophyEntry entry;
        readonly Image icon;
        readonly IntPtr game;
        readonly Timer animation = new Timer { Interval = 15 };
        readonly float scale;
        DateTime started;
        Point home;

        public TrophyToast(TrophyEntry entry, Image icon, IntPtr game)
        {
            this.entry = entry;
            this.icon = icon;
            this.game = game;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(24, 27, 38);
            DoubleBuffered = true;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            Size = new Size((int)(430 * scale), (int)(92 * scale));
            Opacity = 0;
            using (var path = Rounded(new Rectangle(Point.Empty, Size), (int)(14 * scale))) Region = new Region(path);
            animation.Tick += delegate { Step(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;   // no activation, tool window, topmost
                return parameters;
            }
        }

        public void Appear()
        {
            // The top right corner of the game, or of the screen when its window is hidden or not found.
            Rectangle area;
            Rect rect;
            if (game != IntPtr.Zero && !IsIconic(game) && GetWindowRect(game, out rect) && rect.Right - rect.Left > 200)
                area = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            else
                area = Screen.FromPoint(Cursor.Position).Bounds;
            var margin = (int)(28 * scale);
            home = new Point(area.Right - Width - margin, area.Top + margin);
            Location = new Point(home.X + (int)(40 * scale), home.Y);
            Show();
            SetWindowPos(Handle, TopMostWindow, 0, 0, 0, 0, NoSize | NoMove | NoActivate | ShowWindowFlag);
            started = DateTime.UtcNow;
            animation.Start();
        }

        void Step()
        {
            var elapsed = DateTime.UtcNow - started;
            if (elapsed < In)
            {
                var t = Ease(elapsed.TotalMilliseconds / In.TotalMilliseconds);
                Opacity = t * 0.97;
                Left = home.X + (int)((1 - t) * 40 * scale);
            }
            else if (elapsed < In + Hold)
            {
                Opacity = 0.97;
                Left = home.X;
            }
            else if (elapsed < In + Hold + Out)
            {
                var t = (elapsed - In - Hold).TotalMilliseconds / Out.TotalMilliseconds;
                Opacity = (1 - t) * 0.97;
            }
            else
            {
                animation.Stop();
                Close();
            }
        }

        static double Ease(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return 1 - Math.Pow(1 - t, 3);
        }

        public static Color GradeColor(char grade)
        {
            switch (grade)
            {
                case 'P': return Color.FromArgb(190, 215, 240);
                case 'G': return Color.FromArgb(240, 190, 40);
                case 'S': return Color.FromArgb(205, 210, 220);
                default: return Color.FromArgb(214, 136, 74);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var bounds = new Rectangle(Point.Empty, ClientSize);
            using (var back = new LinearGradientBrush(bounds, Color.FromArgb(36, 40, 56), Color.FromArgb(20, 22, 32), 90f)) g.FillRectangle(back, bounds);
            var grade = GradeColor(entry.Grade);
            using (var edge = new Pen(Color.FromArgb(70, grade), 1.5f * scale))
            using (var path = Rounded(new Rectangle(1, 1, Width - 3, Height - 3), (int)(13 * scale)))
                g.DrawPath(edge, path);

            int pad = (int)(14 * scale), size = (int)(64 * scale);
            var iconRect = new Rectangle(pad, (Height - size) / 2, size, size);
            using (var clip = Rounded(iconRect, (int)(10 * scale)))
            {
                if (icon != null)
                {
                    g.SetClip(clip);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(icon, iconRect);
                    g.ResetClip();
                }
                else
                {
                    using (var box = new SolidBrush(Color.FromArgb(50, 56, 76))) g.FillPath(box, clip);
                }
            }

            int x = iconRect.Right + pad;
            var cup = new RectangleF(x, pad + 1 * scale, 15 * scale, 17 * scale);
            DrawCup(g, cup, grade);
            using (var small = new Font("Segoe UI Semibold", 9.5f, GraphicsUnit.Point))
            using (var big = new Font("Segoe UI Semibold", 13f, GraphicsUnit.Point))
            using (var muted = new Font("Segoe UI", 9f, GraphicsUnit.Point))
            {
                TextRenderer.DrawText(g, L.S("toast.title"), small, new Point((int)(cup.Right + 7 * scale), (int)(pad - 1 * scale)), Color.FromArgb(225, 230, 240), TextFormatFlags.NoPrefix);
                var name = string.IsNullOrEmpty(entry.Name) ? L.S("t.hidden") : entry.Name;
                TextRenderer.DrawText(g, name, big, new Rectangle(x, (int)(pad + 22 * scale), Width - x - pad, (int)(28 * scale)), Color.White,
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, L.S("t." + entry.Grade), muted, new Point(x, (int)(pad + 50 * scale)), grade, TextFormatFlags.NoPrefix);
            }
        }

        // An original trophy cup: bowl, two handles, stem and base.
        static void DrawCup(Graphics g, RectangleF r, Color color)
        {
            using (var brush = new SolidBrush(color))
            using (var pen = new Pen(color, Math.Max(1.2f, r.Width * 0.11f)))
            {
                var bowl = new RectangleF(r.Left + r.Width * 0.18f, r.Top, r.Width * 0.64f, r.Height * 0.62f);
                using (var path = new GraphicsPath())
                {
                    path.AddLine(bowl.Left, bowl.Top, bowl.Right, bowl.Top);
                    path.AddArc(bowl.Left, bowl.Top - bowl.Height, bowl.Width, bowl.Height * 2, 0, 180);
                    path.CloseFigure();
                    g.FillPath(brush, path);
                }
                g.DrawArc(pen, r.Left, r.Top + r.Height * 0.06f, r.Width * 0.3f, r.Height * 0.32f, 90, 180);
                g.DrawArc(pen, r.Right - r.Width * 0.3f, r.Top + r.Height * 0.06f, r.Width * 0.3f, r.Height * 0.32f, 270, 180);
                g.FillRectangle(brush, r.Left + r.Width * 0.44f, bowl.Bottom - 1, r.Width * 0.12f, r.Height * 0.2f);
                g.FillRectangle(brush, r.Left + r.Width * 0.24f, r.Bottom - r.Height * 0.16f, r.Width * 0.52f, r.Height * 0.16f);
            }
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animation.Dispose();
                if (icon != null) icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
