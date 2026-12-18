using System;

namespace OptimizerWpf.Services
{
    // 6.5.3 - ΡΙΖΙΚΗ ΑΙΤΙΑ δύο παραπόνων του χρήστη στους ενημερωτές ("αν αλλάξω καρτέλα πρέπει να ξεκινήσω από την αρχή" και
    // "αν κάνω δύο φορές έλεγχο βλέπω τα ίδια αποτελέσματα δύο φορές"): κάθε αλλαγή καρτέλας/υπο-σελίδας δημιουργεί ΝΕΟ View, και η
    // κατάσταση "σαρώνει τώρα" ζούσε μόνο στο αντικείμενο του παλιού View. Το νέο View έδειχνε το κουμπί ελεύθερο, ο χρήστης
    // ξανάπατούσε σάρωση ενώ η πρώτη έτρεχε ακόμα, και οι δύο σαρώσεις πρόσθεταν τα αποτελέσματά τους στην ίδια (static) λίστα.
    // Η κατάσταση ζει πλέον εδώ (μία static παρουσία ανά λειτουργία): ένα νέο View τη διαβάζει κατά τη δημιουργία του και
    // ακούει το Changed όσο είναι φορτωμένο· το TryBegin επιτρέπει ΜΙΑ σάρωση τη φορά, από όποιο View κι αν πατηθεί το κουμπί.
    public sealed class ScanState
    {
        private readonly object _gate = new();

        public bool Busy { get; private set; }
        public bool Installing { get; private set; }
        /// <summary>Τελευταίο μήνυμα κατάστασης (επιβιώνει της αλλαγής καρτέλας). null = κανένα ακόμα.</summary>
        private string? _status;
        private StatusService.Part[]? _statusParts;
        public string? Status
        {
            get { lock (_gate) return _statusParts == null ? _status : StatusService.RenderParts(_statusParts); }
        }

        /// <summary>Ενεργοποιείται (στο νήμα που κάλεσε την αλλαγή) όταν αλλάξει η κατάσταση ή το μήνυμα.</summary>
        public event Action? Changed;

        /// <summary>Ξεκινά εργασία. False αν τρέχει ήδη μία (ο καλών πρέπει να επιστρέψει χωρίς να κάνει τίποτα).</summary>
        private void NotifyChanged()
        {
            var handlers = Changed;
            if (handlers == null) return;
            foreach (Action handler in handlers.GetInvocationList())
            {
                try { handler(); }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Scan observer failed: " + ex.GetType().Name); }
            }
        }

        public bool TryBegin(bool installing = false)
        {
            lock (_gate)
            {
                if (Busy) return false;
                Busy = true;
                Installing = installing;
            }
            NotifyChanged();
            return true;
        }

        public void End()
        {
            lock (_gate) { Busy = false; Installing = false; }
            NotifyChanged();
        }

        public void SetStatus(string? text)
        {
            lock (_gate) { _status = text; _statusParts = null; }
            NotifyChanged();
        }

        internal void SetStatusParts(params StatusService.Part[] parts)
        {
            lock (_gate) { _status = null; _statusParts = StatusService.CopyParts(parts); }
            NotifyChanged();
        }

        /// <summary>Μόνο για δοκιμές: επαναφορά σε αρχική κατάσταση.</summary>
        internal void Reset()
        {
            lock (_gate) { Busy = false; Installing = false; _status = null; _statusParts = null; }
            Changed = null;
        }
    }
}
