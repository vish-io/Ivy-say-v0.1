using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using System.Drawing.Drawing2D;

namespace IvySay;

// This icon remains available when the WPF pill window is hidden.
internal sealed class NotificationArea : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ContextMenuStrip menu;
    private readonly Drawing.Icon image;
    public NotificationArea(Action openSettings, Action quit) : this(openSettings, quit, () => { }) { }
    public NotificationArea(Action openSettings, Action quit, Action recover) : this(openSettings, quit, recover, () => { }, () => false, () => "Clean") { }
    private readonly Action openMenu;
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel) : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openSettings) { }
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu)
        : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openMenu, openSettings, openSettings) { }
    // Kept for the older call shape: a tray with no Garden falls back to Settings for both.
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu, Action openNotes)
        : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openMenu, openNotes, openSettings) { }
    // The tray is the one entry point that survives a hidden or broken pill, so Notes belongs in it:
    // a new user must never have to know a shortcut to find the feature.
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu, Action openNotes, Action openGarden)
        : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openMenu, openNotes, openGarden, () => { }, () => false) { }
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu, Action openNotes, Action openGarden, Action undo, Func<bool> canUndo)
        : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openMenu, openNotes, openGarden, undo, canUndo, () => "Undo last dictation") { }
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu, Action openNotes, Action openGarden, Action undo, Func<bool> canUndo, Func<string> undoLabel)
        : this(openSettings, quit, recover, cycleStyle, hasRecovery, styleLabel, openMenu, openNotes, openGarden, undo, canUndo, undoLabel, () => { }, () => { }, () => false) { }
    // The retry rows exist only while a failed recording is still in memory. They are in the tray
    // as well as the pill because the tray survives a hidden or broken pill, which is exactly when
    // a user is looking for a way to send the words they already spoke.
    public NotificationArea(Action openSettings, Action quit, Action recover, Action cycleStyle, Func<bool> hasRecovery, Func<string> styleLabel, Action openMenu, Action openNotes, Action openGarden, Action undo, Func<bool> canUndo, Func<string> undoLabel, Action retry, Action discard, Func<bool> hasFailedAudio)
    {
        this.openMenu = openMenu;
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/IvySay;component/IvySay.ico"))
            ?? throw new InvalidOperationException("Ivy Say notification icon is missing.");
        using (resource.Stream)
        using (var loaded = new Drawing.Icon(resource.Stream)) image = (Drawing.Icon)loaded.Clone();
        menu = new Forms.ContextMenuStrip { Renderer = new MenuRenderer(), ShowImageMargin = false, ShowCheckMargin = false, Padding = new Forms.Padding(4), BackColor = Drawing.Color.FromArgb(0x1A, 0x1C, 0x20), ForeColor = Drawing.Color.FromArgb(0xF4, 0xF2, 0xEE), Font = new Drawing.Font("Segoe UI", 10.5f) };
        // First item opens the same menu the pill shows, without depending on the pill.
        var openPillMenu = Item("Ivy Say menu…", "▤", openMenu);
        openPillMenu.ToolTipText = "Run everything the pill menu offers, even if the bar is hidden or off screen";
        // The Garden is the front door now: status, words, voice and seasons. Settings is one
        // panel inside it, and also its own row for anybody who knows what they want.
        var garden = Item("Open Ivy Say", "❦", openGarden);
        garden.ToolTipText = "Status, your words, your voice and your seasons";
        var settings = Item("Settings", "⚙", openSettings);
        settings.ToolTipText = "Open Ivy Say Settings";
        var notes = Item("Notes", "✎", openNotes);
        notes.ToolTipText = "Write a note by typing or dictating";
        var undoItem = Item("Undo last dictation", "↶", undo);
        var retryItem = Item("Retry failed dictation", "↻", retry);
        retryItem.ToolTipText = "Send the same recording again; nothing is recorded twice";
        var discardItem = Item("Discard failed recording", "✕", discard);
        discardItem.ToolTipText = "Let the failed recording go; nothing was saved";
        var recovery = Item("Get last text back", "↶", recover);
        var style = Item("Tone of the tidy-up", "❞", cycleStyle);
        var exit = Item("Quit Ivy Say", "⏻", quit);
        menu.Items.AddRange(new Forms.ToolStripItem[] { openPillMenu, garden, settings, notes, undoItem, retryItem, discardItem, recovery, style, new Forms.ToolStripSeparator(), exit });
        menu.Opening += (_, _) => { undoItem.Text = undoLabel(); undoItem.Enabled = canUndo(); retryItem.Visible = hasFailedAudio(); discardItem.Visible = hasFailedAudio(); recovery.Tag = new MenuInfo("↶", hasRecovery() ? "1 available" : "", false); style.Tag = new MenuInfo("❞", styleLabel(), true); };
        // The tray icon is the fallback that does not depend on the pill window at all.
        // Its tooltip and its first menu item both say how to reach the menu from the
        // keyboard, and it is never removed while the app runs.
        icon = new Forms.NotifyIcon { Icon = image, Text = "Ivy Say — click for settings, or press Ctrl+Alt+Win+I", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, e) => { if (e.Button != Forms.MouseButtons.Left) return; try { openGarden(); } catch (Exception exception) { CrashGuard.Report(exception, "a tray click"); } };
        // Explorer restarts (crash, update, sign-out of the shell) silently drop tray icons.
        // Windows raises this once the new taskbar exists, so the way back in is re-created.
        Forms.Application.AddMessageFilter(TaskbarCreatedFilter.Instance);
        TaskbarCreatedFilter.Instance.TaskbarCreated += RestoreAfterExplorerRestart;
    }
    private static Forms.ToolStripMenuItem Item(string label, string glyph, Action action)
    {
        var item = new Forms.ToolStripMenuItem(label) { AutoSize = false, Width = 292, Height = 42, Tag = new MenuInfo(glyph, "", false) };
        // A throw inside a WinForms callback unwinds into message dispatch; contain it so a
        // failed menu action cannot take the process down.
        item.Click += (_, _) => { try { action(); } catch (Exception exception) { CrashGuard.Report(exception, "a menu action"); } };
        return item;
    }
    private sealed record MenuInfo(string Glyph, string Badge, bool Green);
    private sealed class MenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        // Moss tray palette. Kept in one place so the WinForms menu cannot drift from the WPF theme:
        // surface #09090B, hairline #27272A, item hover #27272A, glyph #A1A1AA, badge = shadcn secondary.
        private static readonly Drawing.Color Surface = Drawing.Color.FromArgb(0x1A, 0x1C, 0x20);
        private static readonly Drawing.Color Hairline = Drawing.Color.FromArgb(0x2E, 0x32, 0x38);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(0x23, 0x26, 0x2B);
        private static readonly Drawing.Color Glyph = Drawing.Color.FromArgb(0xA6, 0xA9, 0xB0);
        private static readonly Drawing.Color BadgePrimary = Drawing.Color.FromArgb(0xFF, 0xB4, 0x54);
        private static readonly Drawing.Color BadgePrimaryText = Drawing.Color.FromArgb(0x1A, 0x1C, 0x20);
        private static readonly Drawing.Color BadgeMuted = Drawing.Color.FromArgb(0x23, 0x26, 0x2B);
        private static readonly Drawing.Color BadgeMutedText = Drawing.Color.FromArgb(0xF4, 0xF2, 0xEE);
        private static GraphicsPath Rounded(Drawing.Rectangle rect, int radius)
        {
            var path = new GraphicsPath(); int d = radius * 2;
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90); path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Surface);
        }
        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(Hairline);
            using var path = Rounded(new Drawing.Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 8);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.DrawPath(pen, path);
        }
        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new Drawing.SolidBrush(Hover);
            using var path = Rounded(new Drawing.Rectangle(0, 0, e.Item.Width - 1, e.Item.Height - 1), 6);
            e.Graphics.FillPath(brush, path);
        }
        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Tag is not MenuInfo info) { base.OnRenderItemText(e); return; }
            var flags = Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.NoPadding | Forms.TextFormatFlags.SingleLine;
            Forms.TextRenderer.DrawText(e.Graphics, info.Glyph, e.TextFont, new Drawing.Rectangle(12, 0, 27, e.Item.Height), Glyph, flags);
            Forms.TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, new Drawing.Rectangle(42, 0, e.Item.Width - 115, e.Item.Height), e.TextColor, flags | Forms.TextFormatFlags.EndEllipsis);
            if (string.IsNullOrEmpty(info.Badge)) return;
            using var font = new Drawing.Font("Segoe UI", 8f, Drawing.FontStyle.Bold);
            var size = Forms.TextRenderer.MeasureText(info.Badge, font, Drawing.Size.Empty, flags);
            var rect = new Drawing.Rectangle(e.Item.Width - size.Width - 25, (e.Item.Height - 22) / 2, size.Width + 14, 22);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Rounded(rect, 6);
            using var brush = new Drawing.SolidBrush(info.Green ? BadgePrimary : BadgeMuted);
            e.Graphics.FillPath(brush, path);
            Forms.TextRenderer.DrawText(e.Graphics, info.Badge, font, rect, info.Green ? BadgePrimaryText : BadgeMutedText, flags | Forms.TextFormatFlags.HorizontalCenter);
        }
        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(Hairline);
            e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }
    private void RestoreAfterExplorerRestart()
    {
        try
        {
            icon.Visible = false;
            icon.Visible = true;
            ShowBalloonTip("Ivy Say", $"Ivy Say is still running. Click this icon or press {RecoveryAccess.MenuShortcutLabel} for its menu.");
        }
        catch { }
    }
    private bool? preRollActive;
    public void SetPreRollActive(bool active)
    {
        if (preRollActive == active) return;
        preRollActive = active;
        icon.Text = active ? "Ivy Say — pre-roll active" : "Ivy Say — click for settings, or press Ctrl+Alt+Win+I";
    }
    public void ShowBalloonTip(string title, string text) { try { icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info); } catch { } }
    public void ShowRecoveryAvailable() { try { icon.ShowBalloonTip(4000, "Ivy Say", "A dictation needs a look. Right-click Ivy Say and choose Session Recovery.", Forms.ToolTipIcon.Info); } catch { } }
    // Told once, when the audio becomes retryable: it explains why the recording was not lost and
    // that it is held in memory only.
    public void ShowRetryAvailable() { try { icon.ShowBalloonTip(4000, "Ivy Say", "Your recording is still safe here. Right-click Ivy Say and choose Retry failed dictation.", Forms.ToolTipIcon.Info); } catch { } }
    public void Dispose()
    {
        TaskbarCreatedFilter.Instance.TaskbarCreated -= RestoreAfterExplorerRestart;
        Forms.Application.RemoveMessageFilter(TaskbarCreatedFilter.Instance);
        icon.Visible = false; icon.Dispose(); menu.Dispose(); image.Dispose();
    }

    // "TaskbarCreated" is broadcast by the shell; its numeric message id must be looked up
    // by name, because it is allocated at runtime rather than being a documented constant.
    private sealed class TaskbarCreatedFilter : Forms.IMessageFilter
    {
        public static readonly TaskbarCreatedFilter Instance = new();
        private static readonly int TaskbarCreatedMessage = (int)Native.RegisterWindowMessage("TaskbarCreated");
        public event Action? TaskbarCreated;
        public bool PreFilterMessage(ref Forms.Message m)
        {
            if (m.Msg == TaskbarCreatedMessage) { try { TaskbarCreated?.Invoke(); } catch { } }
            return false;
        }
    }
}
