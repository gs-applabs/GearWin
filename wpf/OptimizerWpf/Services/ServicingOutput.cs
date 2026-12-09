using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Decoding and progress for SFC, DISM and CHKDSK console output.
internal static class ServicingOutput
{
    // SFC writes UTF-16 to a redirected pipe; DISM and CHKDSK write the OEM code page.
    internal static Encoding EncodingFor(string fileName)
    {
        if (fileName.Equals("sfc.exe", StringComparison.OrdinalIgnoreCase)) return Encoding.Unicode;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
    }

    private static readonly Regex Percent = new(@"(?<![\d.,])(\d{1,3})(?:[.,]\d{1,2})?\s?%",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // The last complete percentage in the text; null when the tool has not printed one.
    internal static int? LastPercent(string text)
    {
        int? value = null;
        foreach (Match match in Percent.Matches(text))
            if (int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed <= 100)
                value = parsed;
        return value;
    }

    // Observes the stream as it is read; the caller keeps its own bound and ownership.
    internal sealed class ProgressReader(TextReader inner, IProgress<int> progress) : TextReader
    {
        private string _tail = "";
        private int _last = -1;

        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            var count = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count > 0) Observe(buffer.Span[..count].ToString());
            return count;
        }

        internal void Observe(string chunk)
        {
            var text = _tail + chunk;
            _tail = text.Length > 24 ? text[^24..] : text;
            if (LastPercent(text) is { } value && value > _last)
            {
                _last = value;
                // A failed progress observer must not stop draining the native process
                // pipe: otherwise SFC/DISM can block waiting for a reader.
                try { progress.Report(value); }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Servicing progress observer failed: " + ex.GetType().Name); }
            }
        }
    }
}
