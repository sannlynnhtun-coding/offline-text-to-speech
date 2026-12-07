namespace OfflineSpeech;

internal sealed class WindowsHotkey : Forms.NativeWindow, IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const uint ControlAltNoRepeat = 0x4003;

    private int _registeredKey;

    public event Action? Pressed;

    public WindowsHotkey()
    {
        CreateHandle(new Forms.CreateParams
        {
            Parent = new IntPtr(-3)
        });
    }

    public bool TryRegister(char key)
    {
        #region Register the new shortcut before releasing the old shortcut

        if (_registeredKey == key)
            return true;

        var registered = RegisterHotKey(Handle, key, ControlAltNoRepeat, key);
        if (!registered)
            return false;

        if (_registeredKey != 0)
            UnregisterHotKey(Handle, _registeredKey);

        _registeredKey = key;
        return true;

        #endregion
    }

    protected override void WndProc(ref Forms.Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam.ToInt32() == _registeredKey)
            Pressed?.Invoke();

        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (_registeredKey != 0)
            UnregisterHotKey(Handle, _registeredKey);

        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
