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
            internal string? HistoryKey;
            internal string? HistoryArgumentKey;
            internal ResultText? Structured;
            internal string Display
            {
                get
                {
                    try { return Structured?.Display ?? Bound(Render?.Invoke() ?? RenderLegacyText(Message)); }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceWarning("Status renderer failed: " + ex.GetType().Name);
                        return Bound(RenderLegacyText(Message));
                    }
                }
            }
            public readonly DateTime Started = DateTime.UtcNow;
            internal bool Legacy;
            internal bool Background;
        }

        // Legacy completion callbacks may capture Ready before a language switch
        // and publish it later. Recognize only the reserved catalog Ready phrase,
        // never translate arbitrary tool output or user-provided filenames.
        private static readonly Lazy<HashSet<string>> ReadyAliases = new(() =>
            LanguageService.AllTranslations.Values.Where(d => d.ContainsKey("Ready"))
                .Select(d => d["Ready"]).ToHashSet(StringComparer.Ordinal));

        internal static string RenderLegacyText(string message) =>
            message.Length != 0 && ReadyAliases.Value.Contains(message) ? LanguageService.T("Ready") : message;

        // Store only catalog keys or bounded literal results, never UI closures.
        private static string Bound(string value) => value.Length > 4096 ? value[..4096] + "…" : value;
        // Catalog and literal fragments stay immutable in the existing result store.
        internal readonly record struct Part(string Value, bool IsKey = false, string? LiteralArgument = null, bool ArgumentIsKey = false)
        {
            internal static Part Key(string key) => new(key, true);
            internal static Part Literal(string value) => new(value);
            internal static Part Format(string key, string literalArgument) => new(key, true, literalArgument);
            internal static Part FormatKey(string key, string argumentKey) => new(key, true, argumentKey, true);
            internal string Display
            {
                get
                {
                    var text = IsKey ? LanguageService.T(Value) : Value;
                    if (LiteralArgument == null) return text;
                    var argument = ArgumentIsKey ? LanguageService.T(LiteralArgument) : LiteralArgument;
                    try { return string.Format(text, argument); }
                    catch (FormatException) { return text + " " + argument; }
                }
            }
        }
        internal static string RenderParts(IEnumerable<Part> parts) => string.Concat(parts.Select(p => p.Display));
        internal const int MaxStoredPartChars = 8192;
        internal static Part[] CopyParts(IEnumerable<Part> parts)
        {
            // Bound retained data as well as rendered output. A list of 128
            // large diagnostics must not turn a short history row into a megabyte.
            var result = new List<Part>();
            int remaining = MaxStoredPartChars;
            foreach (var part in parts.Take(128))
            {
                string value = Bound(part.Value);
                string? argument = part.LiteralArgument == null ? null : Bound(part.LiteralArgument);
                int cost = value.Length + (argument?.Length ?? 0);
                if (cost > remaining)
                {
                    if (remaining > 0) result.Add(Part.Literal("…"));
                    break;
                }
                result.Add(new Part(value, part.IsKey, argument, part.ArgumentIsKey));
                remaining -= cost;
                if (remaining == 0) break;
            }
            return result.ToArray();
        }

        internal readonly record struct ResultText(string? Value, bool IsKey = false, Part[]? Arguments = null, string? Suffix = null, string? Label = null, bool LabelIsKey = false, string? Separator = null, Part[]? Parts = null)
        {
            internal bool HasValue => Parts is { Length: > 0 } || !string.IsNullOrWhiteSpace(Value);
            internal string Display
            {
                get
                {
                    if (!HasValue) return "";
                    if (Parts != null) return Bound(RenderParts(Parts));
                    var text = IsKey ? LanguageService.T(Value!) : RenderLegacyText(Value!);
                    if (Label != null) text = (LabelIsKey ? LanguageService.T(Label) : Label) + Separator + text;
                    if (Arguments == null) return Bound(text + Suffix);
                    try { return Bound(string.Format(text, Arguments.Select(p => (object)p.Display).ToArray())); }
                    catch (FormatException) { return Bound(text + " " + string.Join(" ", Arguments.Select(p => p.Display))); }
                }
            }
            internal int StoredChars => (Value?.Length ?? 0) + (Suffix?.Length ?? 0) +
                (Label?.Length ?? 0) + (Separator?.Length ?? 0) +
                (Arguments?.Sum(p => p.Value.Length + (p.LiteralArgument?.Length ?? 0)) ?? 0) +
                (Parts?.Sum(p => p.Value.Length + (p.LiteralArgument?.Length ?? 0)) ?? 0);
            internal bool Equivalent(ResultText other) =>
                Value == other.Value && IsKey == other.IsKey && Suffix == other.Suffix &&
                Label == other.Label && LabelIsKey == other.LabelIsKey && Separator == other.Separator &&
                (Arguments ?? Array.Empty<Part>()).SequenceEqual(other.Arguments ?? Array.Empty<Part>()) &&
                (Parts ?? Array.Empty<Part>()).SequenceEqual(other.Parts ?? Array.Empty<Part>());
            internal static ResultText Literal(string value) => new(Bound(value));
            internal static ResultText Key(string key) => new(key, true);
            internal static ResultText KeySuffix(string key, string suffix) => new(key, true, Suffix: Bound(suffix));
            internal static ResultText LabeledKey(string label, bool labelIsKey, string separator, string key) =>
                new(key, true, Label: Bound(label), LabelIsKey: labelIsKey, Separator: Bound(separator));
            internal static ResultText Composite(IEnumerable<Part> parts) =>
                new(null, Parts: CopyParts(parts));
            internal static ResultText Format(string key, string[] arguments) => FormatParts(key, arguments.Select(Part.Literal));
            internal static ResultText FormatParts(string key, IEnumerable<Part> arguments) => new(key, true, CopyParts(arguments));
        }

        // Historical activity is a snapshot of active scopes, not a copy of the
        // rendered aggregate (which includes idle Ready, notices and old results).
        // Keep only immutable keys or bounded literal observations, never delegates.
        internal readonly record struct ActivityLabel(string Value, bool IsKey = false, string? ArgumentKey = null, ResultText? Structured = null)
        {
            internal int StoredChars => Value.Length + (ArgumentKey?.Length ?? 0) + (Structured?.StoredChars ?? 0);
            internal bool Equivalent(ActivityLabel other) => Value == other.Value && IsKey == other.IsKey &&
                ArgumentKey == other.ArgumentKey && (Structured.HasValue
                    ? other.Structured.HasValue && Structured.Value.Equivalent(other.Structured.Value)
                    : !other.Structured.HasValue);
            internal string Display
            {
                get
                {
                    if (Structured.HasValue) return Structured.Value.Display;
                    if (!IsKey) return Value;
                    var text = LanguageService.T(Value);
                    if (ArgumentKey == null) return text;
                    try { return string.Format(text, LanguageService.T(ArgumentKey)); }
                    catch (FormatException) { return text + " " + LanguageService.T(ArgumentKey); }
                }
            }
        }

        internal const int MaxHistoryRowChars = 16384;
        internal static ActivityLabel[] BoundHistory(IEnumerable<ActivityLabel> labels)
        {
            var result = new List<ActivityLabel>();
            int remaining = MaxHistoryRowChars;
            foreach (var label in labels.Take(32))
            {
                if (result.Any(previous => previous.Equivalent(label))) continue;
                if (label.StoredChars > remaining)
                {
                    if (remaining > 0) result.Add(new ActivityLabel("…"));
                    break;
                }
                result.Add(label);
                remaining -= label.StoredChars;
                if (remaining == 0) break;
            }
            return result.ToArray();
        }

        internal sealed record StatusFrame(string Message, bool Busy, int Count, string[] Active, string Notice, string[] Recent, int ForegroundCount, string Completion);

        public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(3);
        private static readonly State Shared = new();
        public static event Action<string, bool>? Changed
        {
            add => Shared.Changed += value;
            remove => Shared.Changed -= value;
        }
        public static (string Message, bool Busy) Snapshot() => Shared.Snapshot();
        internal static (int Count, string[] Active, string Notice, string[] Recent) Details() => Shared.Details();
        internal static StatusFrame Capture() => Shared.Capture();
        internal static ActivityLabel[] CaptureActivityHistory() => Shared.CaptureActivityHistory();
        public static void SetBusy(string message) => Shared.SetBusy(message);
        public static void SetIdle(string message) => Shared.SetIdle(message);
        public static void Report(string message) => Shared.Report(message);
        internal static void ReportKey(string key) => Shared.ReportKey(key);
        internal static void ReportFormat(string key, params string[] arguments) => Shared.ReportFormat(key, arguments);
        internal static void ReportParts(params Part[] parts) => Shared.ReportParts(parts);
        internal static void ReportBackgroundParts(params Part[] parts) => Shared.ReportBackgroundParts(parts);
        internal static void ReportFormatParts(string key, params Part[] arguments) => Shared.ReportFormatParts(key, arguments);
        public static int ActiveCount => Shared.ActiveCount;
        internal static int ForegroundCount => Shared.ForegroundCount;
        public static Scope BeginScope(string message) => Shared.BeginScope(message);
        internal static Scope BeginLocalizedScope(Func<string> render, bool background = false) => Shared.BeginScope("", render, background);
        internal static Scope BeginPartsScope(params Part[] parts) => Shared.BeginScope("", structured: ResultText.Composite(parts));
        internal static Scope BeginKeyScope(string key, bool background = false) =>
            Shared.BeginScope("", background: background, structured: ResultText.Key(key));
        internal static Scope BeginCatalogScope(string templateKey, string argumentKey, bool background = false) =>
            Shared.BeginScope("", background: background, structured: ResultText.FormatParts(templateKey, new[] { Part.Key(argumentKey) }));

        // One operation, one retained outcome: completed, not confirmed or cancelled.
        internal static System.Threading.Tasks.Task<bool> RunOwnedAsync(string workKey,
            Func<System.Threading.Tasks.Task<bool>> action, string failedKey = "Adv_OpNotConfirmed") =>
            Shared.RunOwnedAsync(workKey, action, failedKey);

        public sealed class Scope : IDisposable
        {
            private readonly State _owner;
            internal readonly Entry Item;
            internal bool Ended;
            internal Scope(State owner, Entry item) { _owner = owner; Item = item; }
            public void Update(string message) => _owner.Update(this, message);
            internal void UpdateLocalized(Func<string> render) => _owner.Update(this, "", render);
            internal void UpdateParts(params Part[] parts) => _owner.Update(this, "", structured: ResultText.Composite(parts));
            internal void UpdateFormatParts(string key, params Part[] args) => _owner.Update(this, "", structured: ResultText.FormatParts(key, args));
            internal void UpdateKey(string key) => _owner.Update(this, "", structured: ResultText.Key(key));
            internal void UpdateCatalog(string templateKey, string argumentKey) =>
                _owner.Update(this, "", structured: ResultText.FormatParts(templateKey, new[] { Part.Key(argumentKey) }));
            public void End(string finalMessage) => _owner.End(this, finalMessage);
            internal void EndKey(string key) => _owner.EndKey(this, key);
            internal void EndFormat(string key, params string[] arguments) => _owner.EndFormat(this, key, arguments);
            internal void EndKeySuffix(string key, string suffix) => _owner.EndKeySuffix(this, key, suffix);
            internal void EndLabeledKey(string label, bool labelIsKey, string separator, string key) =>
                _owner.EndLabeledKey(this, label, labelIsKey, separator, key);
            internal void EndParts(IEnumerable<Part> parts) => _owner.EndParts(this, parts);
            public void Dispose() => End("");
        }

        // The application uses one state; tests can exercise identical semantics
        // without unrelated UI tests starting work on the process-wide service.
        internal sealed class State
        {
            internal event Action<string, bool>? Changed;

            internal async System.Threading.Tasks.Task<bool> RunOwnedAsync(string workKey,
                Func<System.Threading.Tasks.Task<bool>> action, string failedKey)
            {
                using var activity = BeginScope("", structured: ResultText.Key(workKey));
                try
                {
                    var confirmed = await action();
                    activity.EndLabeledKey(workKey, true, ": ", confirmed ? "Sys_Completed" : failedKey);
                    return confirmed;
                }
                catch (OperationCanceledException) { activity.EndKey("Err_Cancelled"); throw; }
                catch { activity.EndLabeledKey(workKey, true, ": ", failedKey); throw; }
            }
            private readonly List<Entry> _active = new();
            private readonly object _lock = new();
            private sealed record LegacyNode(Entry Entry, LegacyNode? Parent);
            private readonly AsyncLocal<LegacyNode?> Legacy = new();
            private ResultText _idleMessage;
            private ResultText _notice;
            private ResultText _completion;
            // Session-only, bounded explicit results; never persist arbitrary status text.
            private readonly Queue<ResultText> _recent = new();

            private void RememberResult(ResultText result)
            {
                if (!result.HasValue) return;
                _recent.Enqueue(result);
                while (_recent.Count > 20) _recent.Dequeue();
                // Ready is a state, not evidence that an earlier explicit
                // result should be forgotten.
                if (result.Display != LanguageService.T("Ready") || !_completion.HasValue)
                    _completion = result;
            }

            internal (int Count, string[] Active, string Notice, string[] Recent) Details()
            {
                var frame = Capture();
                return (frame.Count, frame.Active, frame.Notice, frame.Recent);
            }

            // Only abandoned legacy entries can expire. A tracked backup may run for hours.
            private void Prune() => _active.RemoveAll(e => e.Legacy && DateTime.UtcNow - e.Started > StaleAfter);

            internal StatusFrame Capture()
            {
                lock (_lock)
                {
                    Prune();
                    var active = _active.Select(e => e.Display).ToArray();
                    var busy = active.Length != 0;
                    var notice = _notice.Display;
                    int foreground = _active.Count(e => !e.Background);
                    var visible = foreground > 0
                        ? active.Where((_, i) => !_active[i].Background)
                        : active.AsEnumerable();
                    var parts = visible.Where(m => !string.IsNullOrWhiteSpace(m));
                    var completion = _completion.Display;
                    var idle = _idleMessage.Display;
                    if (foreground == 0)
                    {
                        if (string.IsNullOrWhiteSpace(idle) || idle == LanguageService.T("Ready"))
                            idle = completion.Length == 0 ? idle : completion;
                        if (idle.Length > 0) parts = new[] { idle }.Concat(parts);
                    }
                    else if (completion.Length > 0 && completion != LanguageService.T("Ready"))
                    {
                        // Foreground work leads; the last real completion
                        // remains available during concurrent scope admission.
                        parts = parts.Append(completion);
                    }
                    if (busy && !string.IsNullOrWhiteSpace(notice)) parts = parts.Append(notice);
                    var message = string.Join("  •  ", parts.Distinct());
                    return new StatusFrame(message, busy, active.Length, active, notice,
                        _recent.Reverse().Select(result => result.Display).ToArray(), foreground, completion);
                }
            }

            internal ActivityLabel[] CaptureActivityHistory()
            {
                lock (_lock)
                {
                    Prune();
                    // Only live work belongs in the activity log. Preserve the
                    // same foreground preference as the primary status surface.
                    var foreground = _active.Any(e => !e.Background);
                    return BoundHistory(_active.Where(e => !foreground || !e.Background)
                        .Select(e => e.Structured.HasValue
                            ? new ActivityLabel("", Structured: e.Structured)
                            : e.HistoryKey != null
                                ? new ActivityLabel(e.HistoryKey, true, e.HistoryArgumentKey)
                                : new ActivityLabel(Bound(e.Display)))
                        .Where(e => e.Structured?.HasValue == true || !string.IsNullOrWhiteSpace(e.Value)));
                }
            }

            internal (string Message, bool Busy) Snapshot()
            {
                var frame = Capture();
                return (frame.Message, frame.Busy);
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
                var entry = new Entry { Message = Bound(message), Legacy = true };
                lock (_lock) { Prune(); if (_active.Count == 0) _idleMessage = default; _active.Add(entry); _notice = default; }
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
                        RememberResult(ResultText.Literal(message));
                        if (!string.IsNullOrWhiteSpace(message)) _idleMessage = ResultText.Literal(message);
                        _notice = default;
                    }
                    else if (node == null)
                    {
                        // An unmatched idle notification is not a completion.
                        // A flowed copy of a retired legacy node is stale and
                        // must not replace a newer owner's result or notice.
                        if (_active.Count == 0)
                        {
                            if (!_completion.HasValue) _idleMessage = ResultText.Literal(message);
                        }
                        else _notice = ResultText.Literal(message);
                    }
                }
                Publish();
            }

            internal void Report(string message) => ReportResult(ResultText.Literal(message));
            internal void ReportKey(string key) => ReportResult(ResultText.Key(key));
            internal void ReportFormat(string key, params string[] arguments) => ReportResult(ResultText.Format(key, arguments));

            internal void ReportParts(IEnumerable<Part> parts) => ReportResult(ResultText.Composite(parts));
            internal void ReportFormatParts(string key, IEnumerable<Part> arguments) => ReportResult(ResultText.FormatParts(key, arguments));
            // Background diagnostics must not displace a foreground operation or
            // its retained completion. Keep the bounded history even when busy.
            internal void ReportBackgroundParts(IEnumerable<Part> parts)
            {
                var result = ResultText.Composite(parts);
                if (!result.HasValue) return;
                lock (_lock)
                {
                    Prune();
                    _recent.Enqueue(result);
                    while (_recent.Count > 20) _recent.Dequeue();
                    if (!_active.Any(e => !e.Background) && !_completion.HasValue)
                        _idleMessage = result;
                }
                Publish();
            }

            private void ReportResult(ResultText result)
            {
                lock (_lock)
                {
                    Prune();
                    if (_active.Count == 0) _idleMessage = result;
                    else _notice = result;
                }
                Publish();
            }

            internal int ActiveCount { get { lock (_lock) { Prune(); return _active.Count; } } }
            internal int ForegroundCount { get { lock (_lock) { Prune(); return _active.Count(e => !e.Background); } } }

            internal Scope BeginScope(string message, Func<string>? render = null, bool background = false, string? historyKey = null, string? historyArgumentKey = null, ResultText? structured = null)
            {
                var entry = new Entry { Message = Bound(message), Render = render, Background = background, HistoryKey = historyKey, HistoryArgumentKey = historyArgumentKey, Structured = structured };
                lock (_lock)
                {
                    Prune();
                    if (!background)
                    {
                        if (!_active.Any(e => !e.Background)) _idleMessage = default;
                        _notice = default;
                    }
                    _active.Add(entry);
                }
                Publish();
                return new Scope(this, entry);
            }

            internal void Update(Scope scope, string message, Func<string>? render = null, string? historyKey = null, string? historyArgumentKey = null, ResultText? structured = null)
            {
                lock (_lock)
                {
                    if (scope.Ended) return;
                    bool sameStructured = structured.HasValue
                        ? scope.Item.Structured.HasValue && scope.Item.Structured.Value.Equivalent(structured.Value)
                        : !scope.Item.Structured.HasValue;
                    if (sameStructured && scope.Item.Message == message && scope.Item.Render == render &&
                        scope.Item.HistoryKey == historyKey && scope.Item.HistoryArgumentKey == historyArgumentKey && !_notice.HasValue) return;
                    scope.Item.Message = Bound(message);
                    scope.Item.Render = render;
                    scope.Item.HistoryKey = historyKey;
                    scope.Item.HistoryArgumentKey = historyArgumentKey;
                    scope.Item.Structured = structured;
                    if (!scope.Item.Background) _notice = default;
                }
                Publish();
            }

            internal void End(Scope scope, string finalMessage) => EndResult(scope, ResultText.Literal(finalMessage));
            internal void EndKey(Scope scope, string key) => EndResult(scope, ResultText.Key(key));
            internal void EndFormat(Scope scope, string key, string[] arguments) => EndResult(scope, ResultText.Format(key, arguments));
            internal void EndKeySuffix(Scope scope, string key, string suffix) => EndResult(scope, ResultText.KeySuffix(key, suffix));
            internal void EndLabeledKey(Scope scope, string label, bool labelIsKey, string separator, string key) =>
                EndResult(scope, ResultText.LabeledKey(label, labelIsKey, separator, key));

            internal void EndParts(Scope scope, IEnumerable<Part> parts) => EndResult(scope, ResultText.Composite(parts));
            private void EndResult(Scope scope, ResultText finalMessage)
            {
                lock (_lock)
                {
                    if (scope.Ended) return;
                    scope.Ended = true;
                    _active.Remove(scope.Item);
                    Prune();
                    if (!scope.Item.Background)
                    {
                        RememberResult(finalMessage);
                        if (finalMessage.HasValue) _idleMessage = finalMessage;
                        _notice = default;
                    }
                }
                Publish();
            }

        }
    }
}
