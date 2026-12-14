using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace OptimizerWpf.Services
{
    // Αντιγραφή ευαίσθητου κειμένου (κωδικοί browser / Wi-Fi) στο πρόχειρο ΜΕ αυτόματο καθαρισμό: πριν, ο κωδικός
    // έμενε στο πρόχειρο επ' άπειρον (και στο ιστορικό Win+V) μέχρι να αντικατασταθεί από κάτι άλλο. Καθαρίζουμε
    // μετά από λίγα δευτερόλεπτα ΜΟΝΟ αν το πρόχειρο περιέχει ακόμα ΑΚΡΙΒΩΣ το δικό μας κείμενο (δεν πειράζουμε
    // κάτι που αντέγραψε ο χρήστης στο μεταξύ). Η εξαίρεση από το ιστορικό/cloud πρόχειρο γίνεται με τα επίσημα
    // formats "ExcludeClipboardContentFromMonitorProcessing" και "CanIncludeInClipboardHistory"=0.
    public static class SecureClipboardService
    {
        private const int ClearAfterSeconds = 30;
        internal const int MaxClearRetries = 5;
        private const string OwnershipFormat = "GearWin.SensitiveClipboard.Generation";
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseClipboard();
        private static DispatcherTimer? _timer;

        internal static bool ShouldClear(uint ownedSequence, uint currentSequence) =>
            ownedSequence != 0 && ownedSequence == currentSequence;

        internal static bool MatchesOwnership(object? data, Guid token)
        {
            byte[]? bytes = data switch
            {
                MemoryStream stream when stream.Length == 16 => stream.ToArray(),
                byte[] raw when raw.Length == 16 => raw,
                _ => null
            };
            return bytes != null && new Guid(bytes) == token;
        }

        // True means finished (cleared or no longer ours); false means temporarily unavailable.
        private static bool ClearOwnedSequence(uint sequence)
        {
            if (!OpenClipboard(IntPtr.Zero)) return false;
            try
            {
                if (!ShouldClear(sequence, ClipboardManagerService.GetClipboardSequenceNumber())) return true;
                return EmptyClipboard();
            }
            finally { CloseClipboard(); }
        }

        public static void SetSensitiveText(string text)
        {
            var data = new DataObject();
            data.SetText(text);
            // 0 = μην συμπεριληφθεί στο ιστορικό (Win+V) / cloud clipboard.
            data.SetData("CanIncludeInClipboardHistory", new System.IO.MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("CanUploadToCloudClipboard", new System.IO.MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(BitConverter.GetBytes(1)));
            var token = Guid.NewGuid();
            data.SetData(OwnershipFormat, new MemoryStream(token.ToByteArray()));
            Clipboard.SetDataObject(data, copy: true);

            // Track ownership by clipboard generation, never retain a password
            // in a timer closure or clear a later copy of the same text.
            _timer?.Stop();
            _timer = null;
            uint sequence = ClipboardManagerService.GetClipboardSequenceNumber();
            try
            {
                if (sequence == 0 || !MatchesOwnership(Clipboard.GetData(OwnershipFormat), token) ||
                    ClipboardManagerService.GetClipboardSequenceNumber() != sequence) return;
            }
            catch { return; }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ClearAfterSeconds) };
            _timer = timer;
            int retries = 0;
            EventHandler? tick = null;
            tick = (_, _) =>
            {
                timer.Stop();
                if (ReferenceEquals(_timer, timer))
                {
                    bool completed = false;
                    try { completed = ClearOwnedSequence(sequence); }
                    catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Clipboard clear not confirmed: " + ex.GetType().Name); }
                    if (!completed && retries++ < MaxClearRetries)
                    {
                        timer.Interval = TimeSpan.FromSeconds(1);
                        timer.Start();
                        return;
                    }
                    _timer = null;
                }
                timer.Tick -= tick;
            };
            timer.Tick += tick;
            timer.Start();
        }
    }
}
