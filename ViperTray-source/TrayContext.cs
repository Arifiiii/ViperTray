using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ViperTray;

internal sealed class TrayContext : ApplicationContext
{
    private const string AppName = "毒蝰终极版";
    private readonly ViperMouse mouse = new();
    private readonly System.Windows.Forms.Timer poll = new() { Interval = 30_000 };
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem connection = new("正在读取鼠标…") { Enabled = false };
    private readonly ToolStripMenuItem battery = new("电量  —") { Enabled = false };
    private readonly ToolStripMenuItem dpi = new("当前 DPI  —") { Enabled = false };
    private readonly ToolStripMenuItem changeDpi = new("调整 DPI") { Enabled = false };
    private readonly ToolStripMenuItem refresh = new("立即刷新");
    private readonly ToolStripMenuItem startup = new("开机自启");
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "ViperTray";
    private readonly ToolStripMenuItem result = new() { Enabled = false, Visible = false };
    private readonly Dictionary<int, ToolStripMenuItem> presets = [];
    private readonly NotifyIcon tray;
    private Icon batteryIcon;
    private MouseStatus status;
    private bool busy;
    private bool editing;
    private bool exiting;

    public TrayContext()
    {
        menu.Items.AddRange([connection, battery, dpi, new ToolStripSeparator(), changeDpi,
            refresh, result, new ToolStripSeparator(), startup, new ToolStripMenuItem("退出", null, (_, _) => ExitThread())]);
        menu.Opening += (_, _) => UpdateStartup(change: false);
        startup.Click += (_, _) => UpdateStartup(change: true);
        foreach (int value in new[] { 400, 800, 1600, 3200 })
        {
            var item = new ToolStripMenuItem($"{value}", null, async (_, _) => await Apply(value));
            presets.Add(value, item);
            changeDpi.DropDownItems.Add(item);
        }
        changeDpi.DropDownItems.Add(new ToolStripSeparator());
        changeDpi.DropDownItems.Add(new ToolStripMenuItem("自定义…", null, async (_, _) => await EditDpi()));

        batteryIcon = DrawBattery(null, false);
        tray = new NotifyIcon { Icon = batteryIcon, Text = $"{AppName} · 正在读取", ContextMenuStrip = menu, Visible = true };
        refresh.Click += async (_, _) => await Refresh();
        poll.Tick += async (_, _) => await Refresh();
        poll.Start();
        // Idle is raised on the UI thread once the message loop is ready.
        Application.Idle += FirstRefresh;
    }

    private void UpdateStartup(bool change)
    {
        string command = $"\"{Application.ExecutablePath}\"";
        try
        {
            using RegistryKey? key = change
                ? Registry.CurrentUser.CreateSubKey(RunKey)
                : Registry.CurrentUser.OpenSubKey(RunKey);
            if (change && key is not null)
            {
                if (startup.Checked)
                    key.DeleteValue(StartupName, throwOnMissingValue: false);
                else
                    key.SetValue(StartupName, command, RegistryValueKind.String);
            }
            startup.Checked = string.Equals(key?.GetValue(StartupName) as string, command,
                StringComparison.OrdinalIgnoreCase);
            startup.Enabled = true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            startup.Enabled = false;
            ShowResult($"无法访问开机自启设置 · {error.Message}");
        }
    }

    private async void FirstRefresh(object? sender, EventArgs args)
    {
        Application.Idle -= FirstRefresh;
        await Refresh();
    }

    private async Task Refresh()
    {
        if (busy || editing || exiting)
            return;
        await RunDeviceOperation(async () => Render(await Task.Run(mouse.ReadStatus)));
    }

    private async Task Apply(int value)
    {
        if (busy || exiting)
            return;

        await RunDeviceOperation(async () =>
        {
            DpiResult update = await Task.Run(() => mouse.ApplyDpi(new Dpi(value, value)));
            if (exiting)
                return;
            Render(update.Status);
            ShowResult(update.Message);
            tray.ShowBalloonTip(2200, $"{AppName} · DPI", update.Message,
                update.Applied ? ToolTipIcon.Info : ToolTipIcon.Warning);
        });
    }

