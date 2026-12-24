using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "Αναζητήσιμο ιστορικό clipboard" (ρητό αίτημα χρήστη, με global hotkey αντί για
    // πρόσβαση ΜΟΝΟ μέσω tray - βλ. συζήτηση). Χρησιμοποιεί το HWND του ΚΥΡΙΟΥ παραθύρου (πάντα ζωντανό
    // όσο τρέχει η εφαρμογή, ακόμα κι αν είναι ελαχιστοποιημένο/κρυμμένο) για δύο Win32 μηχανισμούς:
    // RegisterHotKey (Win+Shift+V - ΔΕΝ συγκρούεται με το εγγενές Win+V της ίδιας των Windows) και
    // AddClipboardFormatListener (ειδοποίηση WM_CLIPBOARDUPDATE σε κάθε αλλαγή clipboard, system-wide -
    // ΔΕΝ χρειάζεται polling).
    //
    // History is stored locally with current-user DPAPI; older plaintext files
    // may still exist until replaced or cleared. Unmarked sensitive text can
    // still enter history. Capture is opt-in and limited to text.
    public static class ClipboardManagerService
    {
        private const int WM_HOTKEY = 0x0312;
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private const int HotkeyId = 0x3C1A;
        private const uint MOD_WIN = 0x0008, MOD_SHIFT = 0x0004;
        private const uint VK_V = 0x56;
        private const int MaxHistory = 50;
        private const int MaxTextLength = 65536;
        private const int MaxHistoryFileBytes = 16 * 1024 * 1024;
        private static System.Threading.Timer? _saveTimer;
        private static bool _dirty;
        private static bool _hotkeyRegistered;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();

        private static readonly string StorePath = Path.Combine(OncePerVersionStore.AppDataDir(), "ClipboardHistory.json");

        private static HwndSource? _source;
        private static IntPtr _hwnd;
        private static readonly List<string> _history = new();
        private static readonly object Lock = new();
        private static string? _lastSeen;

        public static event Action? HotkeyPressed;
        public static event Action? HistoryChanged;
        public static bool IsRunning { get; private set; }
        internal static bool IsHotkeyRegistered => IsRunning && _hotkeyRegistered;

        public static IReadOnlyList<string> History
        {
            get { lock (Lock) { if (!IsRunning && !_dirty) LoadPersisted(); return _history.ToList(); } }
        }

        internal static void ReleaseInactiveHistory()
        {
            lock (Lock) if (!IsRunning && !_dirty) { _history.Clear(); _lastSeen = null; }
        }

        public static void Start(Window mainWindow)
        {
            if (IsRunning || !AppSettingsService.Current.ClipboardHistoryEnabled) return;
            lock (Lock) if (!_dirty) LoadPersisted(migrateLegacy: true);

            var helper = new WindowInteropHelper(mainWindow);
            _hwnd = helper.Handle != IntPtr.Zero ? helper.Handle : helper.EnsureHandle();
            _source = HwndSource.FromHwnd(_hwnd);
            if (_source == null)
            {
                _hwnd = IntPtr.Zero;
                ReleaseInactiveHistory();
                StatusService.ReportBackgroundParts(StatusService.Part.Key("Clip_CaptureFailed"));
                return;
            }
            bool listener = false, hooked = false;
            try
            {
                _source.AddHook(WndProc);
                hooked = true;
                _hotkeyRegistered = RegisterHotKey(_hwnd, HotkeyId, MOD_WIN | MOD_SHIFT | 0x4000, VK_V);
                if (!_hotkeyRegistered) StatusService.ReportBackgroundParts(StatusService.Part.Key("Clip_HotkeyInUse"));
                listener = AddClipboardFormatListener(_hwnd);
                if (!listener) throw new InvalidOperationException("Clipboard listener unavailable.");
                lock (Lock)
                {
                    _saveTimer = new System.Threading.Timer(_ => FlushPending(), null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
                    if (_dirty) _saveTimer.Change(1500, System.Threading.Timeout.Infinite);
                }
                IsRunning = true;
            }
            catch (Exception ex)
            {
                if (listener) try { RemoveClipboardFormatListener(_hwnd); } catch { }
                if (_hotkeyRegistered) try { UnregisterHotKey(_hwnd, HotkeyId); } catch { }
                _hotkeyRegistered = false;
                if (hooked) try { _source.RemoveHook(WndProc); } catch { }
                _source = null;
                _hwnd = IntPtr.Zero;
                lock (Lock) { _saveTimer?.Dispose(); _saveTimer = null; }
                ReleaseInactiveHistory();
                StatusService.ReportBackgroundParts(UserError.StatusParts(ex));
            }
        }

        public static void Stop()
        {
            if (!IsRunning) return;
            try { if (_hotkeyRegistered) UnregisterHotKey(_hwnd, HotkeyId); } catch { }
            _hotkeyRegistered = false;
            try { RemoveClipboardFormatListener(_hwnd); } catch { }
            try { _source?.RemoveHook(WndProc); } catch { }
            _source = null;
            _hwnd = IntPtr.Zero;
            lock (Lock)
            {
                _saveTimer?.Dispose();
                _saveTimer = null;
                FlushPending();
                _lastSeen = null;
            }
            IsRunning = false;
            ReleaseInactiveHistory();
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!IsRunning || !AppSettingsService.Current.ClipboardHistoryEnabled) return IntPtr.Zero;
            if (msg == WM_HOTKEY && _hotkeyRegistered && hwnd == _hwnd && wParam.ToInt32() == HotkeyId)
            {
                HotkeyPressed?.Invoke();
                handled = true;
            }
            else if (msg == WM_CLIPBOARDUPDATE && hwnd == _hwnd)
            {
                TryCaptureClipboard();
            }
            return IntPtr.Zero;
        }

        private static void TryCaptureClipboard()
        {
            try
            {
                // Read marker and text from the same clipboard object and reject
                // changes while reading. Unknown/failed privacy metadata is not
                // permission to retain a copy.
                uint sequence = GetClipboardSequenceNumber();
                if (sequence == 0) return;
                var data = Clipboard.GetDataObject();
                if (data == null || !MayCapture(data)) return;
                var text = data.GetData(DataFormats.UnicodeText) as string;
                if (GetClipboardSequenceNumber() != sequence ||
                    string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength || text == _lastSeen) return;
                _lastSeen = text;

                lock (Lock)
                {
                    _history.RemoveAll(x => x == text);
                    _history.Insert(0, text);
                    if (_history.Count > MaxHistory) _history.RemoveRange(MaxHistory, _history.Count - MaxHistory);
                    _dirty = true;
                    _saveTimer?.Change(1500, System.Threading.Timeout.Infinite);
                }
                HistoryChanged?.Invoke();
            }
            catch { }
        }

        internal static bool MayCapture(IDataObject data)
        {
            try
            {
                if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false)) return false;
                foreach (string marker in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
                {
                    if (!data.GetDataPresent(marker, false)) continue;
                    var value = data.GetData(marker, false);
                    byte[]? bytes = value switch
                    {
                        MemoryStream stream when stream.Length == sizeof(int) => stream.ToArray(),
                        byte[] raw when raw.Length == sizeof(int) => raw,
                        _ => null
                    };
                    if (bytes == null || BitConverter.ToInt32(bytes, 0) != 1) return false;
                }
                return data.GetDataPresent(DataFormats.UnicodeText);
            }
            catch { return false; }
        }

        public static void CopyToClipboard(string text)
        {
            try { if (IsRunning) _lastSeen = text; Clipboard.SetText(text); }
            catch { }
        }

        public static void RemoveItem(string text)
        {
            lock (Lock)
            {
                if (_history.Remove(text)) _dirty = true;
                FlushPending();
            }
            HistoryChanged?.Invoke();
        }

        public static void ClearHistory()
        {
            lock (Lock)
            {
                _history.Clear();
                _lastSeen = null;
                _dirty = true;
                FlushPending();
                // Clearing also removes anything set aside earlier.
                try { File.Delete(StorePath + UnreadSuffix); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("Clipboard set-aside store: " + ex.GetType().Name); }
            }
            HistoryChanged?.Invoke();
        }

        // Set when a store is present but could not be read, so it is not overwritten unseen.
        private static bool _storeUnread;
        internal const string UnreadSuffix = ".unreadable";

        internal static bool SetAside(string storePath)
        {
            try
            {
                if (File.Exists(storePath)) File.Move(storePath, storePath + UnreadSuffix, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        private static void LoadPersisted(bool migrateLegacy = false)
        {
            try
            {
                if (!File.Exists(StorePath)) { _storeUnread = false; return; }
                if (new FileInfo(StorePath).Length > MaxHistoryFileBytes) { _storeUnread = true; return; }
                var items = DecodeStore(File.ReadAllBytes(StorePath), out bool legacy);
                if (items == null) { _storeUnread = true; return; }
                lock (Lock)
                {
                    _storeUnread = false;
                    _history.Clear();
                    _history.AddRange(items);
                    // Migrate only after explicit feature activation, not on a disabled read-only viewer.
                    if (legacy && migrateLegacy) _dirty = true;
                }
            }
            catch { _storeUnread = true; }
        }

        // Current stores are DPAPI protected for this user. A plain JSON list is the legacy
        // form and is reported so that it can be re-written encrypted. Anything else is null.
        internal static IReadOnlyList<string>? DecodeStore(byte[] bytes, out bool legacy)
        {
            legacy = false;
            string json;
            try
            {
                var plain = System.Security.Cryptography.ProtectedData.Unprotect(bytes, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                try { json = System.Text.Encoding.UTF8.GetString(plain); }
                finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(plain); }
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                json = System.Text.Encoding.UTF8.GetString(bytes);
                legacy = true;
            }
            try
            {
                var items = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json.TrimStart('\uFEFF'));
                return items?.Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= MaxTextLength)
                    .Distinct(StringComparer.Ordinal).Take(MaxHistory).ToList();
            }
            catch (System.Text.Json.JsonException) { legacy = false; return null; }
        }

        internal static byte[] EncodeStore(IReadOnlyList<string> history)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(history));
            try
            {
                return System.Security.Cryptography.ProtectedData.Protect(bytes, null,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser);
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
        }

        private static void FlushPending()
        {
            lock (Lock)
            {
                if (!_dirty) return;
                string? tmp = null;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
                    if (_storeUnread)
                    {
                        if (!SetAside(StorePath)) return;
                        _storeUnread = false;
                    }
                    if (_history.Count == 0)
                    {
                        if (File.Exists(StorePath)) File.Delete(StorePath);
                        _dirty = false;
                        return;
                    }
                    var encrypted = EncodeStore(_history);
                    tmp = StorePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllBytes(tmp, encrypted);
                    File.Move(tmp, StorePath, overwrite: true);
                    _dirty = false;
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError("Clipboard persistence failed: " + ex.Message); }
                finally { if (tmp != null && File.Exists(tmp)) try { File.Delete(tmp); } catch { } }
            }
        }
    }
}
