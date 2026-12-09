using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services
{
    // One identity per operation. Legacy calls are isolated by async execution flow;
    // new code should use BeginScope with deterministic disposal.
    public static class StatusService
    {

        public sealed class Entry
        {
            public string Message = "";
            internal Func<string>? Render;
            internal string Display => Render?.Invoke() ?? Message;
            public readonly DateTime Started = DateTime.UtcNow;
            internal bool Legacy;
        }

        public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(3);
        private static readonly State Shared = new();
        public static event Action<string, bool>? Changed
        {
            add => Shared.Changed += value;
            remove => Shared.Changed -= value;
        }
        public static (string Message, bool Busy) Snapshot() => Shared.Snapshot();
        internal static (int Count, string[] Active, string Notice, string[] Recent) Details() => Shared.Details();
        public static void SetBusy(string message) => Shared.SetBusy(message);
        public static void SetIdle(string message) => Shared.SetIdle(message);
        public static void Report(string message) => Shared.Report(message);
        public static int ActiveCount => Shared.ActiveCount;
        public static Scope BeginScope(string message) => Shared.BeginScope(message);
        internal static Scope BeginLocalizedScope(Func<string> render) => Shared.BeginScope("", render);

        public sealed class Scope : IDisposable
        {
            private readonly State _owner;
            internal readonly Entry Item;
            internal bool Ended;
            internal Scope(State owner, Entry item) { _owner = owner; Item = item; }
            public void Update(string message) => _owner.Update(this, message);
            internal void UpdateLocalized(Func<string> render) => _owner.Update(this, "", render);
            public void End(string finalMessage) => _owner.End(this, finalMessage);
            public void Dispose() => End("");
        }

        // The application uses one state; tests can exercise identical semantics
        // without unrelated UI tests starting work on the process-wide service.
        internal sealed class State
        {
            internal event Action<string, bool>? Changed;
            private readonly List<Entry> _active = new();
            private readonly object _lock = new();
            private sealed record LegacyNode(Entry Entry, LegacyNode? Parent);
            private readonly AsyncLocal<LegacyNode?> Legacy = new();
            private string _idleMessage = "";
            private string _notice = "";
            // Session-only, bounded explicit results; never persist arbitrary status text.
            private readonly Queue<string> _recent = new();

            private void RememberResult(string message)
            {
                if (string.IsNullOrWhiteSpace(message)) return;
                _recent.Enqueue(message.Length > 4096 ? message[..4096] + "…" : message);
                while (_recent.Count > 20) _recent.Dequeue();
            }

            internal (int Count, string[] Active, string Notice, string[] Recent) Details()
            {
                lock (_lock)
                {
                    Prune();
                    return (_active.Count, _active.Select(e => e.Display).ToArray(),
                        _notice, _recent.Reverse().ToArray());
                }
            }

            // Only abandoned legacy entries can expire. A tracked backup may run for hours.
            private void Prune() => _active.RemoveAll(e => e.Legacy && DateTime.UtcNow - e.Started > StaleAfter);

            internal (string Message, bool Busy) Snapshot()
            {
                lock (_lock)
                {
                    Prune();
                    bool busy = _active.Count != 0;
                    var text = busy ? Combine() : _idleMessage;
                    if (busy && !string.IsNullOrWhiteSpace(_notice)) text += "  •  " + _notice;
                    return (text, busy);
                }
            }

            private void Publish()
            {
                var (message, busy) = Snapshot();
                // A faulty or closing view must not prevent service work or lease release.
                var subscribers = Changed;
                if (subscribers == null) return;
                foreach (Action<string, bool> subscriber in subscribers.GetInvocationList())
                {
                    try { subscriber(message, busy); }
                    catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
                }
            }

            internal void SetBusy(string message)
            {
                var entry = new Entry { Message = message, Legacy = true };
                lock (_lock) { Prune(); if (_active.Count == 0) _idleMessage = ""; _active.Add(entry); _notice = ""; }
                Legacy.Value = new LegacyNode(entry, Legacy.Value);
                Publish();
            }

            internal void SetIdle(string message)
            {
                var node = Legacy.Value;
                lock (_lock)
                {
                    Prune();
                    // Never complete somebody else's scope, even for an unmatched legacy call.
                    bool owned = false;
                    if (node != null) { owned = _active.Remove(node.Entry); Legacy.Value = node.Parent; }
                    if (owned)
                    {
                        RememberResult(message);
                        if (!string.IsNullOrWhiteSpace(message)) _idleMessage = message;
                        _notice = "";
                    }
                    else if (_active.Count == 0) _idleMessage = message;
                    else _notice = message;
                }
                Publish();
            }

            internal void Report(string message)
            {
                lock (_lock)
                {
                    Prune();
                    if (_active.Count == 0) _idleMessage = message;
                    else _notice = message;
                }
                Publish();
            }

            internal int ActiveCount { get { lock (_lock) { Prune(); return _active.Count; } } }

            internal Scope BeginScope(string message, Func<string>? render = null)
            {
                var entry = new Entry { Message = message, Render = render };
                lock (_lock) { Prune(); if (_active.Count == 0) _idleMessage = ""; _active.Add(entry); _notice = ""; }
                Publish();
                return new Scope(this, entry);
            }

            private string Combine() => string.Join("  •  ", _active.Select(e => e.Message).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct());
            internal void Update(Scope scope, string message, Func<string>? render = null)
            {
                lock (_lock)
                {
                    if (scope.Ended || (scope.Item.Message == message && scope.Item.Render == render && _notice.Length == 0)) return;
                    scope.Item.Message = message;
                    scope.Item.Render = render;
                    _notice = "";
                }
                Publish();
            }

            internal void End(Scope scope, string finalMessage)
            {
                lock (_lock)
                {
                    if (scope.Ended) return;
                    scope.Ended = true;
                    _active.Remove(scope.Item);
                    Prune();
                    RememberResult(finalMessage);
                    if (!string.IsNullOrWhiteSpace(finalMessage)) _idleMessage = finalMessage;
                    _notice = "";
                }
                Publish();
            }

        }
    }
}