    private async Task RunDeviceOperation(Func<Task> operation)
    {
        busy = true;
        UpdateAvailability();
        try
        {
            await operation();
        }
        catch (Win32Exception error) when (!exiting)
        {
            Render(default);
            connection.Text = "无法枚举 HID 设备";
            ShowResult($"Windows 错误 {error.NativeErrorCode} · {error.Message}");
        }
        finally
        {
            busy = false;
            if (!exiting)
                UpdateAvailability();
        }
    }

    private void UpdateAvailability()
    {
        changeDpi.Enabled = !busy && !editing && status.Dpi is not null;
        refresh.Enabled = !busy && !editing;
    }

    private void Render(MouseStatus current)
    {
        if (exiting)
            return;

        connection.Text = current switch
        {
            { Detected: false } => $"未检测到{AppName}",
            { Responding: false } => "鼠标未响应 · 移动鼠标唤醒",
            { Wired: true } => $"{AppName} · USB 有线",
            _ => $"{AppName} · 2.4 GHz 无线"
        };
        string power = current.Battery is int level ? $"{level}%" : "—";
        if (current.Charging == true)
            power += " · 充电中";
        string sensitivity = current.Dpi?.ToString() ?? "—";

        battery.Text = $"电量  {power}";
        dpi.Text = $"当前 DPI  {sensitivity}";
        tray.Text = current.Responding ? $"{AppName} · 电量 {power} · DPI {sensitivity}" : connection.Text;

        foreach (var (value, item) in presets)
            item.Checked = current.Dpi == new Dpi(value, value);

        if (current.Battery != status.Battery || current.Charging != status.Charging)
        {
            Icon next = DrawBattery(current.Battery, current.Charging == true);
            tray.Icon = next;
            batteryIcon.Dispose();
            batteryIcon = next;
        }
        status = current;
    }

    private void ShowResult(string message)
    {
        result.Text = message;
        result.Visible = true;
    }

    private async Task EditDpi()
    {
        if (status.Dpi is not Dpi current || busy || editing)
            return;

        editing = true;
        UpdateAvailability();
        int? value;
        try
        {
            value = DpiDialog.Prompt(current.X);
        }
        finally
        {
            editing = false;
            if (!exiting)
                UpdateAvailability();
        }

        if (value is int selected)
            await Apply(selected);
    }

    private static Icon DrawBattery(int? percent, bool charging)
    {
        using var bitmap = new Bitmap(32, 32);
        using Graphics graphic = Graphics.FromImage(bitmap);
        graphic.SmoothingMode = SmoothingMode.AntiAlias;
        Color color = percent switch
        {
            null => Color.FromArgb(156, 163, 175),
            _ when charging => Color.FromArgb(80, 196, 255),
            <= 20 => Color.FromArgb(255, 108, 97),
            _ => Color.FromArgb(100, 232, 153)
        };
        using var outline = new Pen(color, 2.5f);
        using var fill = new SolidBrush(color);
        using var backing = new SolidBrush(Color.FromArgb(24, 30, 39));
        graphic.FillRectangle(backing, 3, 8, 23, 16);
        graphic.DrawRectangle(outline, 3, 8, 23, 16);
        graphic.FillRectangle(fill, 28, 12, 3, 8);
        if (percent is > 0)
            graphic.FillRectangle(fill, 6, 11, Math.Max(1, (int)Math.Round(17 * percent.Value / 100.0)), 10);

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using Icon borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    protected override void ExitThreadCore()
    {
        exiting = true;
        poll.Stop();
        tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.Idle -= FirstRefresh;
            poll.Dispose();
            tray.Dispose();
            menu.Dispose();
            batteryIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
