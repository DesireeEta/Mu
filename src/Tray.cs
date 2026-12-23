using System.Windows;
using Forms = System.Windows.Forms;

namespace MuTing;

public partial class MainWindow
{
    Forms.NotifyIcon? trayIcon;
    Forms.ContextMenuStrip? trayMenu;
    System.Drawing.Icon? trayImage;
    bool exiting;

    void UpdateCloseHint() => CloseButton.ToolTip = preferences.CloseToTray ? Tr("CloseToTray") : Tr("Exit");

    bool TryHideToTray()
    {
        if (exiting || !preferences.CloseToTray || !ready || Application.Current.Dispatcher.HasShutdownStarted)
            return false;
        try
        {
            if (trayIcon == null)
            {
                using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
                trayImage = new System.Drawing.Icon(stream, 256, 256);
                trayMenu = new Forms.ContextMenuStrip();
                trayMenu.Items.Add(Tr("ShowWindow"), null, (_, _) => RestoreWindow());
                trayMenu.Items.Add(new Forms.ToolStripSeparator());
                var toggle = trayMenu.Items.Add(Tr("Play"), null, (_, _) => PlayPause(null, new()));
                trayMenu.Opening += (_, _) => toggle.Text = player.Playing ? Tr("Pause") : Tr("Play");
                trayMenu.Items.Add(Tr("Previous"), null, (_, _) => Advance(-1));
                trayMenu.Items.Add(Tr("Next"), null, (_, _) => Advance(1));
                trayMenu.Items.Add(new Forms.ToolStripSeparator());
                trayMenu.Items.Add(Tr("Exit"), null, (_, _) => Dispatcher.InvokeAsync(Quit));
                trayIcon = new Forms.NotifyIcon { Icon = trayImage, Text = Tr("TrayTip"), ContextMenuStrip = trayMenu };
                trayIcon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) RestoreWindow(); };
            }
            trayIcon.Visible = true;
            CancelMove();
            Save();
            Hide();
            visualClock.Stop();
            return true;
        }
        catch
        {
            DisposeTray();
            if (!IsVisible) Show();
            WindowState = WindowState.Minimized;
            return true;
        }
    }

    void RestoreWindow()
    {
        if (closed) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (trayIcon != null) trayIcon.Visible = false;
        if (!test) Activate();
        UpdateSpectrum();
    }

    void Quit()
    {
        exiting = true;
        Close();
    }

    void DisposeTray()
    {
        trayIcon?.Dispose();
        trayMenu?.Dispose();
        trayImage?.Dispose();
        trayIcon = null;
        trayMenu = null;
        trayImage = null;
    }
}
