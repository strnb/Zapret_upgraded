using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ZapretTray
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (Mutex m = new Mutex(true, "ZapretTrayMutex", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
        }
    }

    class TrayContext : ApplicationContext
    {
        const string SVC = "zapret";
        const long LOG_CAP = 2 * 1024 * 1024;

        string root;
        string logPath;
        string debugLogPath;
        string helperPath;

        NotifyIcon ni;
        ToolStripMenuItem statusItem;
        ToolStripMenuItem toggleItem;
        ToolStripMenuItem restartItem;
        ToolStripMenuItem debugItem;
        ToolStripMenuItem strategiesMenu;
        Icon iconOn;
        Icon iconOff;
        System.Windows.Forms.Timer uiTimer;
        System.Windows.Forms.Timer hbTimer;
        string lastState = "";

        public TrayContext()
        {
            root = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
            logPath = Path.Combine(root, "logs\\zapret.log");
            debugLogPath = Path.Combine(root, "logs\\winws-debug.log");
            helperPath = Path.Combine(root, "set_strategy.cmd");
            Directory.CreateDirectory(Path.Combine(root, "logs"));

            iconOn = MakeIcon(Color.FromArgb(46, 204, 113));
            iconOff = MakeIcon(Color.FromArgb(231, 76, 60));

            ContextMenuStrip menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem(); statusItem.Enabled = false;
            toggleItem = new ToolStripMenuItem(); toggleItem.Click += delegate { Toggle(); };
            restartItem = new ToolStripMenuItem("Перезапустить службу"); restartItem.Click += delegate { Restart(); };
            strategiesMenu = new ToolStripMenuItem("Стратегия");
            debugItem = new ToolStripMenuItem(); debugItem.Click += delegate { ToggleDebug(); };
            ToolStripMenuItem openLog = new ToolStripMenuItem("Открыть лог"); openLog.Click += delegate { OpenFile(logPath); };
            ToolStripMenuItem openDbg = new ToolStripMenuItem("Открыть debug-лог"); openDbg.Click += delegate { OpenFile(debugLogPath); };
            ToolStripMenuItem openFolder = new ToolStripMenuItem("Открыть папку"); openFolder.Click += delegate { try { Process.Start("explorer.exe", root); } catch (Exception) { } };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Закрыть значок"); exitItem.Click += delegate { ExitThread(); };

            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(toggleItem);
            menu.Items.Add(restartItem);
            menu.Items.Add(strategiesMenu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(debugItem);
            menu.Items.Add(openLog);
            menu.Items.Add(openDbg);
            menu.Items.Add(openFolder);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += delegate { BuildStrategies(); Refresh(false); };

            ni = new NotifyIcon();
            ni.Icon = iconOff; ni.Visible = true; ni.Text = "Zapret";
            ni.ContextMenuStrip = menu;
            ni.DoubleClick += delegate { Toggle(); };

            uiTimer = new System.Windows.Forms.Timer(); uiTimer.Interval = 3000;
            uiTimer.Tick += delegate { Refresh(false); }; uiTimer.Start();
            hbTimer = new System.Windows.Forms.Timer(); hbTimer.Interval = 60000;
            hbTimer.Tick += delegate { Heartbeat(); }; hbTimer.Start();

            Log("tray started");
            Refresh(false);
        }

        static Icon MakeIcon(Color c)
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
                using (SolidBrush br = new SolidBrush(c))
                using (Pen p = new Pen(Color.White, 1.5f))
                { g.FillEllipse(br, 1.5f, 1.5f, 13f, 13f); g.DrawEllipse(p, 1.5f, 1.5f, 13f, 13f); }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        string RegStr(string name)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret"))
                { if (k != null) { object v = k.GetValue(name); return v == null ? "" : v.ToString(); } }
            }
            catch (Exception) { }
            return "";
        }

        string GetState()
        {
            try
            {
                using (ServiceController sc = new ServiceController(SVC))
                {
                    ServiceControllerStatus s = sc.Status;
                    if (s == ServiceControllerStatus.Running) return "RUNNING";
                    if (s == ServiceControllerStatus.Stopped) return "STOPPED";
                    return s.ToString();
                }
            }
            catch (Exception) { return "NOTINSTALLED"; }
        }

        Process Winws()
        {
            Process[] ps = Process.GetProcessesByName("winws");
            for (int i = 1; i < ps.Length; i++) ps[i].Dispose();
            return ps.Length > 0 ? ps[0] : null;
        }

        void Log(string msg)
        {
            try
            {
                FileInfo fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > LOG_CAP)
                {
                    string old = logPath + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(logPath, old);
                }
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + "\r\n");
            }
            catch (Exception) { }
        }

        void Heartbeat()
        {
            string state = GetState();
            using (Process w = Winws())
            {
                string mem = w != null ? (w.WorkingSet64 / 1048576).ToString() : "-";
                string pid = w != null ? w.Id.ToString() : "-";
                Log("heartbeat state=" + state + " winws_pid=" + pid + " mem_mb=" + mem);
            }
        }

        void BuildStrategies()
        {
            strategiesMenu.DropDownItems.Clear();
            string cur = RegStr("zapret-discord-youtube");
            try
            {
                string[] files = Directory.GetFiles(root, "*.bat");
                Array.Sort(files);
                foreach (string f in files)
                {
                    string name = Path.GetFileName(f);
                    if (name.StartsWith("service") || name.StartsWith("_")) continue;
                    ToolStripMenuItem it = new ToolStripMenuItem(name);
                    it.Checked = (name == cur + ".bat");
                    string capture = name;
                    it.Click += delegate { SwitchStrategy(capture); };
                    strategiesMenu.DropDownItems.Add(it);
                }
            }
            catch (Exception) { }
        }

        void RunHelper(string strategy, string extra)
        {
            try
            {
                string args = "/c \"\"" + helperPath + "\" \"" + strategy + "\"";
                if (extra != "") args += " \"" + extra + "\"";
                args += "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                Process p = Process.Start(psi);
                p.WaitForExit(30000);
            }
            catch (Exception ex) { Log("helper error: " + ex.Message); }
        }

        void SwitchStrategy(string name)
        {
            Log("switch strategy -> " + name);
            RunHelper(name, "");
            Refresh(true);
        }

        void ToggleDebug()
        {
            bool on = RegStr("ImagePath").Contains("--debug");
            string cur = RegStr("zapret-discord-youtube") + ".bat";
            if (on) { Log("debug off"); RunHelper(cur, ""); }
            else { Log("debug on"); RunHelper(cur, "--debug=@" + debugLogPath); }
            Refresh(true);
        }

        void OpenFile(string path)
        {
            try { if (File.Exists(path)) Process.Start("notepad.exe", path); else ni.ShowBalloonTip(2000, "Zapret", "Файл лога ещё не создан", ToolTipIcon.Info); }
            catch (Exception) { }
        }

        void Restart()
        {
            try
            {
                using (ServiceController sc = new ServiceController(SVC))
                {
                    if (sc.Status == ServiceControllerStatus.Running) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); }
                    sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                }
                Log("service restarted");
                ni.ShowBalloonTip(2000, "Zapret", "Служба перезапущена", ToolTipIcon.Info);
            }
            catch (Exception ex) { Log("restart error: " + ex.Message); ni.ShowBalloonTip(3000, "Zapret", "Ошибка: " + ex.Message, ToolTipIcon.Error); }
            Refresh(false);
        }

        void Toggle()
        {
            try
            {
                using (ServiceController sc = new ServiceController(SVC))
                {
                    if (sc.Status == ServiceControllerStatus.Running)
                    { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); Log("bypass OFF"); ni.ShowBalloonTip(2000, "Zapret", "Обход выключен", ToolTipIcon.Info); }
                    else
                    { sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15)); Log("bypass ON"); ni.ShowBalloonTip(2000, "Zapret", "Обход включён", ToolTipIcon.Info); }
                }
            }
            catch (Exception ex) { Log("toggle error: " + ex.Message); ni.ShowBalloonTip(3000, "Zapret", "Ошибка: " + ex.Message, ToolTipIcon.Error); }
            Refresh(false);
        }

        void Refresh(bool balloon)
        {
            string st = GetState();
            bool running = st == "RUNNING";
            string strat = RegStr("zapret-discord-youtube");
            bool dbg = RegStr("ImagePath").Contains("--debug");

            ni.Icon = running ? iconOn : iconOff;
            string title = "Zapret [" + strat + "] " + (running ? "ВКЛ" : "ВЫКЛ");
            if (title.Length > 63) title = title.Substring(0, 63);
            ni.Text = title;

            string up = "";
            using (Process w = Winws())
                if (w != null) { try { TimeSpan t = DateTime.Now - w.StartTime; up = " аптайм " + ((int)t.TotalHours) + "ч " + t.Minutes + "м"; } catch (Exception) { } }

            statusItem.Text = strat + ": " + (running ? "включён" : (st == "STOPPED" ? "выключен" : st)) + up + (dbg ? " [debug]" : "");
            toggleItem.Text = running ? "Выключить обход" : "Включить обход";
            toggleItem.Enabled = st != "NOTINSTALLED";
            restartItem.Enabled = st != "NOTINSTALLED";
            debugItem.Text = dbg ? "Выключить подробный лог" : "Включить подробный лог (debug)";

            if (st != lastState)
            {
                if (lastState != "") { Log("state change " + lastState + " -> " + st); ni.ShowBalloonTip(2500, "Zapret", "Состояние: " + st, ToolTipIcon.Info); }
                lastState = st;
            }
            if (balloon) ni.ShowBalloonTip(2000, "Zapret", statusItem.Text, ToolTipIcon.Info);
        }

        protected override void ExitThreadCore()
        {
            Log("tray exit");
            if (uiTimer != null) uiTimer.Dispose();
            if (hbTimer != null) hbTimer.Dispose();
            if (ni != null) { ni.Visible = false; ni.Dispose(); }
            if (iconOn != null) iconOn.Dispose();
            if (iconOff != null) iconOff.Dispose();
            base.ExitThreadCore();
        }
    }
}
