using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace YunyingReleasePublisher
{
    internal sealed class AppInfo
    {
        public string DisplayName;
        public string Key;
        public string AppId;
        public string ApkName;

        public string DropDirectory(string root) { return Path.Combine(root, "待发布", DisplayName); }
        public string ApkPath(string root) { return Path.Combine(DropDirectory(root), ApkName); }
        public string NotesPath(string root) { return Path.Combine(DropDirectory(root), "更新说明.txt"); }
        public string ManifestPath(string root) { return Path.Combine(root, "apps", AppId, "update.json"); }
    }

    internal sealed class PublisherForm : Form
    {
        private readonly string root = Application.StartupPath;
        private readonly AppInfo[] apps = new AppInfo[] {
            new AppInfo { DisplayName = "云影HDR", Key = "云影HDR", AppId = "yunying-hdr", ApkName = "云影HDR.apk" },
            new AppInfo { DisplayName = "云影剧场", Key = "云影剧场", AppId = "yunying-theater", ApkName = "云影剧场.apk" }
        };

        private ComboBox appPicker;
        private Label versionLabel;
        private TextBox apkPathBox;
        private TextBox notesBox;
        private TextBox logBox;
        private Button publishButton;
        private Button checkButton;
        private Process activeProcess;

        private AppInfo CurrentApp { get { return apps[Math.Max(0, appPicker.SelectedIndex)]; } }

        public PublisherForm()
        {
            Text = "云影软件发布工具";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 690);
            MinimumSize = new Size(820, 640);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            BackColor = Color.FromArgb(244, 247, 251);
            BuildInterface();
            appPicker.SelectedIndex = 0;
            AppendLog("欢迎使用云影软件发布工具。请先放入正式签名 APK 并填写更新说明。\r\n");
        }

        private void BuildInterface()
        {
            Panel header = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = Color.FromArgb(28, 47, 78) };
            Label title = new Label { Text = "云影软件发布中心", ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 19F, FontStyle.Bold), AutoSize = true, Location = new Point(24, 12) };
            Label subtitle = new Label { Text = "选择软件 → 放入安装包 → 写更新说明 → 检查并发布", ForeColor = Color.FromArgb(202, 216, 237), AutoSize = true, Location = new Point(27, 49) };
            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            Panel body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 12) };
            Controls.Add(body);
            Controls.Add(header);
            header.BringToFront();

            Label appCaption = new Label { Text = "要发布的软件", AutoSize = true, Location = new Point(2, 10), ForeColor = Color.FromArgb(54, 65, 82) };
            appPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(2, 32), Size = new Size(190, 30), Font = new Font("Microsoft YaHei UI", 10F) };
            appPicker.Items.Add("云影 HDR");
            appPicker.Items.Add("云影剧场");
            appPicker.SelectedIndexChanged += delegate { LoadCurrentApp(); };
            versionLabel = new Label { AutoSize = true, Location = new Point(210, 38), ForeColor = Color.FromArgb(77, 91, 110), Font = new Font("Microsoft YaHei UI", 9F) };
            body.Controls.Add(appCaption);
            body.Controls.Add(appPicker);
            body.Controls.Add(versionLabel);

            GroupBox apkGroup = new GroupBox { Text = "第一步 选择正式安装包", Location = new Point(0, 76), Size = new Size(854, 92), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ForeColor = Color.FromArgb(39, 58, 84) };
            apkPathBox = new TextBox { ReadOnly = true, Location = new Point(14, 34), Size = new Size(545, 27), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.White };
            Button chooseButton = MakeButton("选择 APK…", Color.FromArgb(55, 112, 190));
            chooseButton.Location = new Point(572, 30);
            chooseButton.Size = new Size(118, 34);
            chooseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            chooseButton.Click += ChooseApk;
            Button folderButton = MakeButton("打开文件夹", Color.FromArgb(102, 119, 142));
            folderButton.Location = new Point(701, 30);
            folderButton.Size = new Size(125, 34);
            folderButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            folderButton.Click += delegate { OpenFolder(CurrentApp.DropDirectory(root)); };
            apkGroup.Controls.Add(apkPathBox);
            apkGroup.Controls.Add(chooseButton);
            apkGroup.Controls.Add(folderButton);
            body.Controls.Add(apkGroup);

            GroupBox notesGroup = new GroupBox { Text = "第二步 填写用户看到的更新内容", Location = new Point(0, 178), Size = new Size(854, 146), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ForeColor = Color.FromArgb(39, 58, 84) };
            notesBox = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Location = new Point(14, 26), Size = new Size(812, 105), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Microsoft YaHei UI", 9.5F), BackColor = Color.White };
            notesGroup.Controls.Add(notesBox);
            body.Controls.Add(notesGroup);

            Label hint = new Label { Text = "发布前会自动核对包名、正式签名、版本号、SHA-256 和 GitHub 登录。成功后会上传 APK 并更新在线版本信息。", AutoSize = false, Location = new Point(2, 335), Size = new Size(850, 36), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ForeColor = Color.FromArgb(89, 103, 123) };
            body.Controls.Add(hint);

            checkButton = MakeButton("检查发布资料", Color.FromArgb(102, 119, 142));
            checkButton.Location = new Point(0, 375);
            checkButton.Size = new Size(142, 38);
            checkButton.Click += CheckFiles;
            publishButton = MakeButton("发布到 GitHub", Color.FromArgb(31, 137, 95));
            publishButton.Location = new Point(154, 375);
            publishButton.Size = new Size(156, 38);
            publishButton.Click += Publish;
            body.Controls.Add(checkButton);
            body.Controls.Add(publishButton);

            Label logCaption = new Label { Text = "运行结果", AutoSize = true, Location = new Point(2, 428), ForeColor = Color.FromArgb(39, 58, 84), Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold) };
            logBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Location = new Point(0, 452), Size = new Size(854, 145), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(27, 35, 48), ForeColor = Color.FromArgb(226, 235, 246), Font = new Font("Consolas", 9F) };
            body.Controls.Add(logCaption);
            body.Controls.Add(logBox);
        }

        private Button MakeButton(string text, Color color)
        {
            Button button = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private void LoadCurrentApp()
        {
            if (appPicker.SelectedIndex < 0) return;
            AppInfo app = CurrentApp;
            apkPathBox.Text = app.ApkPath(root);
            string notes = app.NotesPath(root);
            notesBox.Text = File.Exists(notes) ? File.ReadAllText(notes, Encoding.UTF8).Trim() : "";
            string manifestPath = app.ManifestPath(root);
            string current = "当前在线版本资料未找到";
            if (File.Exists(manifestPath))
            {
                string json = File.ReadAllText(manifestPath, Encoding.UTF8);
                Match name = Regex.Match(json, "\\\"versionName\\\"\\s*:\\s*\\\"([^\\\"]+)\\\"");
                Match code = Regex.Match(json, "\\\"versionCode\\\"\\s*:\\s*(\\d+)");
                if (name.Success && code.Success) current = "当前在线版本  " + name.Groups[1].Value + "（" + code.Groups[1].Value + "）";
            }
            versionLabel.Text = current;
            AppendLog("已选择 " + app.DisplayName + "。\r\n");
        }

        private void ChooseApk(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择已经验收的正式签名 APK";
                dialog.Filter = "Android 安装包 (*.apk)|*.apk";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                AppInfo app = CurrentApp;
                string destination = app.ApkPath(root);
                Directory.CreateDirectory(app.DropDirectory(root));
                if (String.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog("安装包已在待发布位置。\r\n");
                    return;
                }
                if (File.Exists(destination) && MessageBox.Show(this, "待发布目录已有 APK。要用选中的文件替换它吗？", "替换待发布安装包", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                File.Copy(dialog.FileName, destination, true);
                apkPathBox.Text = destination;
                AppendLog("已复制安装包到待发布目录：" + destination + "\r\n");
            }
        }

        private void CheckFiles(object sender, EventArgs e)
        {
            AppInfo app = CurrentApp;
            bool apkExists = File.Exists(app.ApkPath(root));
            bool notesPresent = !String.IsNullOrWhiteSpace(notesBox.Text);
            bool scriptExists = File.Exists(Path.Combine(root, "发布.ps1"));
            AppendLog("\r\n检查 " + app.DisplayName + "：\r\n");
            AppendLog((apkExists ? "✓" : "✗") + " 安装包 " + app.ApkPath(root) + "\r\n");
            AppendLog((notesPresent ? "✓" : "✗") + " 更新说明 " + (notesPresent ? "已填写" : "为空") + "\r\n");
            AppendLog((scriptExists ? "✓" : "✗") + " 发布流程脚本 " + (scriptExists ? "已找到" : "缺失") + "\r\n");
            AppendLog("正式包名、签名和版本递增会在真正发布前继续核验。\r\n");
            if (!apkExists || !notesPresent || !scriptExists) MessageBox.Show(this, "资料还不完整，请按运行结果提示补齐。", "检查未通过", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else MessageBox.Show(this, "基本资料齐全。点击“发布到 GitHub”后还会执行正式校验。", "检查完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void Publish(object sender, EventArgs e)
        {
            AppInfo app = CurrentApp;
            if (!File.Exists(app.ApkPath(root))) { MessageBox.Show(this, "先选择 APK 并放入待发布目录。", "缺少安装包", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (String.IsNullOrWhiteSpace(notesBox.Text)) { MessageBox.Show(this, "请填写更新说明。", "缺少更新说明", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string question = "即将发布 " + app.DisplayName + " 到公开 GitHub 仓库。\r\n\r\n发布前将核对 APK 包名、正式签名和版本号。继续吗？";
            if (MessageBox.Show(this, question, "确认发布", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            File.WriteAllText(app.NotesPath(root), notesBox.Text.Trim() + Environment.NewLine, new UTF8Encoding(true));
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            string script = Path.Combine(root, "发布.ps1");
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = powershell;
            start.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -软件 \"" + app.Key + "\"";
            start.WorkingDirectory = root;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;

            try
            {
                activeProcess = new Process();
                activeProcess.StartInfo = start;
                activeProcess.EnableRaisingEvents = true;
                activeProcess.OutputDataReceived += delegate(object s, DataReceivedEventArgs args) { if (args.Data != null) AppendLog(args.Data + "\r\n"); };
                activeProcess.ErrorDataReceived += delegate(object s, DataReceivedEventArgs args) { if (args.Data != null) AppendLog(args.Data + "\r\n"); };
                activeProcess.Exited += delegate { BeginInvoke((MethodInvoker)delegate {
                    bool success = activeProcess.ExitCode == 0;
                    AppendLog(success ? "\r\n发布脚本已完成。\r\n" : "\r\n发布脚本退出，代码 " + activeProcess.ExitCode + "。请查看上方原因。\r\n");
                    SetBusy(false);
                    if (success) LoadCurrentApp();
                }); };
                SetBusy(true);
                AppendLog("\r\n开始执行正式发布流程……\r\n");
                activeProcess.Start();
                activeProcess.BeginOutputReadLine();
                activeProcess.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                SetBusy(false);
                AppendLog("无法启动发布流程：" + ex.Message + "\r\n");
                MessageBox.Show(this, ex.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetBusy(bool busy)
        {
            appPicker.Enabled = !busy;
            checkButton.Enabled = !busy;
            publishButton.Enabled = !busy;
            publishButton.Text = busy ? "正在发布…" : "发布到 GitHub";
        }

        private void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            Process.Start("explorer.exe", "\"" + path + "\"");
        }

        private void AppendLog(string text)
        {
            if (logBox == null || logBox.IsDisposed) return;
            if (logBox.InvokeRequired)
            {
                try { logBox.BeginInvoke((MethodInvoker)delegate { AppendLog(text); }); } catch { }
                return;
            }
            logBox.AppendText(text);
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string script = Path.Combine(Application.StartupPath, "发布.ps1");
            if (!File.Exists(script))
            {
                MessageBox.Show("找不到发布.ps1。请把本程序放在软件发布仓库根目录运行。", "文件缺失", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Application.Run(new PublisherForm());
        }
    }
}
