using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FixedRegionCapture
{
    internal static class Program
    {
        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(ProcessDpiAwareness awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private enum ProcessDpiAwareness
        {
            ProcessDpiUnaware = 0,
            ProcessSystemDpiAware = 1,
            ProcessPerMonitorDpiAware = 2
        }

        [STAThread]
        private static void Main()
        {
            try { SetProcessDpiAwareness(ProcessDpiAwareness.ProcessPerMonitorDpiAware); }
            catch (DllNotFoundException) { SetProcessDPIAware(); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public sealed class MainForm : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int CaptureHotkeyId = 1001;
        private const int QuitHotkeyId = 1002;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Button startButton;
        private readonly Button exitButton;
        private readonly Label statusLabel;
        private readonly Label countLabel;

        private SessionSettings currentSettings;
        private Rectangle captureRegion;
        private int nextNumber;
        private int capturedCount;
        private bool sessionActive;
        private SessionStatusForm sessionStatus;

        public MainForm()
        {
            Text = "ArchiveSnap";
            ClientSize = new Size(640, 300);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Icon = SystemIcons.Application;

            var titleLabel = new Label
            {
                Text = "ArchiveSnap",
                Font = new Font("Segoe UI", 18F, FontStyle.Bold),
                AutoSize = false,
                Left = 20,
                Top = 34,
                Width = 600,
                Height = 45,
                TextAlign = ContentAlignment.MiddleCenter
            };

            startButton = new Button
            {
                Text = "Start a Session",
                Width = 190,
                Height = 48,
                Left = 225,
                Top = 105,
                Font = new Font("Segoe UI", 11F)
            };
            startButton.Click += StartButton_Click;

            exitButton = new Button
            {
                Text = "Quit and Exit",
                Width = 190,
                Height = 48,
                Left = 225,
                Top = 165,
                Font = new Font("Segoe UI", 11F)
            };
            exitButton.Click += (s, e) => Close();

            statusLabel = new Label
            {
                Text = "Ready",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Left = 25,
                Top = 228,
                Width = 590,
                Height = 25,
                Font = new Font("Segoe UI", 10F)
            };

            countLabel = new Label
            {
                Text = "",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Left = 25,
                Top = 256,
                Width = 590,
                Height = 24,
                Font = new Font("Segoe UI", 9F)
            };

            Controls.AddRange(new Control[] { titleLabel, startButton, exitButton, statusLabel, countLabel });
            FormClosing += MainForm_FormClosing;
        }

        private void StartButton_Click(object sender, EventArgs e)
        {
            using (var dialog = new SessionSetupForm())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                currentSettings = dialog.Settings;
                SettingsStore.Save(currentSettings);
            }

            var selectedScreen = Screen.AllScreens[currentSettings.MonitorIndex];
            using (var selector = new RegionSelectorForm(selectedScreen.Bounds))
            {
                Hide();
                var result = selector.ShowDialog();
                Show();
                Activate();

                if (result != DialogResult.OK || selector.SelectedRegion.Width < 2 || selector.SelectedRegion.Height < 2)
                {
                    MessageBox.Show(this, "No valid region was selected.", "Session Cancelled",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                captureRegion = selector.SelectedRegion;
            }

            nextNumber = FindNextNumber(currentSettings.SaveFolder, currentSettings.Prefix, currentSettings.Extension);
            capturedCount = 0;
            if (!RegisterHotkeys()) return;

            sessionActive = true;
            startButton.Enabled = false;
            exitButton.Enabled = false;
            statusLabel.Text = "Session active";
            countLabel.Text = "Images captured: 0";

            sessionStatus = new SessionStatusForm(currentSettings, captureRegion, nextNumber, EndSession);
            sessionStatus.Show();
            Hide();
        }

        private bool RegisterHotkeys()
        {
            UnregisterHotkeys();
            bool captureOk = RegisterHotKey(Handle, CaptureHotkeyId, MOD_NOREPEAT, (uint)currentSettings.CaptureKey);
            bool quitOk = RegisterHotKey(Handle, QuitHotkeyId, MOD_NOREPEAT, (uint)currentSettings.QuitKey);

            if (!captureOk || !quitOk)
            {
                UnregisterHotkeys();
                MessageBox.Show(this,
                    "One of the selected keys could not be registered. It may already be used by another application.\n\nPlease choose different keys.",
                    "Hotkey Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            return true;
        }

        private void UnregisterHotkeys()
        {
            if (!IsHandleCreated) return;
            UnregisterHotKey(Handle, CaptureHotkeyId);
            UnregisterHotKey(Handle, QuitHotkeyId);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && sessionActive)
            {
                int id = m.WParam.ToInt32();
                if (id == CaptureHotkeyId) { CaptureImage(); return; }
                if (id == QuitHotkeyId) { EndSession(); return; }
            }
            base.WndProc(ref m);
        }

        private void CaptureImage()
        {
            string fileName = FormatFileName(currentSettings.Prefix, nextNumber, currentSettings.Extension);
            string fullPath = Path.Combine(currentSettings.SaveFolder, fileName);

            try
            {
                if (sessionStatus != null) sessionStatus.Hide();
                Application.DoEvents();

                using (var bitmap = new Bitmap(captureRegion.Width, captureRegion.Height, PixelFormat.Format24bppRgb))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(captureRegion.Left, captureRegion.Top, 0, 0, captureRegion.Size,
                        CopyPixelOperation.SourceCopy);
                    SaveBitmap(bitmap, fullPath, currentSettings.Extension, currentSettings.JpegQuality);
                }

                nextNumber++;
                capturedCount++;
                countLabel.Text = string.Format("Images captured: {0}   Last file: {1}", capturedCount, fileName);
                if (sessionStatus != null)
                {
                    sessionStatus.UpdateStatus(capturedCount, nextNumber, fileName);
                    sessionStatus.Show();
                }

                if (currentSettings.Confirmation == ConfirmationMode.Beep || currentSettings.Confirmation == ConfirmationMode.Both)
                    System.Media.SystemSounds.Asterisk.Play();
                if (currentSettings.Confirmation == ConfirmationMode.Message || currentSettings.Confirmation == ConfirmationMode.Both)
                    ShowTemporaryNotice("Saved " + fileName);
            }
            catch (Exception ex)
            {
                if (sessionStatus != null) sessionStatus.Show();
                MessageBox.Show(this, "The screenshot could not be saved:\n\n" + ex.Message,
                    "Capture Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void SaveBitmap(Bitmap bitmap, string path, string extension, long jpegQuality)
        {
            switch (extension.ToLowerInvariant())
            {
                case "jpg":
                case "jpeg":
                    var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var parameters = new EncoderParameters(1))
                    {
                        parameters.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, jpegQuality);
                        bitmap.Save(path, codec, parameters);
                    }
                    break;
                case "bmp": bitmap.Save(path, ImageFormat.Bmp); break;
                case "gif": bitmap.Save(path, ImageFormat.Gif); break;
                case "tif":
                case "tiff": bitmap.Save(path, ImageFormat.Tiff); break;
                default: bitmap.Save(path, ImageFormat.Png); break;
            }
        }

        private void ShowTemporaryNotice(string message)
        {
            var notice = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false,
                TopMost = true,
                BackColor = Color.FromArgb(35, 35, 35),
                Opacity = 0.9,
                Width = 320,
                Height = 55
            };
            var area = Screen.FromRectangle(captureRegion).WorkingArea;
            notice.Left = area.Right - notice.Width - 20;
            notice.Top = area.Bottom - notice.Height - 20;
            notice.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                Text = message,
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 10F)
            });
            var timer = new Timer { Interval = 900 };
            timer.Tick += (s, e) => { timer.Stop(); timer.Dispose(); notice.Close(); notice.Dispose(); };
            notice.Shown += (s, e) => timer.Start();
            notice.Show();
        }

        private void EndSession()
        {
            if (!sessionActive) return;
            UnregisterHotkeys();
            sessionActive = false;
            if (sessionStatus != null)
            {
                sessionStatus.CloseForSessionEnd();
                sessionStatus.Dispose();
                sessionStatus = null;
            }
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            startButton.Enabled = true;
            exitButton.Enabled = true;
            statusLabel.Text = "Ready";
            countLabel.Text = string.Format("Last session: {0} image{1} saved to {2}",
                capturedCount, capturedCount == 1 ? "" : "s", currentSettings.SaveFolder);
        }

        public static int FindNextNumber(string folder, string prefix, string extension)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return 1;
            int highest = 0;
            var regex = new Regex("^" + Regex.Escape(prefix) + "(\\d+)\\." + Regex.Escape(extension) + "$", RegexOptions.IgnoreCase);
            foreach (string path in Directory.GetFiles(folder, prefix + "*." + extension))
            {
                var match = regex.Match(Path.GetFileName(path));
                int number;
                if (match.Success && int.TryParse(match.Groups[1].Value, out number)) highest = Math.Max(highest, number);
            }
            return highest + 1;
        }

        public static string FormatFileName(string prefix, int number, string extension)
        {
            return string.Format("{0}{1:D4}.{2}", prefix, number, extension);
        }

        public static string KeyDisplayName(Keys key)
        {
            if (key == Keys.Space) return "Spacebar";
            if (key == Keys.Escape) return "Escape";
            return key.ToString();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            UnregisterHotkeys();
            if (sessionStatus != null) sessionStatus.CloseForSessionEnd();
        }
    }

    public sealed class SessionSetupForm : Form
    {
        private readonly TextBox folderBox;
        private readonly TextBox prefixBox;
        private readonly ComboBox formatBox;
        private readonly ComboBox monitorBox;
        private readonly ComboBox captureKeyBox;
        private readonly ComboBox quitKeyBox;
        private readonly ComboBox confirmationBox;
        private readonly Label nextFileValue;
        private readonly Button okButton;
        private readonly List<KeyChoice> keyChoices;

        public SessionSettings Settings { get; private set; }

        public SessionSetupForm()
        {
            Text = "Session Setup";
            ClientSize = new Size(720, 535);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 9.5F);

            int labelLeft = 30;
            int controlLeft = 205;
            int top = 32;
            int gap = 49;

            Controls.Add(MakeLabel("Image save folder:", labelLeft, top));
            folderBox = new TextBox { Left = controlLeft, Top = top - 3, Width = 340 };
            var browseButton = new Button { Text = "Browse...", Left = 575, Top = top - 5, Width = 115, Height = 32 };
            browseButton.Click += BrowseButton_Click;
            Controls.AddRange(new Control[] { folderBox, browseButton });

            top += gap;
            Controls.Add(MakeLabel("Filename prefix:", labelLeft, top));
            prefixBox = new TextBox { Left = controlLeft, Top = top - 3, Width = 250 };
            Controls.Add(prefixBox);

            top += gap;
            Controls.Add(MakeLabel("Image format:", labelLeft, top));
            formatBox = MakeCombo(controlLeft, top - 5, new[] { "png", "jpg", "bmp", "gif", "tiff" }, 0, 160);
            Controls.Add(formatBox);

            top += gap;
            Controls.Add(MakeLabel("Monitor:", labelLeft, top));
            monitorBox = new ComboBox { Left = controlLeft, Top = top - 5, Width = 485, DropDownStyle = ComboBoxStyle.DropDownList };
            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                var s = Screen.AllScreens[i];
                monitorBox.Items.Add(string.Format("Monitor {0}: {1} x {2}{3}", i + 1, s.Bounds.Width, s.Bounds.Height, s.Primary ? " (Primary)" : ""));
            }
            Controls.Add(monitorBox);

            keyChoices = BuildKeyChoices();
            top += gap;
            Controls.Add(MakeLabel("Capture key:", labelLeft, top));
            captureKeyBox = MakeKeyCombo(controlLeft, top - 5, keyChoices, Keys.Space);
            Controls.Add(captureKeyBox);

            top += gap;
            Controls.Add(MakeLabel("End-session key:", labelLeft, top));
            quitKeyBox = MakeKeyCombo(controlLeft, top - 5, keyChoices, Keys.Escape);
            Controls.Add(quitKeyBox);

            top += gap;
            Controls.Add(MakeLabel("Capture confirmation:", labelLeft, top));
            confirmationBox = MakeCombo(controlLeft, top - 5,
                new[] { "Beep", "On-screen message", "Beep and message", "None" }, 0, 250);
            Controls.Add(confirmationBox);

            var separator = new Label { Left = 25, Top = 380, Width = 665, Height = 1, BorderStyle = BorderStyle.Fixed3D };
            Controls.Add(separator);
            Controls.Add(new Label { Text = "Next file:", Left = 32, Top = 400, Width = 95, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) });
            nextFileValue = new Label { Text = "—", Left = 125, Top = 398, Width = 555, Height = 32, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.RoyalBlue, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
            Controls.Add(nextFileValue);

            var defaultsButton = new Button { Text = "Defaults", Left = 30, Top = 465, Width = 105, Height = 38 };
            defaultsButton.Click += DefaultsButton_Click;
            okButton = new Button { Text = "Select Region and Continue", Left = 315, Top = 465, Width = 255, Height = 38 };
            okButton.Click += OkButton_Click;
            var cancelButton = new Button { Text = "Cancel", Left = 585, Top = 465, Width = 105, Height = 38, DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { defaultsButton, okButton, cancelButton });
            AcceptButton = okButton;
            CancelButton = cancelButton;

            folderBox.TextChanged += (s, e) => UpdateNextFilePreview();
            prefixBox.TextChanged += (s, e) => UpdateNextFilePreview();
            formatBox.SelectedIndexChanged += (s, e) => UpdateNextFilePreview();

            ApplySavedSettings(SettingsStore.Load());
            UpdateNextFilePreview();
        }

        private static Label MakeLabel(string text, int left, int top)
        {
            return new Label { Text = text, Left = left, Top = top, Width = 165, Height = 24, Font = new Font("Segoe UI", 9.5F) };
        }

        private static ComboBox MakeCombo(int left, int top, IEnumerable<string> items, int selected, int width)
        {
            var combo = new ComboBox { Left = left, Top = top, Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.AddRange(items.Cast<object>().ToArray());
            combo.SelectedIndex = selected;
            return combo;
        }

        private static ComboBox MakeKeyCombo(int left, int top, IList<KeyChoice> choices, Keys selectedKey)
        {
            var combo = new ComboBox { Left = left, Top = top, Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var choice in choices) combo.Items.Add(choice);
            SelectKey(combo, selectedKey);
            return combo;
        }

        private static void SelectKey(ComboBox combo, Keys key)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                var choice = combo.Items[i] as KeyChoice;
                if (choice != null && choice.Key == key) { combo.SelectedIndex = i; return; }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private static List<KeyChoice> BuildKeyChoices()
        {
            var list = new List<KeyChoice>
            {
                new KeyChoice("Spacebar", Keys.Space), new KeyChoice("Escape", Keys.Escape),
                new KeyChoice("Enter", Keys.Enter), new KeyChoice("Tab", Keys.Tab), new KeyChoice("Backspace", Keys.Back)
            };
            for (Keys key = Keys.F1; key <= Keys.F12; key++) list.Add(new KeyChoice(key.ToString(), key));
            for (char c = 'A'; c <= 'Z'; c++) list.Add(new KeyChoice(c.ToString(), (Keys)c));
            for (char c = '0'; c <= '9'; c++) list.Add(new KeyChoice(c.ToString(), (Keys)c));
            return list;
        }

        private void ApplySavedSettings(SessionSettings saved)
        {
            if (saved == null) { ApplyDefaults(); return; }
            folderBox.Text = Directory.Exists(saved.SaveFolder) ? saved.SaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            prefixBox.Text = string.IsNullOrWhiteSpace(saved.Prefix) ? "Image_" : saved.Prefix;
            int formatIndex = formatBox.Items.IndexOf(saved.Extension);
            formatBox.SelectedIndex = formatIndex >= 0 ? formatIndex : 0;
            monitorBox.SelectedIndex = saved.MonitorIndex >= 0 && saved.MonitorIndex < monitorBox.Items.Count ? saved.MonitorIndex : 0;
            SelectKey(captureKeyBox, saved.CaptureKey);
            SelectKey(quitKeyBox, saved.QuitKey);
            confirmationBox.SelectedIndex = (int)saved.Confirmation >= 0 && (int)saved.Confirmation < confirmationBox.Items.Count ? (int)saved.Confirmation : 0;
        }

        private void ApplyDefaults()
        {
            folderBox.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            prefixBox.Text = "Image_";
            formatBox.SelectedIndex = 0;
            monitorBox.SelectedIndex = 0;
            SelectKey(captureKeyBox, Keys.Space);
            SelectKey(quitKeyBox, Keys.Escape);
            confirmationBox.SelectedIndex = 0;
            UpdateNextFilePreview();
        }

        private void DefaultsButton_Click(object sender, EventArgs e) { ApplyDefaults(); }

        private void BrowseButton_Click(object sender, EventArgs e)
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose where screenshots will be saved", SelectedPath = folderBox.Text })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
            }
        }

        private void UpdateNextFilePreview()
        {
            if (nextFileValue == null || formatBox.SelectedItem == null) return;
            string folder = folderBox.Text.Trim();
            string prefix = prefixBox.Text.Trim();
            string extension = formatBox.SelectedItem.ToString();
            if (string.IsNullOrWhiteSpace(prefix)) { nextFileValue.Text = "Enter a filename prefix"; return; }
            int number = MainForm.FindNextNumber(folder, prefix, extension);
            nextFileValue.Text = MainForm.FormatFileName(prefix, number, extension);
        }

        private void OkButton_Click(object sender, EventArgs e)
        {
            string folder = folderBox.Text.Trim();
            string prefix = prefixBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                MessageBox.Show(this, "Please choose an existing save folder.", "Missing Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(prefix) || prefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show(this, "Please enter a valid filename prefix.", "Invalid Prefix", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var captureChoice = (KeyChoice)captureKeyBox.SelectedItem;
            var quitChoice = (KeyChoice)quitKeyBox.SelectedItem;
            if (captureChoice.Key == quitChoice.Key)
            {
                MessageBox.Show(this, "The capture key and end-session key must be different.", "Duplicate Keys", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Settings = new SessionSettings
            {
                SaveFolder = folder,
                Prefix = prefix,
                Extension = formatBox.SelectedItem.ToString(),
                MonitorIndex = monitorBox.SelectedIndex,
                CaptureKey = captureChoice.Key,
                QuitKey = quitChoice.Key,
                Confirmation = (ConfirmationMode)confirmationBox.SelectedIndex,
                JpegQuality = 90L
            };
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public sealed class SessionStatusForm : Form
    {
        private readonly SessionSettings settings;
        private readonly Label nextValue;
        private readonly Label countValue;
        private readonly Label lastValue;
        private bool closingAllowed;

        public SessionStatusForm(SessionSettings settings, Rectangle captureRegion, int nextNumber, Action endSession)
        {
            this.settings = settings;
            Text = "ArchiveSnap - Screenshot Session";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = true;
            TopMost = true;
            Font = new Font("Segoe UI", 9.5F);

            Rectangle area = Screen.FromRectangle(captureRegion).WorkingArea;
            const int minimumClientWidth = 520;
            int maximumClientWidth = Math.Min(1000, Math.Max(minimumClientWidth, area.Width - 60));
            const int labelLeft = 24;
            const int labelWidth = 92;
            const int valueLeft = 126;
            const int rightMargin = 24;

            int measuredPathWidth = TextRenderer.MeasureText(
                settings.SaveFolder,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

            int desiredClientWidth = valueLeft + measuredPathWidth + rightMargin + 8;
            int clientWidth = Math.Max(minimumClientWidth, Math.Min(maximumClientWidth, desiredClientWidth));
            int valueWidth = clientWidth - valueLeft - rightMargin;

            int measuredPathHeight = TextRenderer.MeasureText(
                settings.SaveFolder,
                Font,
                new Size(valueWidth, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            int folderHeight = Math.Max(24, Math.Min(66, measuredPathHeight + 4));

            int titleTop = 18;
            int titleHeight = 38;
            int folderTop = titleTop + titleHeight + 16;
            int nextTop = folderTop + folderHeight + 12;
            int capturedTop = nextTop + 32;
            int lastTop = capturedTop + 31;
            int keysTop = lastTop + 32;
            int buttonTop = keysTop + 36;
            int clientHeight = buttonTop + 48;

            ClientSize = new Size(clientWidth, clientHeight);
            StartPosition = FormStartPosition.Manual;
            Left = Math.Max(area.Left, area.Right - Width - 20);
            Top = Math.Max(area.Top, area.Top + 20);

            var heading = new Label
            {
                Text = "Screenshot Session",
                Left = 16,
                Top = titleTop,
                Width = clientWidth - 32,
                Height = titleHeight,
                Font = new Font("Segoe UI", 16F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = false
            };
            Controls.Add(heading);

            Controls.Add(new Label
            {
                Text = "Folder:",
                Left = labelLeft,
                Top = folderTop,
                Width = labelWidth,
                Height = 24,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.TopLeft
            });

            Controls.Add(new Label
            {
                Text = settings.SaveFolder,
                Left = valueLeft,
                Top = folderTop,
                Width = valueWidth,
                Height = folderHeight,
                AutoEllipsis = false,
                AutoSize = false,
                UseMnemonic = false
            });

            Controls.Add(new Label
            {
                Text = "Next:",
                Left = labelLeft,
                Top = nextTop,
                Width = labelWidth,
                Height = 24,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            });

            nextValue = new Label
            {
                Text = MainForm.FormatFileName(settings.Prefix, nextNumber, settings.Extension),
                Left = valueLeft,
                Top = nextTop,
                Width = valueWidth,
                Height = 24,
                ForeColor = Color.RoyalBlue,
                AutoEllipsis = true
            };
            Controls.Add(nextValue);

            Controls.Add(new Label
            {
                Text = "Captured:",
                Left = labelLeft,
                Top = capturedTop,
                Width = labelWidth,
                Height = 24,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            });

            countValue = new Label
            {
                Text = "0",
                Left = valueLeft,
                Top = capturedTop,
                Width = valueWidth,
                Height = 24
            };
            Controls.Add(countValue);

            lastValue = new Label
            {
                Text = "",
                Left = labelLeft,
                Top = lastTop,
                Width = clientWidth - (labelLeft * 2),
                Height = 24,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(lastValue);

            Controls.Add(new Label
            {
                Text = string.Format("{0} = Capture     {1} = End session", MainForm.KeyDisplayName(settings.CaptureKey), MainForm.KeyDisplayName(settings.QuitKey)),
                Left = labelLeft,
                Top = keysTop,
                Width = clientWidth - (labelLeft * 2),
                Height = 26,
                TextAlign = ContentAlignment.MiddleCenter
            });

            var endButton = new Button
            {
                Text = "End Session",
                Width = 128,
                Height = 32,
                Left = (clientWidth - 128) / 2,
                Top = buttonTop
            };
            endButton.Click += (s, e) => endSession();
            Controls.Add(endButton);

            FormClosing += (s, e) =>
            {
                if (!closingAllowed && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    endSession();
                }
            };
        }

        public void CloseForSessionEnd()
        {
            closingAllowed = true;
            Close();
        }

        public void UpdateStatus(int count, int nextNumber, string lastFile)
        {
            countValue.Text = count.ToString();
            nextValue.Text = MainForm.FormatFileName(settings.Prefix, nextNumber, settings.Extension);
            lastValue.Text = "Last saved: " + lastFile;
        }
    }

    public sealed class RegionSelectorForm : Form
    {
        private Point startPoint;
        private Point currentPoint;
        private bool dragging;
        private Rectangle localSelection;
        private readonly Rectangle monitorBounds;
        public Rectangle SelectedRegion { get; private set; }

        public RegionSelectorForm(Rectangle bounds)
        {
            monitorBounds = bounds;
            Bounds = bounds;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
            Opacity = 0.28;
            DoubleBuffered = true;
            KeyPreview = true;
            MouseDown += Selector_MouseDown;
            MouseMove += Selector_MouseMove;
            MouseUp += Selector_MouseUp;
            KeyDown += Selector_KeyDown;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (localSelection.Width > 0 && localSelection.Height > 0)
            {
                using (var fill = new SolidBrush(Color.FromArgb(90, Color.White)))
                using (var pen = new Pen(Color.Red, 2F))
                {
                    pen.DashStyle = DashStyle.Dash;
                    e.Graphics.FillRectangle(fill, localSelection);
                    e.Graphics.DrawRectangle(pen, localSelection);
                }
            }
            using (var font = new Font("Segoe UI", 13F, FontStyle.Bold))
            using (var bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
            using (var fg = new SolidBrush(Color.White))
            {
                const string text = "Drag to select the fixed capture region. Press Esc to cancel.";
                SizeF size = e.Graphics.MeasureString(text, font);
                var rect = new RectangleF(20, 20, size.Width + 24, size.Height + 16);
                e.Graphics.FillRectangle(bg, rect);
                e.Graphics.DrawString(text, font, fg, 32, 28);
            }
        }

        private void Selector_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true; startPoint = e.Location; currentPoint = e.Location; localSelection = Rectangle.Empty; Invalidate();
        }

        private void Selector_MouseMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            currentPoint = e.Location; localSelection = Normalize(startPoint, currentPoint); Invalidate();
        }

        private void Selector_MouseUp(object sender, MouseEventArgs e)
        {
            if (!dragging || e.Button != MouseButtons.Left) return;
            dragging = false; currentPoint = e.Location; localSelection = Normalize(startPoint, currentPoint);
            if (localSelection.Width >= 2 && localSelection.Height >= 2)
            {
                SelectedRegion = new Rectangle(monitorBounds.Left + localSelection.Left, monitorBounds.Top + localSelection.Top, localSelection.Width, localSelection.Height);
                DialogResult = DialogResult.OK; Close();
            }
        }

        private void Selector_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
    }

    public static class SettingsStore
    {
        private static string SettingsPath
        {
            get
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FixedRegionScreenshotCapture");
                Directory.CreateDirectory(folder);
                return Path.Combine(folder, "settings.txt");
            }
        }

        public static void Save(SessionSettings settings)
        {
            try
            {
                var lines = new[]
                {
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(settings.SaveFolder ?? "")),
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(settings.Prefix ?? "Image_")),
                    settings.Extension ?? "png",
                    settings.MonitorIndex.ToString(),
                    ((int)settings.CaptureKey).ToString(),
                    ((int)settings.QuitKey).ToString(),
                    ((int)settings.Confirmation).ToString(),
                    settings.JpegQuality.ToString()
                };
                File.WriteAllLines(SettingsPath, lines);
            }
            catch { }
        }

        public static SessionSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return null;
                string[] lines = File.ReadAllLines(SettingsPath);
                if (lines.Length < 8) return null;
                return new SessionSettings
                {
                    SaveFolder = Encoding.UTF8.GetString(Convert.FromBase64String(lines[0])),
                    Prefix = Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])),
                    Extension = lines[2],
                    MonitorIndex = int.Parse(lines[3]),
                    CaptureKey = (Keys)int.Parse(lines[4]),
                    QuitKey = (Keys)int.Parse(lines[5]),
                    Confirmation = (ConfirmationMode)int.Parse(lines[6]),
                    JpegQuality = long.Parse(lines[7])
                };
            }
            catch { return null; }
        }
    }

    public sealed class SessionSettings
    {
        public string SaveFolder { get; set; }
        public string Prefix { get; set; }
        public string Extension { get; set; }
        public int MonitorIndex { get; set; }
        public Keys CaptureKey { get; set; }
        public Keys QuitKey { get; set; }
        public ConfirmationMode Confirmation { get; set; }
        public long JpegQuality { get; set; }
    }

    public enum ConfirmationMode { Beep = 0, Message = 1, Both = 2, None = 3 }

    public sealed class KeyChoice
    {
        public string Name { get; private set; }
        public Keys Key { get; private set; }
        public KeyChoice(string name, Keys key) { Name = name; Key = key; }
        public override string ToString() { return Name; }
    }
}
