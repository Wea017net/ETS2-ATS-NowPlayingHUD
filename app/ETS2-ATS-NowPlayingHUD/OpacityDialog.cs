namespace NowPlayingHud;

/// <summary>
/// Custom background opacity: a 0-100 % slider. Every change is passed to <see cref="Preview"/> right away,
/// so the widget in game follows while dragging; the caller restores the old value on Cancel.
/// </summary>
internal sealed class OpacityDialog : Form
{
    private readonly TrackBar _slider;
    private readonly NumericUpDown _number;
    private bool _syncing;

    /// <summary>Chosen opacity, 0..255.</summary>
    public int Alpha => Alpha255((int)_number.Value);
    public event Action<int>? Preview;

    public static int Percent(int alpha) => (int)Math.Round(Math.Clamp(alpha, 0, 255) * 100 / 255.0);
    public static int Alpha255(int percent) => (int)Math.Round(Math.Clamp(percent, 0, 100) * 255 / 100.0);

    public OpacityDialog(int alpha)
    {
        Text = AppInfo.Name;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(420, 140);

        int p = Percent(alpha);
        var label = new Label { Text = Strings.Get(T.Opacity), Location = new Point(16, 14), Size = new Size(388, 22) };
        _slider = new TrackBar
        {
            Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 1, LargeChange = 10, Value = p,
            Location = new Point(10, 40), Size = new Size(316, 45),
        };
        _number = new NumericUpDown { Minimum = 0, Maximum = 100, Value = p, Location = new Point(334, 44), Size = new Size(54, 26), TextAlign = HorizontalAlignment.Right };
        var unit = new Label { Text = "%", Location = new Point(390, 47), Size = new Size(20, 22) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(232, 96), Size = new Size(84, 30) };
        var cancel = new Button { Text = Strings.Get(T.Cancel), DialogResult = DialogResult.Cancel, Location = new Point(320, 96), Size = new Size(84, 30) };
        _slider.ValueChanged += (_, _) => Sync(_slider.Value);
        _number.ValueChanged += (_, _) => Sync((int)_number.Value);
        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { label, _slider, _number, unit, ok, cancel });
        ActiveControl = _slider;
    }

    private void Sync(int percent)
    {
        if (_syncing) return;
        _syncing = true;
        _slider.Value = percent;
        _number.Value = percent;
        _syncing = false;
        Preview?.Invoke(Alpha255(percent));
    }
}
