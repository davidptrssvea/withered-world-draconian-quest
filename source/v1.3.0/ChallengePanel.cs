using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
#if !FULL_GAME
using System.Reflection;
#endif
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ChallengePanel : Form
{
    private static readonly Color Canvas = Color.FromArgb(242, 219, 169);
    private static readonly Color Ink = Color.FromArgb(66, 36, 22);
    private static readonly Color Muted = Color.FromArgb(108, 65, 34);
    private static readonly Color Gold = Color.FromArgb(140, 70, 27);
    private static readonly Color RuleInk = Color.FromArgb(255, 242, 207);
    private static readonly Color RuleDescription = Color.FromArgb(241, 213, 166);
    private static readonly Color Active = Color.FromArgb(49, 89, 49);
    private static readonly Bitmap CheckMark = CreateCheckMark();
#if FULL_GAME
    private const string Game = FullGameSession.ProcessName;
    private const string Edition = "STEAM FULL GAME";
    private const string ClosedMessage = "Start the Steam full game in offline mode.";
    private const string StandardMessage = "Standard rules. Choose your adjustments above.";
    private const bool LaunchFromPanel = false;
    private const int DefaultDamage = 250, DefaultToughness = 50, DefaultHealing = 50;
#else
    private const string Game = "DragonQuestMonsters4Demo-Win64-Shipping";
    private const string Edition = "STEAM DEMO";
    private const string ClosedMessage = "The demo is closed.";
    private const string StandardMessage = "The demo is running with standard rules.";
    private const bool LaunchFromPanel = true;
    private const int DefaultDamage = 350, DefaultToughness = 65, DefaultHealing = 40;
#endif

    private readonly CheckBox damage;
    private readonly CheckBox guard;
    private readonly CheckBox healing;
    private readonly Button apply;
    private readonly Button mode;
    private readonly Panel basicRules;
    private readonly Panel advancedRules;
    private readonly TrackBar damageSlider;
    private readonly TrackBar toughnessSlider;
    private readonly TrackBar healingSlider;
    private readonly Label info;
    private readonly Timer timer = new Timer { Interval = 2000 };
    private readonly Timer saveTimer = new Timer { Interval = 300 };
    private readonly string preferencesPath;
    private bool hasPreferences;
    private bool unsaved;
    private bool busy;
    private bool running;
    private int observedPid = -2;
    private int? activeSettings;
    private bool advanced;
    private bool syncing;
    private int rememberedDamage = DefaultDamage;
    private int rememberedToughness = DefaultToughness;
    private int rememberedHealing = DefaultHealing;
    private const int Standard = 100 | (100 << 9) | (100 << 16);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--check-backend") {
            try { Backend(null, GetGamePid()); return 0; }
            catch { return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new ChallengePanel(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WitheredWorldDraconianQuest", LaunchFromPanel ? "Preferences.txt" : "FullGamePreferences.txt")));
        return 0;
    }

    internal ChallengePanel(string preferencesPath)
    {
        this.preferencesPath = preferencesPath;
        Text = "Withered World • Draconian Quest Mode";
        Icon = new Icon(typeof(ChallengePanel), "QuestIcon");
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(584, 426);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        BackColor = Canvas;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10f);

        Controls.Add(Caption("THE WITHERED WORLD  /  " + Edition, 30, 25, 520, 20, 9f, Gold, true));
        var heading = Caption("Draconian Quest Mode", 28, 46, 524, 52, 28f, Ink, true);
        heading.Font = new Font("Georgia", 28f, FontStyle.Bold);
        Controls.Add(heading);
        Controls.Add(Caption("Choose the rules you want to use in battle.", 31, 102, 370, 26, 11f, Muted, false));
        mode = new Button {
            Text = "Advanced", Bounds = new Rectangle(425, 97, 128, 33),
            BackColor = Canvas, ForeColor = Ink, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
        };
        mode.FlatAppearance.BorderColor = Gold;
        mode.Click += (sender, e) => {
            ShowMode(!advanced);
            ScheduleSettingsSave();
        };
        Controls.Add(mode);

        basicRules = new Panel { BackColor = Color.Transparent, Bounds = new Rectangle(31, 146, 522, 187) };
        advancedRules = new Panel { BackColor = Color.Transparent, Bounds = basicRules.Bounds, Visible = false };
        Controls.Add(basicRules);
        Controls.Add(advancedRules);

        damage = AddRule(0, "Harder-hitting enemies", "", LaunchFromPanel);
        guard = AddRule(63, "Tougher enemies", "", LaunchFromPanel);
        healing = AddRule(126, "Weaker healing", "", LaunchFromPanel);
        damageSlider = AddSlider(0, "Enemy damage", 100, 500, LaunchFromPanel ? DefaultDamage : 100, 5,
            v => Multiplier(v) + " damage to your party");
        toughnessSlider = AddSlider(63, "Enemy toughness", 0, 90, LaunchFromPanel ? DefaultToughness : 0, 1,
            v => Percent(v) + " less damage taken");
        healingSlider = AddSlider(126, "Party healing", 0, 100, LaunchFromPanel ? DefaultHealing : 100, 1,
            v => Percent(v) + " of normal healing");
        UpdateRuleDescriptions();
        apply = new Button {
            Bounds = new Rectangle(31, 351, 189, 43),
            BackColor = Color.FromArgb(236, 171, 82), ForeColor = Ink, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Font = new Font("Segoe UI", 11f, FontStyle.Bold)
        };
        apply.FlatAppearance.BorderColor = Gold;
        apply.FlatAppearance.MouseOverBackColor = Color.FromArgb(250, 195, 110);
        apply.FlatAppearance.MouseDownBackColor = Color.FromArgb(223, 148, 58);
        apply.Click += async (sender, e) => await ApplyRules();
        Controls.Add(apply);
        AcceptButton = apply;
        info = Caption("Checking game status…", 237, 343, 316, 60, 10f, Muted, false);
        info.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(info);
        ShowMode(!LaunchFromPanel);
        LoadSettings();
        UpdateAction();
        saveTimer.Tick += (sender, e) => SaveSettings();
        FormClosing += (sender, e) => SaveSettings();
        Shown += async (sender, e) => {
            await SyncGame();
            if (!IsDisposed) timer.Start();
        };
        timer.Tick += async (sender, e) => await SyncGame();
        Disposed += (sender, e) => {
            timer.Dispose();
            saveTimer.Dispose();
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var bounds = ClientRectangle;
        using (var parchment = new LinearGradientBrush(bounds, Color.FromArgb(255, 239, 205),
            Color.FromArgb(222, 181, 115), 31f))
            e.Graphics.FillRectangle(parchment, bounds);
        int edge = Math.Max(6, ClientSize.Width / 65);
        int right = bounds.Right - edge - 1;
        int bottom = bounds.Bottom - edge - 1;
        using (var frame = new Pen(Color.FromArgb(166, 112, 62)))
        using (var inner = new Pen(Color.FromArgb(253, 235, 197)))
        {
            e.Graphics.DrawRectangle(frame, edge, edge, right - edge, bottom - edge);
            e.Graphics.DrawRectangle(inner, edge + 2, edge + 2, right - edge - 4, bottom - edge - 4);
        }
    }

    private static Bitmap CreateCheckMark()
    {
        var bitmap = new Bitmap(15, 15);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var pen = new Pen(Ink, 2.4f))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            graphics.DrawLines(pen, new[] { new PointF(3, 8), new PointF(6, 11), new PointF(12, 4) });
        }
        return bitmap;
    }

    private CheckBox AddRule(int y, string title, string description, bool initial)
    {
        Color walnut = Color.FromArgb(78, 42, 27);
        var card = new Panel { BackColor = walnut, Bounds = new Rectangle(0, y, 522, 56) };
        var accent = new Panel { BackColor = Color.FromArgb(216, 139, 62), Dock = DockStyle.Left, Width = 3 };
        var check = new CheckBox {
            Checked = initial, Bounds = new Rectangle(14, 9, 21, 21),
            Appearance = Appearance.Button, ImageAlign = ContentAlignment.MiddleCenter,
            FlatStyle = FlatStyle.Flat, BackColor = walnut, ForeColor = Ink,
            UseVisualStyleBackColor = false, AccessibleRole = AccessibleRole.CheckButton,
            AccessibleName = title, AccessibleDescription = description
        };
        check.FlatAppearance.BorderColor = RuleDescription;
        check.FlatAppearance.MouseOverBackColor = Color.FromArgb(146, 87, 48);
        check.FlatAppearance.CheckedBackColor = Color.FromArgb(237, 177, 91);
        check.Image = initial ? CheckMark : null;
        var caption = Caption(title, 43, 3, 466, 26, 12f, RuleInk, true);
        var detail = Caption(description, 43, 30, 466, 24, 10.5f, RuleDescription, false);
        caption.BackColor = detail.BackColor = walnut;
        check.Tag = detail;
        check.CheckedChanged += (sender, e) => {
            check.Image = check.Checked ? CheckMark : null;
            SyncFromBasic();
        };
        caption.Click += (sender, e) => { if (check.Enabled) check.Checked = !check.Checked; };
        detail.Click += (sender, e) => { if (check.Enabled) check.Checked = !check.Checked; };
        card.Controls.Add(check);
        card.Controls.Add(caption);
        card.Controls.Add(detail);
        card.Controls.Add(accent);
        basicRules.Controls.Add(card);
        return check;
    }

    private sealed class QuestTrackBar : TrackBar
    {
        private const int ReflectedNotify = 0x204e;
        private const int NotifyCustomDraw = -12;
        private const uint PrePaint = 1;
        private const uint ItemPrePaint = 0x10001;
        private const int SkipDefault = 4;
        private const int NotifyItems = 0x20;
        private const int Thumb = 2;
        private const int Channel = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct NotificationHeader
        {
            public IntPtr Sender;
            public UIntPtr ControlId;
            public int Code;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CustomDraw
        {
            public NotificationHeader Header;
            public uint Stage;
            public IntPtr DeviceContext;
            public int Left, Top, Right, Bottom;
            public UIntPtr Item;
            public uint ItemState;
            public IntPtr ItemData;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == ReflectedNotify && message.LParam != IntPtr.Zero)
            {
                var draw = (CustomDraw)Marshal.PtrToStructure(message.LParam, typeof(CustomDraw));
                if (draw.Header.Code == NotifyCustomDraw)
                {
                    if (draw.Stage == PrePaint)
                    {
                        message.Result = (IntPtr)NotifyItems;
                        return;
                    }

                    ulong part = draw.Item.ToUInt64();
                    if (draw.Stage == ItemPrePaint && (part == Channel || part == Thumb))
                    {
                        using (var graphics = Graphics.FromHdc(draw.DeviceContext))
                        {
                            graphics.SmoothingMode = SmoothingMode.AntiAlias;
                            var bounds = Rectangle.FromLTRB(draw.Left, draw.Top, draw.Right, draw.Bottom);
                            if (part == Channel)
                                PaintChannel(graphics, bounds);
                            else
                                PaintThumb(graphics, bounds, (draw.ItemState & 0x41) != 0);
                        }
                        message.Result = (IntPtr)SkipDefault;
                        return;
                    }
                }
            }

            base.WndProc(ref message);
        }

        private void PaintChannel(Graphics graphics, Rectangle bounds)
        {
            float y = bounds.Top + (bounds.Height - 1) / 2f;
            float thickness = Math.Max(3f, graphics.DpiX / 32f);
            Color color = Enabled ? Color.FromArgb(106, 43, 42) : Color.FromArgb(152, 100, 84);
            using (var pen = new Pen(color, thickness))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                graphics.DrawLine(pen, bounds.Left + thickness / 2, y, bounds.Right - thickness / 2, y);
            }
        }

        private void PaintThumb(Graphics graphics, Rectangle bounds, bool highlighted)
        {
            var shape = new[] {
                new PointF(bounds.Left + 1, bounds.Top + 1),
                new PointF(bounds.Right - 2, bounds.Top + 1),
                new PointF(bounds.Right - 2, bounds.Bottom - bounds.Width / 3f),
                new PointF(bounds.Left + (bounds.Width - 1) / 2f, bounds.Bottom - 2),
                new PointF(bounds.Left + 1, bounds.Bottom - bounds.Width / 3f)
            };
            Color color = !Enabled ? Color.FromArgb(151, 92, 83) :
                highlighted ? Color.FromArgb(131, 46, 49) : Color.FromArgb(111, 32, 39);
            using (var fill = new SolidBrush(color))
            using (var border = new Pen(Color.FromArgb(75, 24, 28)))
            {
                graphics.FillPolygon(fill, shape);
                graphics.DrawPolygon(border, shape);
            }
        }
    }

    private TrackBar AddSlider(int y, string title, int minimum, int maximum, int initial, int step, Func<int, string> format)
    {
        Color paper = Color.FromArgb(248, 224, 176);
        var card = new Panel {
            BackColor = paper, BorderStyle = BorderStyle.FixedSingle,
            Bounds = new Rectangle(0, y, 522, 56)
        };
        var label = Caption(title, 12, 4, 220, 22, 10.5f, Ink, true);
        var value = Caption(format(initial), 235, 4, 272, 22, 10f, Muted, false);
        value.TextAlign = ContentAlignment.TopRight;
        var slider = new QuestTrackBar {
            Minimum = minimum, Maximum = maximum, Value = initial, SmallChange = step,
            LargeChange = step * 5, TickStyle = TickStyle.None, AutoSize = false,
            Bounds = new Rectangle(10, 28, 502, 25), BackColor = paper,
            AccessibleName = title, AccessibleDescription = value.Text
        };
        slider.ValueChanged += (sender, e) => {
            value.Text = format(slider.Value);
            slider.AccessibleDescription = value.Text;
            SyncFromAdvanced();
            ScheduleSettingsSave();
        };
        card.Controls.Add(label);
        card.Controls.Add(value);
        card.Controls.Add(slider);
        advancedRules.Controls.Add(card);
        return slider;
    }

    private static string Percent(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private static string Multiplier(int value)
    {
        return (value / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "×";
    }

    private void SetRuleDescription(CheckBox rule, string text)
    {
        ((Label)rule.Tag).Text = text;
        rule.AccessibleDescription = text;
    }

    private void UpdateRuleDescriptions()
    {
        SetRuleDescription(damage, "Your party takes " + Multiplier(rememberedDamage) + " HP damage.");
        SetRuleDescription(guard, "Enemies take " + Percent(rememberedToughness) + " less HP damage.");
        SetRuleDescription(healing, "Your party recovers " + Percent(100 - rememberedHealing) + " less HP in battle.");
    }

    private void ShowMode(bool useAdvanced)
    {
        advanced = useAdvanced;
        basicRules.Visible = !advanced;
        advancedRules.Visible = advanced;
        mode.Text = advanced ? "Basic" : "Advanced";
    }

    private void ScheduleSettingsSave()
    {
        if (syncing || healingSlider == null) return;
        hasPreferences = true;
        unsaved = true;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void LoadSettings()
    {
        try
        {
            string[] parts = File.ReadAllText(preferencesPath).Trim().Split(',');
            if (parts.Length != 6 || parts[0] != "1") return;
            var values = new int[5];
            for (int i = 0; i < values.Length; i++)
                if (!Int32.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return;

            int selected = values[0];
            int enemyDamageTaken = (selected >> 9) & 0x7f;
            int partyHealing = (selected >> 16) & 0x7f;
            if (selected > 0x7fffff || (selected & 0x1ff) < 100 || (selected & 0x1ff) > 500 ||
                enemyDamageTaken < 10 || enemyDamageTaken > 100 || partyHealing > 100 ||
                values[1] < 101 || values[1] > 500 || values[2] < 1 || values[2] > 90 ||
                values[3] > 99 || values[4] > 1) return;

            rememberedDamage = values[1];
            rememberedToughness = values[2];
            rememberedHealing = values[3];
            ShowSelectedSettings(selected);
            ShowMode(values[4] == 1);
            hasPreferences = true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void SaveSettings()
    {
        saveTimer.Stop();
        if (!unsaved) return;
        string folder = Path.GetDirectoryName(preferencesPath);
        string temporary = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temporary, String.Format(CultureInfo.InvariantCulture, "1,{0},{1},{2},{3},{4}",
                SelectedSettings, rememberedDamage, rememberedToughness, rememberedHealing, advanced ? 1 : 0));
            if (File.Exists(preferencesPath))
                File.Replace(temporary, preferencesPath, null);
            else
                File.Move(temporary, preferencesPath);
            unsaved = false;
        }
        catch (IOException) { ShowState("Could not save your settings.", Gold); }
        catch (UnauthorizedAccessException) { ShowState("Could not save your settings.", Gold); }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private void SyncFromBasic()
    {
        if (syncing || damageSlider == null) return;
        syncing = true;
        damageSlider.Value = damage.Checked ? rememberedDamage : 100;
        toughnessSlider.Value = guard.Checked ? rememberedToughness : 0;
        healingSlider.Value = healing.Checked ? rememberedHealing : 100;
        syncing = false;
        ScheduleSettingsSave();
        UpdateAction();
    }

    private void SyncFromAdvanced()
    {
        if (syncing || healingSlider == null) return;
        syncing = true;
        if (damageSlider.Value > 100) rememberedDamage = damageSlider.Value;
        if (toughnessSlider.Value > 0) rememberedToughness = toughnessSlider.Value;
        if (healingSlider.Value < 100) rememberedHealing = healingSlider.Value;
        damage.Checked = damageSlider.Value > 100;
        guard.Checked = toughnessSlider.Value > 0;
        healing.Checked = healingSlider.Value < 100;
        UpdateRuleDescriptions();
        syncing = false;
        UpdateAction();
    }

    private void ShowSelectedSettings(int value)
    {
        syncing = true;
        damageSlider.Value = value & 0x1ff;
        toughnessSlider.Value = 100 - ((value >> 9) & 0x7f);
        healingSlider.Value = (value >> 16) & 0x7f;
        syncing = false;
        SyncFromAdvanced();
    }

    private static Label Caption(string text, int x, int y, int width, int height, float size, Color foreground, bool strong)
    {
        return new Label {
            Text = text, Bounds = new Rectangle(x, y, width, height), ForeColor = foreground, BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, strong ? FontStyle.Bold : FontStyle.Regular)
        };
    }

    private int SelectedSettings
    {
        get { return damageSlider.Value | ((100 - toughnessSlider.Value) << 9) | (healingSlider.Value << 16); }
    }

    private void UpdateAction()
    {
        if (apply == null) return;
        apply.Text = !running && LaunchFromPanel ? "Launch Demo" : "Apply Rules";
        apply.Enabled = !busy && (running ? activeSettings != SelectedSettings : LaunchFromPanel);
        basicRules.Enabled = advancedRules.Enabled = !busy;
    }

    private void ShowState(string text, Color color)
    {
        info.Text = text;
        info.ForeColor = color;
    }

    private static int GetGamePid()
    {
        var processes = Process.GetProcessesByName(Game);
        try { return processes.Length == 1 ? processes[0].Id : -1; }
        finally { foreach (Process process in processes) process.Dispose(); }
    }

    private async Task SyncGame()
    {
        if (busy) return;
        int pid = GetGamePid();
        if (pid == observedPid) return;
        running = pid > 0;
        observedPid = pid;
        activeSettings = null;
        if (!running)
        {
            ShowState(ClosedMessage, Muted);
            UpdateAction();
            return;
        }
        try
        {
            busy = true;
            UpdateAction();
            activeSettings = await Task.Run(() => Backend(null, pid));
            if (IsDisposed) return;
            int value = activeSettings.Value;
            if (value == -1) {
                running = false;
                observedPid = -1;
                activeSettings = null;
                ShowState(ClosedMessage, Muted);
            } else {
                if (!hasPreferences && value != Standard) ShowSelectedSettings(value);
                if (hasPreferences && value != SelectedSettings)
                    ShowState(LaunchFromPanel ? "Saved settings ready. Click Apply Rules." :
                        "At the solo battle command menu, click Apply Rules.", Muted);
                else
                    ShowState(value != Standard ? "Draconian Quest rules are active." : StandardMessage, Active);
            }
        }
        catch (Exception ex) { if (!IsDisposed) ShowState(ex.Message, Gold); }
        finally { busy = false; if (!IsDisposed) UpdateAction(); }
    }

    private async Task ApplyRules()
    {
        if (busy || (!LaunchFromPanel && !running)) return;
        int selected = SelectedSettings;
        int pid = observedPid;
        ScheduleSettingsSave();
        SaveSettings();
        busy = true;
        ShowState(running ? "Applying rules…" : "Launching the demo through Steam…", Muted);
        UpdateAction();
        try
        {
            int value = await Task.Run(() => Backend(selected, pid));
            if (IsDisposed) return;
            int currentPid = GetGamePid();
            if (value == -1 || (!LaunchFromPanel && currentPid != pid))
            {
                observedPid = -2;
                running = false;
                activeSettings = null;
                ShowState(ClosedMessage, Muted);
            }
            else
            {
                observedPid = currentPid;
                running = currentPid > 0;
                activeSettings = value;
                ShowState(value != Standard ? "Draconian Quest rules are active." : "Standard rules are active.", Active);
            }
        }
        catch (Exception ex) { if (!IsDisposed) ShowState(ex.Message, Gold); }
        finally { busy = false; if (!IsDisposed) UpdateAction(); }
    }

    private static int Backend(int? settings, int pid)
    {
#if FULL_GAME
        return FullGameSession.ReadOrApply(settings, pid);
#else
        if (!settings.HasValue) return DemoBackend("-Status");
        int value = settings.Value;
        return DemoBackend(String.Format(CultureInfo.InvariantCulture, "-Damage {0} -EnemyDamageTaken {1} -Healing {2}",
            value & 0x1ff, (value >> 9) & 0x7f, (value >> 16) & 0x7f));
#endif
    }

#if !FULL_GAME
    private static int DemoBackend(string args)
    {
        byte[] bytes;
        using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("DraconianBackend"))
        using (var buffer = new MemoryStream())
        {
            if (resource == null) throw new InvalidOperationException("The mod app is incomplete. Extract it again.");
            resource.CopyTo(buffer);
            bytes = buffer.ToArray();
        }
        var start = new ProcessStartInfo {
            FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            Arguments = "-NoLogo -NoProfile -NonInteractive -Command -",
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var process = Process.Start(start))
        {
            string body = Convert.ToBase64String(bytes);
            process.StandardInput.WriteLine("try { $source = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" +
                body + "')).TrimStart([char]0xFEFF); & ([ScriptBlock]::Create($source)) -Machine " + args +
                "; exit 0 } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }");
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(75000))
            {
                process.Kill();
                throw new TimeoutException("The demo did not start in time.");
            }
            int value;
            if (process.ExitCode == 0 && Int32.TryParse(output.Result.Trim(), out value) && (value == -1 || value >= 100)) return value;
            string detail = error.Result;
            if (detail.IndexOf("Unsupported demo version", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidOperationException("This mod needs an update for your demo version.");
            if (detail.IndexOf("Install the Steam demo", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidOperationException("Steam did not start the demo. Check that the Steam demo is installed.");
            throw new InvalidOperationException("Could not configure the demo. Check Steam and try again.");
        }
    }
#endif
}
