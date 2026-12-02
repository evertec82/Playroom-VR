// PlayroomNative launcher window: a sidebar with Play, Graphics, Controls, Advanced and About, the game's own art as the
// background, full screen (F11) and five languages (Strings.cs). License: GPL-2.0-only (see LICENSE).
//
// The background is read at run time from the player's own converted game (Output\anykyty\app0\sce_sys\pic1.png or
// pic0.png) or dump (sce_sys\pic*.png); no game art is part of this program or its package. Without it, a plain
// gradient is drawn.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PlayroomNative
{
    // A double-buffered panel whose background may be transparent or translucent over the window's art.
    sealed class Pane : Panel
    {
        public Pane()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }
    }

    sealed class MainWindow : Form
    {
        static readonly Color Accent = Color.FromArgb(0, 112, 243);
        static readonly Color AccentDark = Color.FromArgb(0, 84, 190);
        static readonly Color CardBack = Color.FromArgb(14, 22, 44);
        static readonly Color FieldBack = Color.FromArgb(28, 40, 72);
        static readonly Color Muted = Color.FromArgb(168, 184, 214);
        static readonly Color Good = Color.FromArgb(110, 220, 150);
        static readonly Color Bad = Color.FromArgb(255, 130, 120);
        const int SidebarWidth = 236;

        readonly Settings settings;
        Bitmap art, background;
        Rectangle windowedBounds;
        bool fullscreen, running;
        string currentPage = "home";
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        ToolTip tips;
        Pane sidebar, card, home, dumpBoxPanel, padsPanel, trophiesPage;
        readonly Dictionary<int, Image> trophyIcons = new Dictionary<int, Image>();
        readonly Dictionary<int, Control> trophyRows = new Dictionary<int, Control>();
        readonly Font rowTitleFont = new Font("Segoe UI Semibold", 11f), rowFont = new Font("Segoe UI", 9f);

        // Settings controls, rebuilt with the window when the language changes.
        TextBox dumpBox, gpu;
        Label status, homeTitle, homeSubtitle, gpuInfo, padsTitle, padsText, vrEyeHint;
        // Tips on the Play page: one every eight seconds, sliding in from the right; a click shows the next one.
        System.Windows.Forms.Timer tipTimer, tipSlide;
        int tipIndex, tipSlideStep;
        const int TipCount = 15;
        Button play, convert, savesButton, logsButton, folderButton, zarButton, fullscreenButton;
        ComboBox upscaleType, dlssMode, pipelines, language, microphone, uiLanguage, memoryMode,
            vrEyeWidth, vrFgMultiplier, vrFgQuality, vrFgFlowRes;
        CheckBox vrMirror, vrFrameGen, vrFgOverlay, record, compileNotice, trophyNotice, stickGyro, padAutoAssign, nativeRt;
        NumericUpDown tiltDegrees;
        TrackBar triggerSlider, rumbleSlider, padHapticsSlider;

        static readonly string[][] UpscaleTypes = { new[] { "original", "up.original" }, new[] { "dlss", "NVIDIA DLSS" } };
        static readonly string[][] DlssModes = {
            new[] { "quality", "Quality" }, new[] { "balanced", "Balanced" }, new[] { "performance", "Performance" },
            new[] { "ultra-performance", "Ultra Performance" }, new[] { "dlaa", "DLAA (VR)" } };
        static readonly string[][] VrEyeWidths = {
            new[] { "auto", "g.vrEyeWidth.auto" }, new[] { "1600", "1600 px (Ultra Low)" }, new[] { "1792", "1792 px (Very Low)" },
            new[] { "2048", "2048 px (Low)" }, new[] { "2560", "2560 px (Medium)" },
            new[] { "3200", "3200 px (Balanced)" }, new[] { "3520", "3520 px (High)" }, new[] { "4512", "4512 px (Ultra)" },
            new[] { "5184", "5184 px (Godlike)" }, new[] { "6000", "6000 px (Extreme)" } };
        static readonly string[][] VrFgMultipliers = { new[] { "2", "2x" }, new[] { "3", "3x" }, new[] { "4", "4x" } };
        static readonly string[][] VrFgQualities = { new[] { "Fast", "Fast" }, new[] { "Medium", "Medium" }, new[] { "Quality", "Quality" } };
        static readonly string[][] VrFgFlowResolutions = { new[] { "25", "25%" }, new[] { "50", "50%" }, new[] { "75", "75%" }, new[] { "100", "100%" } };
        static readonly string[][] MemoryModes = { new[] { "auto", "a.memory.auto" }, new[] { "performance", "a.memory.performance" }, new[] { "saving", "a.memory.saving" } };
        static readonly string[][] PipelineModes = { new[] { "default", "a.shaders.default" }, new[] { "2", "a.shaders.fewer" }, new[] { "0", "a.shaders.wait" } };
        static readonly string[][] Languages = {
            new[] { "auto", "a.followWindows" }, new[] { "1", "English (US)" }, new[] { "18", "English (UK)" }, new[] { "5", "Italiano" },
            new[] { "2", "Français" }, new[] { "4", "Deutsch" }, new[] { "3", "Español" }, new[] { "20", "Español (Latinoamérica)" },
            new[] { "7", "Português (Portugal)" }, new[] { "17", "Português (Brasil)" }, new[] { "6", "Nederlands" }, new[] { "8", "Русский" },
            new[] { "16", "Polski" }, new[] { "0", "日本語" }, new[] { "9", "한국어" }, new[] { "11", "中文 (简体)" },
            new[] { "10", "中文 (繁體)" } };

        public MainWindow(Settings settings, string startPage, bool updated)
        {
            this.settings = settings;
            L.Use(settings["uiLanguage"]);
            Text = "PlayroomNative VR - Astro's Playroom";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = CardBack;
            ForeColor = Color.White;
            DoubleBuffered = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(980, 660);
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(1200, area.Width), Math.Min(800, area.Height));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            art = LoadArt();
            RenderBackground();   // setting Size above drew it before the art was loaded
            BuildUi();
            ShowPage(pages.ContainsKey(startPage ?? "") ? startPage : "home");
            KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.F11) { SetFullscreen(!fullscreen); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape && fullscreen) { SetFullscreen(false); e.Handled = true; }
            };
            Shown += delegate
            {
                if (settings["launcherFullscreen"] == "1" || System.Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE") == "bigpicture") SetFullscreen(true);
            };
            FormClosing += delegate { Collect(); SaveSettings(false); };
        }

        // ---- Background -------------------------------------------------------------------------------------------

        Bitmap LoadArt()
        {
            var places = new List<string>();
            foreach (var name in new[] { "pic1.png", "pic0.png" }) places.Add(Path.Combine(Game.GameDir, "app0", "sce_sys", name));
            var dump = settings["dumpDir"].Trim().Trim('"');
            if (dump.Length > 0 && Directory.Exists(dump))
                foreach (var name in new[] { "pic1.png", "pic0.png" }) places.Add(Path.Combine(dump, "sce_sys", name));
            foreach (var place in places)
            {
                try
                {
                    if (!File.Exists(place)) continue;
                    using (var stream = new MemoryStream(File.ReadAllBytes(place)))
                    using (var image = Image.FromStream(stream))
                    {
                        // Kept at 1920 x 1080 at most: enough for the window and a fraction of the 4K file's memory.
                        double scale = Math.Min(1.0, Math.Min(1920.0 / image.Width, 1080.0 / image.Height));
                        var copy = new Bitmap(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
                        using (var g = Graphics.FromImage(copy))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(image, 0, 0, copy.Width, copy.Height);
                        }
                        return copy;
                    }
                }
                catch (Exception) { }
            }
            return null;
        }

        void RenderBackground()
        {
            var size = ClientSize;
            if (size.Width < 1 || size.Height < 1) return;
            var next = new Bitmap(size.Width, size.Height);
            using (var g = Graphics.FromImage(next))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var whole = new Rectangle(Point.Empty, size);
                if (art != null)
                {
                    // Cover: fill the window, cropping the art's sides or top and bottom, keeping the right side in view.
                    double scale = Math.Max((double)size.Width / art.Width, (double)size.Height / art.Height);
                    int width = (int)Math.Ceiling(art.Width * scale), height = (int)Math.Ceiling(art.Height * scale);
                    g.DrawImage(art, size.Width - width, (size.Height - height) / 2, width, height);
                }
                else
                {
                    using (var brush = new LinearGradientBrush(whole, Color.FromArgb(4, 30, 120), Color.FromArgb(0, 120, 230), 20f))
                        g.FillRectangle(brush, whole);
                    using (var glow = new GraphicsPath())
                    {
                        glow.AddEllipse(size.Width * 0.45f, -size.Height * 0.3f, size.Width * 0.8f, size.Height * 1.2f);
                        using (var brush = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(120, 120, 200, 255), SurroundColors = new[] { Color.FromArgb(0, 0, 120, 230) } })
                            g.FillPath(brush, glow);
                    }
                }
                // Darker on the left, where the text is.
                using (var shade = new LinearGradientBrush(whole, Color.FromArgb(205, 3, 8, 26), Color.FromArgb(25, 3, 8, 26), 0f))
                {
                    shade.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Color.FromArgb(215, 3, 8, 26), Color.FromArgb(150, 3, 8, 26), Color.FromArgb(10, 3, 8, 26) },
                        Positions = new[] { 0f, 0.45f, 1f }
                    };
                    g.FillRectangle(shade, whole);
                }
            }
            var old = background;
            background = next;
            if (old != null) old.Dispose();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (background == null || background.Size != ClientSize) RenderBackground();
            if (background != null) e.Graphics.DrawImageUnscaled(background, 0, 0);
            else e.Graphics.Clear(CardBack);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) return;
            RenderBackground();
            LayoutPages();
            Invalidate(true);
        }

        void SetFullscreen(bool on)
        {
            if (on == fullscreen) return;
            fullscreen = on;
            if (on)
            {
                windowedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = windowedBounds.Width > 0 ? windowedBounds : new Rectangle(Location, new Size(1200, 800));
            }
            settings["launcherFullscreen"] = on ? "1" : "0";
            if (fullscreenButton != null) fullscreenButton.Text = (on ? "⤡  " + L.S("ui.windowed") : "⤢  " + L.S("ui.fullscreen")) + "   (F11)";
        }

        // ---- Building the window ------------------------------------------------------------------------------------

        void BuildUi()
        {
            SuspendLayout();
            foreach (Control control in Controls.Cast<Control>().ToList()) control.Dispose();
            Controls.Clear();
            pages.Clear();
            navButtons.Clear();
            if (tips != null) tips.Dispose();
            if (tipTimer != null) { tipTimer.Dispose(); tipTimer = null; }
            if (tipSlide != null) { tipSlide.Dispose(); tipSlide = null; }
            tips = new ToolTip { AutoPopDelay = 20000 };

            BuildSidebar();
            card = new Pane { BackColor = CardBack };
            card.Paint += (sender, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(60, 120, 170, 255))) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            Controls.Add(card);
            BuildHome();
            pages["graphics"] = BuildGraphics();
            pages["controls"] = BuildControls();
            pages["trophies"] = BuildTrophies();
            pages["advanced"] = BuildAdvanced();
            pages["about"] = BuildAbout();
            foreach (var page in pages.Values.Where(p => p != home)) card.Controls.Add(page);
            LayoutPages();
            ResumeLayout(true);
            RefreshStatus();
        }

        void BuildSidebar()
        {
            sidebar = new Pane { BackColor = Color.FromArgb(175, 5, 10, 30) };
            Controls.Add(sidebar);
            var name = new Label { Text = "PlayroomNative", AutoSize = true, BackColor = Color.Transparent, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 17f) };
            name.Location = new Point(20, 22);
            sidebar.Controls.Add(name);
            var tag = new Label { Text = L.S("app.subtitle"), BackColor = Color.Transparent, ForeColor = Muted, Font = new Font("Segoe UI", 8.5f), AutoSize = false };
            tag.SetBounds(22, 60, SidebarWidth - 34, 36);
            sidebar.Controls.Add(tag);
            int y = 112;
            foreach (var entry in new[] { new[] { "home", "▶", "nav.home" }, new[] { "trophies", "★", "nav.trophies" }, new[] { "graphics", "▣", "nav.graphics" }, new[] { "controls", "◉", "nav.controls" },
                                          new[] { "advanced", "⚙", "nav.advanced" }, new[] { "about", "ⓘ", "nav.about" } })
            {
                var id = entry[0];
                var button = new Button
                {
                    Text = entry[1] + "   " + L.S(entry[2]), TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat,
                    ForeColor = Color.White, BackColor = Color.Transparent, Font = new Font("Segoe UI Semibold", 11f), Cursor = Cursors.Hand,
                    Padding = new Padding(14, 0, 0, 0)
                };
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(70, 0, 112, 243);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(120, 0, 112, 243);
                button.SetBounds(10, y, SidebarWidth - 20, 46);
                button.Click += delegate { ShowPage(id); };
                sidebar.Controls.Add(button);
                navButtons[id] = button;
                y += 52;
            }
            var languageLabel = new Label { Text = L.S("ui.language"), AutoSize = true, BackColor = Color.Transparent, ForeColor = Muted };
            languageLabel.Name = "languageLabel";
            sidebar.Controls.Add(languageLabel);
            uiLanguage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = FieldBack, ForeColor = Color.White };
            uiLanguage.Items.AddRange(L.Names);
            uiLanguage.SelectedIndex = Math.Max(0, Array.IndexOf(L.Codes, L.Code));
            // Later, not inside the combo's own event: rebuilding the window disposes the combo.
            uiLanguage.SelectedIndexChanged += delegate
            {
                var code = L.Codes[uiLanguage.SelectedIndex];
                BeginInvoke((MethodInvoker)delegate { ChangeLanguage(code); });
            };
            sidebar.Controls.Add(uiLanguage);
            fullscreenButton = FlatButton("", FieldBack);
            fullscreenButton.Text = (fullscreen ? "⤡  " + L.S("ui.windowed") : "⤢  " + L.S("ui.fullscreen")) + "   (F11)";
            fullscreenButton.Click += delegate { SetFullscreen(!fullscreen); };
            sidebar.Controls.Add(fullscreenButton);
        }

        void BuildHome()
        {
            home = new Pane { BackColor = Color.Transparent };
            Controls.Add(home);
            pages["home"] = home;
            homeTitle = new Label { Text = "ASTRO'S PLAYROOM", AutoSize = true, BackColor = Color.Transparent, ForeColor = Color.White, Font = new Font("Segoe UI Black", 34f) };
            home.Controls.Add(homeTitle);
            homeSubtitle = new Label { Text = L.S("app.subtitle"), AutoSize = true, BackColor = Color.Transparent, ForeColor = Color.FromArgb(205, 220, 245), Font = new Font("Segoe UI", 12f) };
            home.Controls.Add(homeSubtitle);
            play = FlatButton(L.S("home.playVr"), Accent);
            play.Font = new Font("Segoe UI Black", 20f);
            play.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 140, 255);
            play.FlatAppearance.MouseDownBackColor = AccentDark;
            play.Click += delegate { Play(); };
            home.Controls.Add(play);
            AcceptButton = play;
            status = new Label { BackColor = Color.Transparent, ForeColor = Good, Font = new Font("Segoe UI Semibold", 10f), AutoSize = false };
            home.Controls.Add(status);

            dumpBoxPanel = new Pane { BackColor = Color.FromArgb(160, 5, 12, 34) };
            home.Controls.Add(dumpBoxPanel);
            var dumpLabel = new Label { Text = L.S("home.dump"), AutoSize = true, BackColor = Color.Transparent, ForeColor = Muted, Location = new Point(14, 10) };
            dumpBoxPanel.Controls.Add(dumpLabel);
            dumpBox = Field(new TextBox { Text = settings["dumpDir"] });
            dumpBox.TextChanged += delegate { RefreshStatus(); };
            tips.SetToolTip(dumpBox, L.S("home.dumpTip"));
            dumpBoxPanel.Controls.Add(dumpBox);
            folderButton = FlatButton(L.S("home.folder"), FieldBack);
            folderButton.Click += delegate { Browse(); };
            dumpBoxPanel.Controls.Add(folderButton);
            zarButton = FlatButton(".zar...", FieldBack);
            zarButton.Click += delegate { BrowseArchive(); };
            dumpBoxPanel.Controls.Add(zarButton);
            convert = FlatButton(L.S("home.convert"), AccentDark);
            convert.Click += delegate { Convert(); };
            dumpBoxPanel.Controls.Add(convert);

            savesButton = FlatButton(L.S("home.saves"), FieldBack);
            savesButton.Click += delegate { OpenFolder(Game.SaveDir); };
            home.Controls.Add(savesButton);
            logsButton = FlatButton(L.S("home.logs"), FieldBack);
            logsButton.Click += delegate { OpenFolder(Game.LogDir); };
            home.Controls.Add(logsButton);

            gpuInfo = new Label { BackColor = Color.Transparent, ForeColor = Color.FromArgb(215, 228, 250), AutoSize = false };
            var cards = GraphicsCards.Names().Where(n => settings["gpu"].Trim().Length == 0 || n.IndexOf(settings["gpu"].Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var lines = new List<string> { L.F("home.card", cards.Count > 0 ? string.Join(" / ", cards) : "?") };
            if (GraphicsCards.DlssCapable(settings["gpu"])) lines.Add(L.S("home.dlssOk"));
            else lines.Add(L.S("home.noDlss"));
            if (GraphicsCards.SoftwareRayTracing(settings["gpu"])) lines.Add(L.S("home.gtx"));
            try
            {
                var book = TrophyBook.Load(settings["dumpDir"], L.Code);
                if (book != null) lines.Add("★  " + L.F("home.trophies", book.UnlockedCount, book.Trophies.Count));
            }
            catch (Exception) { }
            gpuInfo.Text = string.Join("\r\n", lines);
            home.Controls.Add(gpuInfo);

            padsPanel = new Pane { BackColor = Color.FromArgb(160, 5, 12, 34), Cursor = Cursors.Hand };
            home.Controls.Add(padsPanel);
            padsTitle = new Label { Text = "💡  " + L.S("tips.title"), AutoSize = true, BackColor = Color.Transparent, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 10.5f), Location = new Point(14, 10) };
            padsPanel.Controls.Add(padsTitle);
            padsText = new Label { Text = Tip(tipIndex), BackColor = Color.Transparent, ForeColor = Color.FromArgb(205, 220, 245), AutoSize = false, Location = new Point(14, 36), Font = new Font("Segoe UI", 10f) };
            padsPanel.Controls.Add(padsText);
            padsPanel.Paint += (sender, e) =>
            {
                // One dot per tip, the current one bright.
                const int dot = 6, gap = 6;
                int left = padsPanel.Width - 14 - TipCount * (dot + gap) + gap, top = 16;
                for (int index = 0; index < TipCount; ++index)
                    using (var brush = new SolidBrush(index == tipIndex ? Color.White : Color.FromArgb(80, 255, 255, 255)))
                        e.Graphics.FillEllipse(brush, left + index * (dot + gap), top, dot, dot);
            };
            EventHandler next = delegate { NextTip(); };
            padsPanel.Click += next;
            padsText.Click += next;
            padsTitle.Click += next;
            tipTimer = new System.Windows.Forms.Timer { Interval = 8000 };
            tipTimer.Tick += delegate { NextTip(); };
            tipTimer.Start();
            tipSlide = new System.Windows.Forms.Timer { Interval = 15 };
            tipSlide.Tick += delegate
            {
                // Slides the new tip in from the right, slowing down at the end.
                ++tipSlideStep;
                var t = Math.Min(1.0, tipSlideStep / 16.0);
                padsText.Left = 14 + (int)((1 - (1 - Math.Pow(1 - t, 3))) * 60);
                if (t >= 1) tipSlide.Stop();
            };
        }

        Control BuildGraphics()
        {
            var page = NewPage(L.S("nav.graphics"));
            int y = 70;
            vrEyeWidth = Choice(VrEyeWidths, "vrEyeWidth", true);
            vrEyeWidth.SelectedIndexChanged += delegate { UpdateVrControls(); };
            vrEyeWidth.TextChanged += delegate { UpdateVrControls(); };
            Row(page, ref y, "g.vrEyeWidth", vrEyeWidth, 300, "g.vrEyeWidth.d");
            vrEyeHint = new Label { AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = Muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.75f) };
            vrEyeHint.Location = new Point(290, y - 6);
            page.Controls.Add(vrEyeHint);
            y += 22;
            vrMirror = Check("g.vrMirror", settings["vrMirror"] != "0");
            CheckRow(page, ref y, vrMirror, null);

            upscaleType = Choice(UpscaleTypes, "upscaleType", false);
            Row(page, ref y, "g.upscale", upscaleType, 300, null);
            dlssMode = Choice(DlssModes, "dlssMode", false);
            Row(page, ref y, "g.dlssMode", dlssMode, 300, "g.dlssMode.d");
            var dlssCapable = GraphicsCards.DlssCapable(settings["gpu"]);
            if (!dlssCapable)
            {
                upscaleType.SelectedIndex = 0;
                upscaleType.Enabled = false;
                var notice = new Label { Text = L.S("home.noDlss"), ForeColor = Color.FromArgb(255, 170, 120), Font = new Font("Segoe UI Semibold", 10f), AutoSize = true, MaximumSize = new Size(640, 0), BackColor = Color.Transparent };
                notice.Location = new Point(28, y);
                page.Controls.Add(notice);
                y += notice.PreferredHeight + 18;
            }
            dlssMode.Enabled = ChoiceValue(upscaleType) == "dlss";
            upscaleType.SelectedIndexChanged += delegate { dlssMode.Enabled = ChoiceValue(upscaleType) == "dlss"; UpdateVrControls(); };
            dlssMode.SelectedIndexChanged += delegate { UpdateVrControls(); };
            if (dlssCapable && NvidiaIndicator.On())
            {
                var hide = FlatButton(L.S("g.indicator"), AccentDark);
                hide.SetBounds(28, y, 600, 34);
                hide.Click += delegate
                {
                    if (NvidiaIndicator.SwitchOff()) { hide.Enabled = false; hide.Text = L.S("g.indicator.off"); }
                };
                tips.SetToolTip(hide, L.S("g.indicator.d"));
                page.Controls.Add(hide);
                y += 46;
            }

            vrFrameGen = Check("g.vrFg", string.Equals(settings["vrFrameGen"].Trim(), "ofxr", StringComparison.OrdinalIgnoreCase) && Game.OfxrAvailable);
            vrFrameGen.CheckedChanged += delegate { UpdateVrControls(); };
            CheckRow(page, ref y, vrFrameGen, "g.vrFg.d");
            vrFgMultiplier = Choice(VrFgMultipliers, "vrFgMultiplier", false);
            Row(page, ref y, "g.vrFgMult", vrFgMultiplier, 300, null);
            vrFgQuality = Choice(VrFgQualities, "vrFgQuality", false);
            Row(page, ref y, "g.vrFgQual", vrFgQuality, 300, null);
            vrFgFlowRes = Choice(VrFgFlowResolutions, "vrFgFlowRes", false);
            Row(page, ref y, "g.vrFgRes", vrFgFlowRes, 300, null);
            vrFgOverlay = Check("g.vrFgOverlay", settings["vrFgOverlay"] == "1");
            CheckRow(page, ref y, vrFgOverlay, null);

            UpdateVrControls();
            return page;
        }

        void UpdateVrControls()
        {
            if (play != null && !running) play.Text = L.S("home.playVr");
            bool ofxrInstalled = Game.OfxrAvailable;
            if (vrFrameGen != null) vrFrameGen.Enabled = ofxrInstalled;
            bool fgOn = ofxrInstalled && vrFrameGen != null && vrFrameGen.Checked;
            if (vrFgMultiplier != null) vrFgMultiplier.Enabled = fgOn;
            if (vrFgQuality != null) vrFgQuality.Enabled = fgOn;
            if (vrFgFlowRes != null) vrFgFlowRes.Enabled = fgOn;
            if (vrFgOverlay != null) vrFgOverlay.Enabled = fgOn;
            if (vrEyeHint != null)
            {
                int eyeW;
                string raw = ChoiceValue(vrEyeWidth);
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out eyeW) && eyeW >= 1024)
                {
                    int eyeH = (int)(Math.Round(eyeW * 0.92 / 16.0) * 16);
                    string ups = ChoiceValue(upscaleType);
                    string dMode = ChoiceValue(dlssMode);
                    double scale = 1.0;
                    if (ups == "dlss")
                    {
                        switch (dMode)
                        {
                            case "balanced": scale = 1.0 / 1.724; break;
                            case "performance": scale = 0.5; break;
                            case "ultra-performance": scale = 1.0 / 3.0; break;
                            case "dlaa": scale = 1.0; break;
                            default: scale = 1.0 / 1.5; break;
                        }
                    }
                    int scW = scale < 0.999 ? Math.Max(320, (int)(Math.Round((eyeW * scale) / 16.0) * 16)) : eyeW;
                    int scH = scale < 0.999 ? Math.Max(320, (int)(Math.Round((eyeH * scale) / 16.0) * 16)) : eyeH;
                    vrEyeHint.Text = ups == "dlss"
                        ? "Swapchain ~" + eyeW + "x" + eyeH + "/eye | " + (dMode == "dlaa" ? "DLAA " : "DLSS input ") + scW + "x" + scH + " -> " + eyeW + "x" + eyeH
                        : "Swapchain ~" + eyeW + "x" + eyeH + "/eye | Native " + eyeW + "x" + eyeH + " output";
                }
                else
                {
                    vrEyeHint.Text = "Headset recommended resolution (~3200x2944 on Quest 3 / Index)." + (ofxrInstalled ? "" : " (OFXR runtime not present)");
                }
            }
        }

        Control BuildControls()
        {
            var page = NewPage(L.S("nav.controls"));
            int y = 70;
            stickGyro = Check("c.stick", settings["stickGyro"] != "0");
            CheckRow(page, ref y, stickGyro, "c.stick.d");
            padAutoAssign = Check("c.autoAssign", settings["padAutoAssign"] != "0");
            CheckRow(page, ref y, padAutoAssign, "c.autoAssign.d");
            triggerSlider = new TrackBar();
            SliderRow(page, ref y, "c.triggers", triggerSlider, (int)Clamp(settings["triggerStrength"], 0, 100, 66), TriggerText, "c.triggers.d");
            rumbleSlider = new TrackBar();
            SliderRow(page, ref y, "c.vibration", rumbleSlider, (int)Clamp(settings["rumble"], 0, 100, 100), PercentText, "c.vibration.d");
            padHapticsSlider = new TrackBar();
            SliderRow(page, ref y, "c.padHaptics", padHapticsSlider, (int)Clamp(settings["padHaptics"], 0, 100, 0), PercentText, "c.padHaptics.d");
            tiltDegrees = Number(10, 90, 5, 0, Clamp(settings["tiltDegrees"], 10, 90, 45));
            Row(page, ref y, "c.tilt", tiltDegrees, 90, "c.tilt.d");
            microphone = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            Field(microphone);
            microphone.Items.Add(L.S("c.mic.default"));
            foreach (var name in Microphones.Names()) microphone.Items.Add(name);
            if (settings["microphone"].Length > 0 && !microphone.Items.Contains(settings["microphone"])) microphone.Items.Add(settings["microphone"]);
            microphone.SelectedIndex = settings["microphone"].Length > 0 ? microphone.Items.IndexOf(settings["microphone"]) : 0;
            Row(page, ref y, "c.mic", microphone, 380, "c.mic.d");
            return page;
        }

        Control BuildTrophies()
        {
            trophiesPage = NewPage(L.S("nav.trophies"));
            FillTrophies();
            return trophiesPage;
        }

        // The list is read again each time the page is shown, so trophies won in the last session appear.
        void FillTrophies()
        {
            var page = trophiesPage;
            page.SuspendLayout();
            foreach (var old in page.Controls.Cast<Control>().Skip(1).ToList()) { page.Controls.Remove(old); old.Dispose(); }
            trophyRows.Clear();
            page.AutoScrollPosition = Point.Empty;
            int y = 70;
            TrophyBook book = null;
            try { book = TrophyBook.Load(settings["dumpDir"], L.Code); } catch (Exception) { }
            if (book == null)
            {
                Description(page, y, "t.none", 28);
                page.ResumeLayout();
                return;
            }
            trophyNotice = Check("t.notice", settings["trophyNotice"] != "0");
            trophyNotice.SetBounds(26, y, 760, 26);
            // Kept at once: the page is rebuilt each time it is shown.
            trophyNotice.CheckedChanged += delegate { settings["trophyNotice"] = trophyNotice.Checked ? "1" : "0"; };
            page.Controls.Add(trophyNotice);
            y += 36;
            int total = book.Trophies.Count, got = book.UnlockedCount;
            var summary = new Label { Text = L.F("t.summary", got, total, total == 0 ? 0 : got * 100 / total), AutoSize = true, Font = new Font("Segoe UI Semibold", 13f), ForeColor = Color.White, BackColor = Color.Transparent, Location = new Point(28, y) };
            page.Controls.Add(summary);
            y += 36;
            var bar = new Pane { BackColor = FieldBack };
            bar.SetBounds(30, y, 520, 10);
            bar.Paint += (sender, e) =>
            {
                using (var fill = new SolidBrush(Accent)) e.Graphics.FillRectangle(fill, 0, 0, total == 0 ? 0 : bar.Width * got / total, bar.Height);
            };
            page.Controls.Add(bar);
            y += 22;
            y = Description(page, y, "t.note", 28) + 16;
            foreach (var trophy in book.Trophies.OrderBy(t => t.Grade == 'P' ? 0 : 1).ThenBy(t => t.Id))
            {
                var row = TrophyRow(trophy);
                row.SetBounds(26, y, 760, 76);
                page.Controls.Add(row);
                trophyRows[trophy.Id] = row;
                y += 82;
            }
            page.ResumeLayout();
            var missing = book.Trophies.Select(t => t.Id).Where(id => !trophyIcons.ContainsKey(id)).ToList();
            if (missing.Count == 0) return;
            new Thread(() =>
            {
                foreach (var id in missing)
                {
                    var icon = book.LoadIcon(id);
                    if (IsDisposed) return;
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            trophyIcons[id] = icon;
                            Control shown;
                            if (trophyRows.TryGetValue(id, out shown)) shown.Invalidate();
                        });
                    }
                    catch (InvalidOperationException) { return; }   // the window closed meanwhile
                }
            }) { IsBackground = true }.Start();
        }

        Control TrophyRow(TrophyEntry trophy)
        {
            var row = new Pane { BackColor = CardBack };
            row.Paint += (sender, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool got = trophy.Unlocked.HasValue, secret = trophy.Hidden && !got;
                using (var back = new SolidBrush(got ? Color.FromArgb(28, 48, 92) : Color.FromArgb(20, 29, 54))) g.FillRectangle(back, 0, 0, row.Width, row.Height);
                var iconRect = new Rectangle(6, 6, 64, 64);
                Image icon;
                trophyIcons.TryGetValue(trophy.Id, out icon);
                if (icon != null && !secret)
                {
                    if (got) g.DrawImage(icon, iconRect);
                    else
                    {
                        // Locked: grey and faded, as on the console.
                        var matrix = new System.Drawing.Imaging.ColorMatrix(new[] {
                            new[] { 0.3f, 0.3f, 0.3f, 0f, 0f }, new[] { 0.59f, 0.59f, 0.59f, 0f, 0f }, new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                            new[] { 0f, 0f, 0f, 0.45f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } });
                        using (var attributes = new System.Drawing.Imaging.ImageAttributes())
                        {
                            attributes.SetColorMatrix(matrix);
                            g.DrawImage(icon, iconRect, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attributes);
                        }
                    }
                }
                else
                {
                    using (var box = new SolidBrush(FieldBack)) g.FillRectangle(box, iconRect);
                    TextRenderer.DrawText(g, "?", rowTitleFont, iconRect, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                var gradeColor = trophy.Grade == 'P' ? Color.FromArgb(190, 215, 240) : trophy.Grade == 'G' ? Color.FromArgb(240, 190, 40) :
                                 trophy.Grade == 'S' ? Color.FromArgb(200, 205, 215) : Color.FromArgb(205, 130, 70);
                int right = row.Width - 170;
                using (var dot = new SolidBrush(gradeColor)) g.FillEllipse(dot, right + 10, 12, 12, 12);
                TextRenderer.DrawText(g, L.S("t." + trophy.Grade), rowFont, new Rectangle(right + 28, 8, 140, 20), gradeColor, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                var name = secret ? L.S("t.hidden") : trophy.Name;
                var detail = secret ? L.S("t.hiddenDetail") : trophy.Detail;
                TextRenderer.DrawText(g, name, rowTitleFont, new Rectangle(82, 8, right - 88, 24), Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, detail, rowFont, new Rectangle(82, 33, right - 88, 40), Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                string status;
                if (got) status = L.F("t.unlocked", trophy.Unlocked.Value.ToString("d", CultureInfo.CurrentCulture));
                else if (trophy.Target.HasValue && trophy.Target.Value > 1) status = Math.Min(trophy.Progress ?? 0, trophy.Target.Value) + " / " + trophy.Target.Value;
                else status = L.S("t.locked");
                TextRenderer.DrawText(g, status, rowFont, new Rectangle(right + 8, 32, 158, 20), got ? Good : Muted, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                if (!got && trophy.Target.HasValue && trophy.Target.Value > 1)
                {
                    var share = Math.Min(1.0, (trophy.Progress ?? 0) / (double)trophy.Target.Value);
                    using (var track = new SolidBrush(FieldBack)) g.FillRectangle(track, right + 10, 56, 140, 6);
                    using (var fill = new SolidBrush(Accent)) g.FillRectangle(fill, right + 10, 56, (int)(140 * share), 6);
                }
            };
            return row;
        }

        Control BuildAdvanced()
        {
            var page = NewPage(L.S("nav.advanced"));
            int y = 70;
            language = Choice(Languages, "language", false);
            Row(page, ref y, "a.gameLanguage", language, 300, null);
            pipelines = Choice(PipelineModes, "pipelines", false);
            Row(page, ref y, "a.shaders", pipelines, 300, "a.shaders.d");
            memoryMode = Choice(MemoryModes, "memoryMode", false);
            Row(page, ref y, "a.memory", memoryMode, 300, "a.memory.d");
            gpu = Field(new TextBox { Text = settings["gpu"] });
            Row(page, ref y, "a.gpu", gpu, 220, "a.gpu.d");
            nativeRt = Check("a.rt", settings["nativeRt"] != "0");
            if (GraphicsCards.SoftwareRayTracing(settings["gpu"]))
            {
                nativeRt.Checked = false;
                nativeRt.Enabled = false;
                nativeRt.Text = L.S("a.rt.gtx");
            }
            CheckRow(page, ref y, nativeRt, "a.rt.d");
            compileNotice = Check("a.notice", settings["compileNotice"] != "0");
            CheckRow(page, ref y, compileNotice, null);
            record = Check("a.record", settings["record"] == "1");
            CheckRow(page, ref y, record, "a.record.d");
            return page;
        }

        Control BuildAbout()
        {
            var page = NewPage(L.S("about.title"));
            int y = 70;
            Action<string, Font, Color> add = (text, font, color) =>
            {
                var label = new Label { Text = text, Font = font, ForeColor = color, AutoSize = true, MaximumSize = new Size(660, 0), BackColor = Color.Transparent };
                label.Location = new Point(28, y);
                page.Controls.Add(label);
                y += label.PreferredHeight + 14;
            };
            add(L.F("about.version", Version()), new Font("Segoe UI Semibold", 11f), Color.White);
            add(L.S("about.text"), Font, Muted);
            add(L.S("about.credits"), new Font("Segoe UI Semibold", 11f), Color.White);
            add(L.S("about.creditList"), Font, Muted);
            add(L.S("about.links"), new Font("Segoe UI Semibold", 11f), Color.White);
            var link = new LinkLabel { Text = "github.com/KakaoXI/PlayroomNative", AutoSize = true, LinkColor = Color.FromArgb(120, 190, 255), ActiveLinkColor = Color.White, BackColor = Color.Transparent };
            link.Location = new Point(28, y);
            link.LinkClicked += delegate { OpenUrl("https://github.com/KakaoXI/PlayroomNative"); };
            page.Controls.Add(link);
            y += 40;
            add(L.S("about.license"), new Font("Segoe UI", 8.5f), Muted);
            return page;
        }

        // ---- Layout -----------------------------------------------------------------------------------------------

        void LayoutPages()
        {
            if (sidebar == null) return;
            var size = ClientSize;
            sidebar.SetBounds(0, 0, SidebarWidth, size.Height);
            var languageLabel = sidebar.Controls["languageLabel"];
            if (languageLabel != null) languageLabel.Location = new Point(22, size.Height - 112);
            uiLanguage.SetBounds(20, size.Height - 88, SidebarWidth - 40, 26);
            fullscreenButton.SetBounds(20, size.Height - 52, SidebarWidth - 40, 34);

            int left = SidebarWidth + 32, top = 28;
            int width = Math.Min(size.Width - left - 32, 900);
            card.SetBounds(left, top, width, size.Height - top * 2);
            foreach (var page in pages.Values.Where(p => p != home)) page.SetBounds(1, 1, card.Width - 2, card.Height - 2);
            foreach (var row in trophyRows.Values) row.Width = Math.Max(520, trophiesPage.ClientSize.Width - 56);

            home.SetBounds(SidebarWidth, 0, size.Width - SidebarWidth, size.Height);
            int x = 48, w = Math.Min(home.Width - 96, 760);
            int y = Math.Max(36, (size.Height - 640) / 2 + 36);
            homeTitle.Location = new Point(x - 4, y);
            homeSubtitle.Location = new Point(x, y + 66);
            play.SetBounds(x, y + 118, 300, 72);
            status.SetBounds(x, y + 202, w, 44);
            dumpBoxPanel.SetBounds(x, y + 252, w, 76);
            int buttons = 96 + 70 + 120 + 30;
            dumpBox.SetBounds(14, 34, Math.Max(120, w - 28 - buttons), 26);
            folderButton.SetBounds(dumpBox.Right + 8, 32, 96, 30);
            zarButton.SetBounds(folderButton.Right + 6, 32, 70, 30);
            convert.SetBounds(zarButton.Right + 6, 32, 120, 30);
            savesButton.SetBounds(x, y + 340, 140, 34);
            logsButton.SetBounds(x + 150, y + 340, 140, 34);
            gpuInfo.SetBounds(x, y + 388, w, 64);
            padsPanel.SetBounds(x, y + 462, Math.Min(w, 620), 112);
            padsText.SetBounds(14, 36, padsPanel.Width - 28, 72);
        }

        static string Tip(int index)
        {
            return L.S("tip." + (index + 1).ToString("00", CultureInfo.InvariantCulture));
        }

        void NextTip()
        {
            if (padsText == null || padsText.IsDisposed) return;
            tipIndex = (tipIndex + 1) % TipCount;
            padsText.Text = Tip(tipIndex);
            padsText.Left = 14 + 60;
            tipSlideStep = 0;
            tipSlide.Start();
            tipTimer.Stop();   // a click restarts the eight seconds
            tipTimer.Start();
            padsPanel.Invalidate();
        }

        void ShowPage(string id)
        {
            currentPage = id;
            foreach (var pair in pages) pair.Value.Visible = pair.Key == id;
            card.Visible = id != "home";
            foreach (var pair in navButtons)
            {
                var selected = pair.Key == id;
                pair.Value.BackColor = selected ? Color.FromArgb(150, 0, 112, 243) : Color.Transparent;
            }
            if (id == "home") RefreshStatus();
            if (id == "trophies") { FillTrophies(); LayoutPages(); }
        }

        void ChangeLanguage(string code)
        {
            if (code == L.Code) return;
            Collect();
            settings["uiLanguage"] = code;
            SaveSettings(false);
            L.Use(code);
            var page = currentPage;
            BuildUi();
            ShowPage(page);
        }

        // ---- Control helpers --------------------------------------------------------------------------------------

        Pane NewPage(string title)
        {
            var page = new Pane { BackColor = CardBack, AutoScroll = true };
            var heading = new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI Semibold", 18f), ForeColor = Color.White, BackColor = Color.Transparent, Location = new Point(24, 18) };
            page.Controls.Add(heading);
            return page;
        }

        void Row(Control page, ref int y, string labelKey, Control control, int width, string descriptionKey)
        {
            var label = new Label { Text = L.S(labelKey), AutoSize = false, ForeColor = Color.White, BackColor = Color.Transparent, Font = new Font("Segoe UI Semibold", 10f) };
            label.SetBounds(28, y + 4, 250, 22);
            page.Controls.Add(label);
            control.SetBounds(290, y, width, control.Height);
            page.Controls.Add(control);
            y += Math.Max(32, control.Height + 8);
            y = Description(page, y, descriptionKey, 290) + 10;
        }

        void CheckRow(Control page, ref int y, CheckBox box, string descriptionKey)
        {
            box.SetBounds(26, y, 760, 26);
            page.Controls.Add(box);
            y += 28;
            y = Description(page, y, descriptionKey, 46) + 10;
        }

        void SliderRow(Control page, ref int y, string labelKey, TrackBar slider, int value, Func<int, string> text, string descriptionKey)
        {
            var label = new Label { Text = L.S(labelKey), AutoSize = false, ForeColor = Color.White, BackColor = Color.Transparent, Font = new Font("Segoe UI Semibold", 10f) };
            label.SetBounds(28, y + 4, 250, 22);
            page.Controls.Add(label);
            slider.AutoSize = false;
            slider.BackColor = CardBack;
            slider.Minimum = 0;
            slider.Maximum = 100;
            slider.TickFrequency = 10;
            slider.SmallChange = 1;
            slider.LargeChange = 10;
            slider.Value = Math.Max(0, Math.Min(100, value));
            slider.SetBounds(284, y - 2, 300, 30);
            page.Controls.Add(slider);
            var shown = new Label { Text = text(slider.Value), AutoSize = false, ForeColor = Color.White, BackColor = Color.Transparent, Font = new Font("Segoe UI Semibold", 10f) };
            shown.SetBounds(592, y + 4, 180, 22);
            page.Controls.Add(shown);
            slider.ValueChanged += delegate { shown.Text = text(slider.Value); };
            y += 34;
            y = Description(page, y, descriptionKey, 290) + 10;
        }

        int Description(Control page, int y, string key, int x)
        {
            if (key == null) return y;
            var text = new Label { Text = L.S(key), AutoSize = true, MaximumSize = new Size(Math.Max(300, 780 - x), 0), ForeColor = Muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.75f) };
            text.Location = new Point(x, y - 4);
            page.Controls.Add(text);
            return y - 4 + text.PreferredHeight;
        }

        static T Field<T>(T control) where T : Control
        {
            control.BackColor = FieldBack;
            control.ForeColor = Color.White;
            var combo = control as ComboBox;
            if (combo != null) combo.FlatStyle = FlatStyle.Flat;
            var text = control as TextBox;
            if (text != null) text.BorderStyle = BorderStyle.FixedSingle;
            var number = control as NumericUpDown;
            if (number != null) number.BorderStyle = BorderStyle.FixedSingle;
            return control;
        }

        ComboBox Choice(string[][] choices, string key, bool editable)
        {
            var box = Field(new ComboBox { DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList });
            foreach (var choice in choices) box.Items.Add(L.S(choice[1]));
            var current = settings[key].Trim();
            int selected = -1;
            for (int index = 0; index < choices.Length; ++index)
                if (string.Equals(choices[index][0], current, StringComparison.OrdinalIgnoreCase)) selected = index;
            if (selected >= 0) box.SelectedIndex = selected;
            else if (editable) box.Text = current;
            else box.SelectedIndex = 0;
            box.Tag = choices;
            return box;
        }

        static string ChoiceValue(ComboBox box)
        {
            var choices = (string[][])box.Tag;
            if (box.SelectedIndex >= 0 && box.SelectedIndex < choices.Length && box.Text == L.S(choices[box.SelectedIndex][1])) return choices[box.SelectedIndex][0];
            foreach (var choice in choices) if (L.S(choice[1]) == box.Text) return choice[0];
            return box.Text.Trim().Replace(" ", "").ToLowerInvariant();   // typed value, e.g. 3440x1440
        }

        CheckBox Check(string key, bool value)
        {
            return new CheckBox { Text = L.S(key), Checked = value, ForeColor = Color.White, BackColor = Color.Transparent, FlatStyle = FlatStyle.Standard, Font = new Font("Segoe UI Semibold", 10f) };
        }

        static NumericUpDown Number(decimal min, decimal max, decimal step, int decimals, decimal value)
        {
            var number = Field(new NumericUpDown { Minimum = min, Maximum = max, Increment = step, DecimalPlaces = decimals });
            number.Value = Math.Max(min, Math.Min(max, value));
            return number;
        }

        Button FlatButton(string text, Color back)
        {
            var button = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White, Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 9.5f) };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.25f);
            return button;
        }

        static decimal Clamp(string text, decimal min, decimal max, decimal fallback)
        {
            decimal value;
            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return fallback;
            return Math.Max(min, Math.Min(max, value));
        }

        static string PercentText(int value)
        {
            return value == 0 ? L.S("pct.off") : value + "%";
        }

        static string TriggerText(int value)
        {
            if (value == 0) return L.S("pct.off");
            if (value == 33) return L.F("pct.weak", value);
            if (value == 66) return L.F("pct.ps5", value);
            if (value == 100) return L.F("pct.strong", value);
            return value + "%";
        }

        static string Version()
        {
            try
            {
                var readme = Path.Combine(Game.Root, "README.txt");
                if (File.Exists(readme))
                {
                    var first = File.ReadLines(readme).FirstOrDefault() ?? "";
                    var parts = first.Split(' ');
                    if (parts.Length > 1 && parts[0] == "PlayroomNative") return parts[1];
                }
            }
            catch (Exception) { }
            return "(source build)";
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        static void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            Process.Start("explorer.exe", "\"" + path + "\"");
        }

        // ---- Settings, game and conversion ------------------------------------------------------------------------

        void Collect()
        {
            if (dumpBox == null) return;
            settings["dumpDir"] = dumpBox.Text.Trim();
            settings["vrMode"] = "1";
            if (vrEyeWidth != null) settings["vrEyeWidth"] = ChoiceValue(vrEyeWidth);
            if (vrMirror != null) settings["vrMirror"] = vrMirror.Checked ? "1" : "0";
            if (vrFrameGen != null) settings["vrFrameGen"] = vrFrameGen.Checked ? "ofxr" : "off";
            if (vrFgMultiplier != null) settings["vrFgMultiplier"] = ChoiceValue(vrFgMultiplier);
            if (vrFgQuality != null) settings["vrFgQuality"] = ChoiceValue(vrFgQuality);
            if (vrFgFlowRes != null) settings["vrFgFlowRes"] = ChoiceValue(vrFgFlowRes);
            if (vrFgOverlay != null) settings["vrFgOverlay"] = vrFgOverlay.Checked ? "1" : "0";
            settings["upscaleType"] = ChoiceValue(upscaleType);
            settings["dlssMode"] = ChoiceValue(dlssMode);
            settings["stickGyro"] = stickGyro.Checked ? "1" : "0";
            settings["microphone"] = microphone.SelectedIndex > 0 ? (string)microphone.SelectedItem : "";
            settings["rumble"] = rumbleSlider.Value.ToString(CultureInfo.InvariantCulture);
            settings["padHaptics"] = padHapticsSlider.Value.ToString(CultureInfo.InvariantCulture);
            settings["triggerStrength"] = triggerSlider.Value.ToString(CultureInfo.InvariantCulture);
            settings["tiltDegrees"] = ((int)tiltDegrees.Value).ToString(CultureInfo.InvariantCulture);
            settings["padAutoAssign"] = padAutoAssign.Checked ? "1" : "0";
            settings["nativeRt"] = nativeRt.Checked ? "1" : "0";
            settings["language"] = ChoiceValue(language);
            settings["pipelines"] = ChoiceValue(pipelines);
            settings["memoryMode"] = ChoiceValue(memoryMode);
            settings["gpu"] = gpu.Text.Trim();
            settings["record"] = record.Checked ? "1" : "0";
            settings["compileNotice"] = compileNotice.Checked ? "1" : "0";
            if (trophyNotice != null && !trophyNotice.IsDisposed) settings["trophyNotice"] = trophyNotice.Checked ? "1" : "0";
        }

        void SaveSettings(bool show)
        {
            try { settings.Save(); }
            catch (Exception error) { MessageBox.Show(this, L.S("ui.saveError") + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void RefreshStatus()
        {
            if (status == null) return;
            var problem = Game.CheckDump(dumpBox.Text.Trim());
            if (Game.Converted)
            {
                status.Text = L.F("home.ready", File.GetLastWriteTime(Game.Exe).ToString("g")) + (problem != null ? "\r\n" + L.S("home.dumpProblem") + problem : "");
                status.ForeColor = Good;
                convert.Text = L.S("home.update");
            }
            else
            {
                status.Text = problem ?? L.S("home.found");
                status.ForeColor = problem != null ? Bad : Color.White;
                convert.Text = L.S("home.convert");
            }
            play.Enabled = Game.Converted && !running;
            play.BackColor = play.Enabled ? Accent : Color.FromArgb(60, 70, 100);
        }

        void Browse()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = L.S("dialog.dumpFolder");
                if (Directory.Exists(dumpBox.Text)) dialog.SelectedPath = dumpBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) dumpBox.Text = dialog.SelectedPath;
            }
        }

        void BrowseArchive()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = L.S("dialog.zar");
                dialog.Filter = "ZArchive (*.zar)|*.zar";
                if (File.Exists(dumpBox.Text)) dialog.FileName = dumpBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) dumpBox.Text = dialog.FileName;
            }
        }

        void Convert()
        {
            Collect();
            var problem = Game.CheckDump(settings["dumpDir"]);
            if (problem != null) { MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            SaveSettings(false);
            if (NativePrepare.Available) { ConvertHere(); return; }
            var installer = Path.Combine(Game.Root, "install.ps1");
            if (!File.Exists(installer)) { MessageBox.Show(this, L.S("convert.missingInstaller"), Text); return; }
            // A console window shows the installer's own output; this window waits and refreshes when it ends.
            var info = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"& '" + installer.Replace("'", "''") + "' -NoShortcut -DumpDir '" +
                settings["dumpDir"].Replace("'", "''") + "'; Write-Host ''; Read-Host 'Press Enter to close'\"");
            info.UseShellExecute = true;
            info.WorkingDirectory = Game.Root;
            convert.Enabled = play.Enabled = false;
            var process = Process.Start(info);
            new Thread(() =>
            {
                process.WaitForExit();
                BeginInvoke((MethodInvoker)delegate { convert.Enabled = true; RefreshStatus(); ReloadArt(); });
            }) { IsBackground = true }.Start();
        }

        // Release package: converts in this process and shows the steps in a small window.
        void ConvertHere()
        {
            var dialog = new Form { Text = L.S("convert.title"), FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 320), Font = new Font("Segoe UI", 9f), BackColor = CardBack, ForeColor = Color.White };
            var bar = new ProgressBar { Maximum = 1000 };
            bar.SetBounds(12, 12, 536, 22);
            var lines = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = FieldBack, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            lines.SetBounds(12, 44, 536, 226);
            var done = FlatButton(L.S("ui.close"), Accent);
            done.Enabled = false;
            done.SetBounds(448, 280, 100, 30);
            done.Click += delegate { dialog.Close(); };
            dialog.Controls.AddRange(new Control[] { bar, lines, done });
            Action<string> add = text => dialog.BeginInvoke((MethodInvoker)delegate { lines.AppendText(text + System.Environment.NewLine); });
            var dump = settings["dumpDir"];
            // The worker starts once the window is shown: BeginInvoke needs the window's handle to exist
            // (starting it before ShowDialog failed on some PCs: "window handle has not been created").
            dialog.Shown += delegate
            {
                new Thread(() =>
                {
                    int code = NativePrepare.Run(dump, (fraction, text) => dialog.BeginInvoke((MethodInvoker)delegate
                    {
                        bar.Value = (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * 1000);
                        lines.AppendText("> " + text + System.Environment.NewLine);
                    }), add);
                    add(code == 0 ? L.S("convert.done") : L.S("convert.failed"));
                    dialog.BeginInvoke((MethodInvoker)delegate { done.Enabled = true; });
                }) { IsBackground = true }.Start();
            };
            dialog.ShowDialog(this);
            RefreshStatus();
            ReloadArt();
        }

        // After a first conversion the game's art is there to show.
        void ReloadArt()
        {
            if (art != null) return;
            art = LoadArt();
            if (art == null) return;
            RenderBackground();
            Invalidate(true);
        }

        void Play()
        {
            Collect();
            SaveSettings(false);
            if (settings.UpscaleType == "dlss")
            {
                try
                {
                    DlssFix.Offer(this, DlssProfiles.ModelDirectory());
                }
                catch (InvalidOperationException) { }
            }
            var launchSettings = new Settings(settings);
            running = true;
            var watcher = settings["trophyNotice"] != "0" ? new TrophyWatcher(settings) : null;
            if (watcher != null) watcher.Start();
            play.Enabled = convert.Enabled = false;
            play.Text = L.S("home.starting");
            new Thread(() =>
            {
                string message, report = null;
                try
                {
                    using (var process = Game.Start(launchSettings))
                    {
                        if (IsDisposed) return;
                        BeginInvoke((MethodInvoker)delegate
                        {
                            play.Text = L.S("home.running");
                            WindowState = FormWindowState.Minimized;
                        });
                        process.WaitForExit();
                        if (launchSettings["record"] == "1")
                        {
                            try { report = Recording.Summarize(Game.LastRecording, launchSettings); }
                            catch (Exception) { report = null; }
                        }
                        message = Game.ExitMessage(process.ExitCode);
                        if (message != null) message += "\r\n" + L.S("play.logHint");
                    }
                }
                catch (Exception error) { message = error.Message; }
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    running = false;
                    if (watcher != null) watcher.Dispose();
                    play.Text = launchSettings.IsVrMode ? L.S("home.playVr") : L.S("home.play");
                    convert.Enabled = true;
                    RefreshStatus();
                    WindowState = FormWindowState.Normal;
                    if (message != null) MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (report != null)
                    {
                        // Show the report in its folder, selected, so it can be attached to a bug report.
                        MessageBox.Show(this, L.S("rec.saved"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        try { Process.Start("explorer.exe", "/select,\"" + report + "\""); }
                        catch (Exception) { }
                    }
                });
            }) { IsBackground = true }.Start();
        }
    }
}
