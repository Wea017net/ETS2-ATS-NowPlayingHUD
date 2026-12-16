using System.Runtime.InteropServices;

namespace NowPlayingHud;

/// <summary>System-wide hotkey (RegisterHotKey): works while the game has focus.</summary>
internal sealed class GlobalHotkey : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hWnd, int id);
    private const int WM_HOTKEY = 0x0312, Id = 1;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
    private bool _registered;

    public event Action? Pressed;

    public GlobalHotkey() => CreateHandle(new CreateParams());

    /// <summary>Registers <paramref name="keys"/> (Keys.None = no hotkey). False if another app owns it.</summary>
    public bool Set(Keys keys)
    {
        Clear();
        if (keys == Keys.None) return true;
        uint mods = MOD_NOREPEAT;
        if (keys.HasFlag(Keys.Control)) mods |= MOD_CONTROL;
        if (keys.HasFlag(Keys.Alt)) mods |= MOD_ALT;
        if (keys.HasFlag(Keys.Shift)) mods |= MOD_SHIFT;
        _registered = RegisterHotKey(Handle, Id, mods, (uint)(keys & Keys.KeyCode));
        return _registered;
    }

    public void Clear()
    {
        if (_registered) UnregisterHotKey(Handle, Id);
        _registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam == Id) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Clear();
        DestroyHandle();
    }

    // ------------------------------------------------------------ "Ctrl+Shift+N" <-> Keys
    public static string Format(Keys keys)
    {
        if (keys == Keys.None) return "";
        var parts = new List<string>();
        if (keys.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (keys.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (keys.HasFlag(Keys.Shift)) parts.Add("Shift");
        var k = keys & Keys.KeyCode;
        parts.Add(k switch
        {
            >= Keys.D0 and <= Keys.D9 => ((char)('0' + (k - Keys.D0))).ToString(),
            >= Keys.NumPad0 and <= Keys.NumPad9 => "Num " + (k - Keys.NumPad0),
            Keys.Oemplus => "Plus", Keys.OemMinus => "Minus", Keys.Oemcomma => "Comma", Keys.OemPeriod => "Period",
            Keys.Next => "PageDown", Keys.Prior => "PageUp", Keys.Scroll => "ScrollLock",
            _ => k.ToString(),
        });
        return string.Join("+", parts);
    }

    public static Keys Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Keys.None;
        var keys = Keys.None;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (var p in parts[..^1])
            keys |= p.ToLowerInvariant() switch
            {
                "ctrl" => Keys.Control, "alt" => Keys.Alt, "shift" => Keys.Shift, _ => Keys.None,
            };
        string last = parts[^1];
        Keys code = last switch
        {
            { Length: 1 } when char.IsDigit(last[0]) => Keys.D0 + (last[0] - '0'),
            _ when last.StartsWith("Num ") && int.TryParse(last[4..], out var n) => Keys.NumPad0 + n,
            "Plus" => Keys.Oemplus, "Minus" => Keys.OemMinus, "Comma" => Keys.Oemcomma, "Period" => Keys.OemPeriod,
            "PageDown" => Keys.Next, "PageUp" => Keys.Prior, "ScrollLock" => Keys.Scroll,
            _ => Enum.TryParse<Keys>(last, true, out var k) && !int.TryParse(last, out _) ? k : Keys.None,
        };
        var result = keys | code;
        return code != Keys.None && IsValid(result) ? result : Keys.None;
    }

    /// <summary>
    /// A key that can be a hotkey: with Ctrl/Alt/Shift any non-modifier key; alone only keys that
    /// are not used for typing (F1-F24, Pause, Scroll Lock).
    /// </summary>
    public static bool IsValid(Keys keys)
    {
        var k = keys & Keys.KeyCode;
        if (k is Keys.None or Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin
            or Keys.LShiftKey or Keys.RShiftKey or Keys.LControlKey or Keys.RControlKey or Keys.LMenu or Keys.RMenu) return false;
        if ((keys & Keys.Modifiers) != 0) return true;
        return k is >= Keys.F1 and <= Keys.F24 or Keys.Pause or Keys.Scroll;
    }
}

/// <summary>Asks for a key combination: press it, then OK. "Clear" removes the hotkey.</summary>
internal sealed class HotkeyDialog : Form
{
    private readonly Label _combo;
    public Keys Result { get; private set; }

    public HotkeyDialog(Keys current)
    {
        Result = current;
        Text = AppInfo.Name;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(420, 170);

        var prompt = new Label { Text = Strings.Get(T.HotkeyPrompt), Location = new Point(16, 14), Size = new Size(388, 48) };
        _combo = new Label
        {
            Location = new Point(16, 66), Size = new Size(388, 40), TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle, Font = new Font(Font.FontFamily, 14f, FontStyle.Bold),
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(144, 124), Size = new Size(84, 30), TabStop = false };
        var clear = new Button { Text = Strings.Get(T.Clear), Location = new Point(232, 124), Size = new Size(84, 30), TabStop = false };
        var cancel = new Button { Text = Strings.Get(T.Cancel), DialogResult = DialogResult.Cancel, Location = new Point(320, 124), Size = new Size(84, 30), TabStop = false };
        clear.Click += (_, _) => { Result = Keys.None; ShowCombo(); };
        Controls.AddRange(new Control[] { prompt, _combo, ok, clear, cancel });
        ShowCombo();
    }

    private void ShowCombo() => _combo.Text = Result == Keys.None ? Strings.Get(T.HotkeyNone) : GlobalHotkey.Format(Result);

    /// <summary>Every key press lands here (also Tab, arrows, Enter, Alt+...), so any combination can be captured.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (GlobalHotkey.IsValid(keyData)) { Result = keyData; ShowCombo(); }
        return true;
    }
}
