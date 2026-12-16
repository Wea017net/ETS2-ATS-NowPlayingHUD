namespace NowPlayingHud;

/// <summary>"About this app": icon, name, version and author.</summary>
internal sealed class AboutDialog : Form
{
    private readonly Bitmap _icon = TrayContext.DrawIcon(128);

    public AboutDialog()
    {
        Text = Strings.Get(T.About).TrimEnd('.', '…', ' ');
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(400, 150);

        var icon = new PictureBox { Image = _icon, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(20, 20), Size = new Size(64, 64) };
        var name = new Label
        {
            Text = AppInfo.Name, Location = new Point(100, 20), AutoSize = true,
            Font = new Font(Font.FontFamily, 13f, FontStyle.Bold),
        };
        var version = new Label { Text = $"{Strings.Get(T.Version)} {AppInfo.Version}", Location = new Point(102, 52), AutoSize = true };
        var author = new Label { Text = $"{Strings.Get(T.Author)}: {AppInfo.Author}", Location = new Point(102, 74), AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(296, 108), Size = new Size(84, 30) };
        AcceptButton = CancelButton = ok;
        Controls.AddRange(new Control[] { icon, name, version, author, ok });
        Icon = Icon.FromHandle(TrayContext.DrawIcon(32).GetHicon());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _icon.Dispose();
        base.Dispose(disposing);
    }
}
