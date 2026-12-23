using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("西北农林科技大学实验室安全与考试系统 · 一键刷课")]
[assembly: System.Reflection.AssemblyDescription("西北农林科技大学实验室安全与考试系统刷课脚本 - Windows 桌面版")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace NwafuLabSafetyApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class MainForm : Form
    {
        private TextBox txtToken;
        private TextBox txtLog;
        private Button btnPaste, btnHelp, btnStatus, btnAll, btnLearn, btnPractice, btnExam, btnStop, btnGitHub;
        private CheckBox chkShow, chkRetake, chkDryRun;
        private Label lblAccount, lblLearn, lblPractice, lblExam, lblPoints, lblFooter;
        private ProgressBar pbLearn, pbPractice, pbExam;
        private bool busy = false;
        private CancellationTokenSource cts = null;

        public MainForm()
        {
            BuildUi();
            this.Load += delegate(object sender, EventArgs e) { TryClipboardToken(); };
        }

        private static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        private static Color Cp(string hex) { return ColorTranslator.FromHtml(hex); }

        private void BuildUi()
        {
            this.Text = "西北农林科技大学实验室安全与考试系统 · 一键刷课";
            this.ClientSize = new Size(1060, 800);
            this.MinimumSize = new Size(920, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Cp("#F3F5F8");
            this.Font = new Font("Microsoft YaHei UI", 9.5F);

            var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Cp("#172033"), Padding = new Padding(24, 12, 24, 8) };
            var lblTitle = new Label { Text = "西北农林科技大学 · 实验室安全与考试系统", Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Location = new Point(22, 12) };
            var lblSub = new Label { Text = "一键刷课  |  安全学习 → 刷题练习 → 应知应会考试", Font = new Font("Microsoft YaHei UI", 9.5F), ForeColor = Cp("#9CB3D1"), AutoSize = true, Location = new Point(24, 49) };
            btnGitHub = new Button { Text = "GitHub 项目 ↗", Width = 130, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Cp("#243553"), Cursor = Cursors.Hand, Location = new Point(900, 22), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnGitHub.FlatAppearance.BorderSize = 0;
            btnGitHub.Click += delegate { OpenUrl("https://github.com/uppercrusteve/nwafu-lab-safety-script"); };
            header.Controls.AddRange(new Control[] { lblTitle, lblSub, btnGitHub });
            this.Controls.Add(header);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(16, 10, 16, 8), BackColor = Cp("#F3F5F8") };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));

            var lblTokTitle = new Label { Text = "1) 登录后把 System-Platform-Token 粘贴到这里（也可先复制 token，再点“从剪贴板粘贴”）", ForeColor = Cp("#48566B"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            root.Controls.Add(lblTokTitle, 0, 0);

            var tokenRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300F));
            txtToken = new TextBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 10.5F), Margin = new Padding(0, 3, 8, 3), UseSystemPasswordChar = true };
            tokenRow.Controls.Add(txtToken, 0, 0);
            var tokBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            btnPaste = MakeBtn("从剪贴板粘贴", 108, Cp("#E8EDF4"), Cp("#1F2937"));
            btnHelp = MakeBtn("如何获取 Token", 106, Cp("#E8EDF4"), Cp("#1F2937"));
            chkShow = new CheckBox { Text = "显示", AutoSize = true, Margin = new Padding(4, 8, 0, 0) };
            chkShow.CheckedChanged += delegate { txtToken.UseSystemPasswordChar = !chkShow.Checked; };
            btnPaste.Click += delegate { TryClipboardToken(); };
            btnHelp.Click += delegate { ShowTokenHelp(); };
            tokBtns.Controls.Add(btnPaste); tokBtns.Controls.Add(btnHelp); tokBtns.Controls.Add(chkShow);
            tokenRow.Controls.Add(tokBtns, 1, 0);
            root.Controls.Add(tokenRow, 0, 1);

            var optionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0, 2, 0, 0) };
            chkRetake = new CheckBox { Text = "允许重考（已通过时再开一次考试）", AutoSize = true, ForeColor = Cp("#4B5563"), Margin = new Padding(0, 0, 18, 0) };
            chkDryRun = new CheckBox { Text = "考试只匹配答案、不保存不交卷（dry-run）", AutoSize = true, ForeColor = Cp("#4B5563"), Margin = new Padding(0, 0, 18, 0) };
            optionRow.Controls.Add(chkRetake); optionRow.Controls.Add(chkDryRun);
            root.Controls.Add(optionRow, 0, 2);

            // 状态面板
            var statusPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 5, BackColor = Color.White, Margin = new Padding(0, 4, 0, 4), Padding = new Padding(8, 4, 8, 4) };
            statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128F));
            statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
            for (int i = 0; i < 5; i++) statusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            lblAccount = new Label { Text = "当前账号：—", Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold), ForeColor = Cp("#1F2937"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            statusPanel.Controls.Add(lblAccount, 0, 0); statusPanel.SetColumnSpan(lblAccount, 3);

            statusPanel.Controls.Add(MakeKeyLabel("安全学习"), 0, 1);
            lblLearn = MakeValueLabel("— / — 已学完"); statusPanel.Controls.Add(lblLearn, 1, 1);
            pbLearn = MakeBar(); statusPanel.Controls.Add(pbLearn, 2, 1);

            statusPanel.Controls.Add(MakeKeyLabel("刷题练习"), 0, 2);
            lblPractice = MakeValueLabel("已答 — / —，正确 —，错误 —"); statusPanel.Controls.Add(lblPractice, 1, 2);
            pbPractice = MakeBar(); statusPanel.Controls.Add(pbPractice, 2, 2);

            statusPanel.Controls.Add(MakeKeyLabel("应知应会考试"), 0, 3);
            lblExam = MakeValueLabel("—"); statusPanel.Controls.Add(lblExam, 1, 3);
            pbExam = MakeBar(); statusPanel.Controls.Add(pbExam, 2, 3);

            lblPoints = new Label { Text = "积分 —  ·  已完成学时 —  ·  实验室绑定 —", ForeColor = Cp("#5B6676"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            statusPanel.Controls.Add(lblPoints, 0, 4); statusPanel.SetColumnSpan(lblPoints, 3);
            root.Controls.Add(statusPanel, 0, 3);

            var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0, 6, 0, 0) };
            btnAll = MakeBtn("▶ 一键全部完成（推荐）", 210, Cp("#0E7C66"), Color.White, true);
            btnStatus = MakeBtn("只看状态", 94, Cp("#E8EDF4"), Cp("#1F2937"));
            btnLearn = MakeBtn("只刷学习", 94, Cp("#E8EDF4"), Cp("#1F2937"));
            btnPractice = MakeBtn("只刷题", 88, Cp("#E8EDF4"), Cp("#1F2937"));
            btnExam = MakeBtn("只考试", 88, Cp("#E8EDF4"), Cp("#1F2937"));
            btnStop = MakeBtn("停止", 70, Cp("#FBE9E7"), Cp("#B33A2B"));
            btnStop.Enabled = false;
            btnAll.Click += async delegate { await RunAsync("all"); };
            btnStatus.Click += async delegate { await RunAsync("status"); };
            btnLearn.Click += async delegate { await RunAsync("learn"); };
            btnPractice.Click += async delegate { await RunAsync("practice"); };
            btnExam.Click += async delegate { await RunAsync("exam"); };
            btnStop.Click += delegate { if (cts != null) cts.Cancel(); };
            btns.Controls.AddRange(new Control[] { btnAll, btnStatus, btnLearn, btnPractice, btnExam, btnStop });
            root.Controls.Add(btns, 0, 4);

            txtLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Cp("#0B1220"), ForeColor = Cp("#D1FAE5"), Font = new Font("Consolas", 9.5F), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 3, 0, 4) };
            root.Controls.Add(txtLog, 0, 5);

            lblFooter = new Label { Text = "就绪：粘贴 Token → 点击“一键全部完成”", ForeColor = Cp("#6B7280"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            root.Controls.Add(lblFooter, 0, 6);

            this.Controls.Add(root);
            this.Controls.SetChildIndex(root, 0);

            this.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (busy) { if (cts != null) cts.Cancel(); }
            };
        }

        private Label MakeKeyLabel(string t) { return new Label { Text = t, Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold), ForeColor = Cp("#334155"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }; }
        private Label MakeValueLabel(string t) { return new Label { Text = t, ForeColor = Cp("#1F2937"), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }; }
        private ProgressBar MakeBar() { return new ProgressBar { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100, Value = 0, Height = 16, Margin = new Padding(6, 7, 0, 0), Style = ProgressBarStyle.Continuous }; }

        private Button MakeBtn(string text, int w, Color back, Color fore, bool bold = false)
        {
            var b = new Button { Text = text, Width = w, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 6, 0), Font = new Font("Microsoft YaHei UI", 9.5F, bold ? FontStyle.Bold : FontStyle.Regular), UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void AddLog(string s)
        {
            if (txtLog == null) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(AddLog), s);
                return;
            }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\r\n");
        }

        private void SetFooter(string s) { if (lblFooter.InvokeRequired) { lblFooter.BeginInvoke(new Action<string>(SetFooter), s); return; } lblFooter.Text = s; }

        private void TryClipboardToken()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string c = Clipboard.GetText().Trim();
                    if (Regex.IsMatch(c, "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$"))
                    {
                        txtToken.Text = c;
                        AddLog("已从剪贴板填入 Token。");
                        SetFooter("已读取剪贴板 Token，点击“一键全部完成”即可。");
                    }
                }
            }
            catch { }
        }

        private void ShowTokenHelp()
        {
            string js = "javascript:document.title=document.cookie;void 0";
            try { Clipboard.SetText(js); } catch { }
            string text = "登录 http://labcontrol.nwafu.edu.cn/ 后进入“安全教育与考试系统”的页面。\n\n" +
                          "方法 A（推荐，F12）：按 F12 打开 Console，输入下面这行并回车，返回的 36 位字符串就是 Token（已放到剪贴板）：\n\n" +
                          "document.cookie.match(/System-Platform-Token=([^;]+)/)[1]\n\n" +
                          "方法 B（地址栏）：地址栏粘贴下面这行并回车，标签标题会变成整个 cookie，复制其中 System-Platform-Token= 后面的 36 位：\n\n" +
                          js + "\n\n" +
                          "把 Token 粘贴到本窗口后，点“从剪贴板粘贴”或直接 Ctrl+V。\n" +
                          "Token 过期会提示 5002 未登录：在浏览器刷新登录页后重新取一次。";
            MessageBox.Show(this, text, "如何获取 System-Platform-Token", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async Task RunAsync(string mode)
        {
            if (busy) return;
            string token = txtToken.Text.Trim();
            if (token.Length == 0) { MessageBox.Show(this, "请先粘贴 System-Platform-Token。\n\n点“如何获取 Token”可以查看取 Token 的步骤。", "缺少 Token", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (token.StartsWith("System-Platform-Token=")) token = token.Substring(token.IndexOf('=') + 1);
            token = token.Trim().Trim('"', '\'');

            busy = true;
            cts = new CancellationTokenSource();
            SetButtons(true);
            txtLog.Clear();
            AddLog("开始操作：" + (mode == "all" ? "一键完成（学习 → 刷题 → 考试）" : mode));
            SetFooter("运行中...");

            var api = new ApiClient(token);
            var ops = new LabOps(api, AddLog, cts.Token, 20);
            try
            {
                StatusSummary st0 = await ops.ShowStatus();
                ApplyStatus(st0);
                if (mode != "status")
                {
                    if (mode == "all" || mode == "learn") await ops.DoLearn();
                    if (mode == "all" || mode == "practice") await ops.DoPractice();
                    if (mode == "all" || mode == "exam") await ops.DoExam(chkRetake.Checked, chkDryRun.Checked);

                    StatusSummary st = await ops.ShowStatus();
                    ApplyStatus(st);
                }
                SetFooter("✅ 操作结束");
            }
            catch (OperationCanceledException) { AddLog("已停止。"); SetFooter("已停止"); }
            catch (ApiException ex)
            {
                string msg = ex.Message;
                if (ex.Code == 5002) msg = "Token 无效或已过期，请重新登录并在浏览器页面重新取 Token。";
                AddLog("ERROR: " + msg);
                SetFooter("出错：" + msg);
                MessageBox.Show(this, msg, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                AddLog("ERROR: " + ex.Message);
                SetFooter("出错：" + ex.Message);
                MessageBox.Show(this, ex.Message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                busy = false;
                SetButtons(false);
                if (cts != null) { cts.Dispose(); cts = null; }
            }
        }

        private void ApplyStatus(StatusSummary st)
        {
            if (st.UserName.Length > 0) lblAccount.Text = string.Format("当前账号：{0}（{1}）  ·  {2}  ·  {3}", st.UserName, st.Account, st.DeptName, st.EducationName);
            else lblAccount.Text = "当前账号：未连接";

            lblLearn.Text = string.Format("已学完 {0} / {1} 门，学分 {2:0.0}", st.CwDone, st.CwTotal, st.Credit);
            lblPractice.Text = string.Format("已答 {0} / {1}，正确 {2}，错误 {3}", st.PrAnswered, st.PrTotal, st.PrCorrect, st.PrWrong);
            lblExam.Text = st.ExamPassed ? string.Format("已通过，最高分 {0}，已考 {1} 次", st.MaxScore, st.AttemptCount)
                : (st.ExamHasAttempt ? "进行中" : string.Format("未通过，最高分 {0}", st.MaxScore));
            lblPoints.Text = string.Format("积分 {0:0.##}  ·  已完成学时 {1:0.##}  ·  实验室绑定：{2}", st.TotalPoints, st.CompletedStudyHours, st.BindStatus);

            pbLearn.Value = st.CwTotal > 0 ? Math.Min(100, (int)Math.Round(100.0 * st.CwDone / st.CwTotal)) : 0;
            pbPractice.Value = st.PrTotal > 0 ? Math.Min(100, (int)Math.Round(100.0 * st.PrCorrect / st.PrTotal)) : 0;
            pbExam.Value = st.ExamPassed ? 100 : 0;
        }

        private void SetButtons(bool running)
        {
            btnStatus.Enabled = !running; btnLearn.Enabled = !running; btnPractice.Enabled = !running;
            btnExam.Enabled = !running; btnAll.Enabled = !running; btnStop.Enabled = running;
            btnPaste.Enabled = !running; btnHelp.Enabled = !running; chkRetake.Enabled = !running; chkDryRun.Enabled = !running;
            txtToken.Enabled = !running;
        }
    }
}
