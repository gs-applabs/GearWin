using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptimizerWpf.Services;

// Callers serialize mutations with a resource-specific cross-process lease.
internal static class ProtectedOperationJournal
{
    internal const int MaxJournalBytes = 65536;

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static string PathFor(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z0-9_-]{1,100}\z"))
            throw new ArgumentException("Invalid journal name.");
        return Path.Combine(SecureStorage.RootDir, "operation-journals-v1", name + ".json");
    }

    internal static T? Read<T>(string path, Func<T, bool> validate) where T : class
    {
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if (!SecureStorage.IsProtectedFile(path)) throw new IOException("Untrusted operation journal.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxJournalBytes) throw new InvalidDataException("Oversized operation journal.");
        return Parse(stream, validate);
    }

    internal static T Parse<T>(Stream stream, Func<T, bool> validate) where T : class
    {
        try
        {
            // Enforce the limit on the bytes actually read, even for streams
            // without a reliable Length or when a source changes during reading.
            var bytes = new byte[MaxJournalBytes + 1];
            int length = 0;
            while (length < bytes.Length)
            {
                int read = stream.Read(bytes, length, bytes.Length - length);
                if (read == 0) break;
                length += read;
            }
            if (length > MaxJournalBytes) throw new InvalidDataException("Oversized operation journal.");
            using var doc = JsonDocument.Parse(bytes.AsMemory(0, length));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Expected operation journal object.");
            RejectDuplicateFields(doc.RootElement);
            var value = doc.RootElement.Deserialize<T>(Options);
            if (value == null || !validate(value)) throw new InvalidDataException("Invalid operation journal.");
            return value;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid operation journal JSON.", ex); }
    }

    private static void RejectDuplicateFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in element.EnumerateObject())
            {
                if (!keys.Add(prop.Name)) throw new InvalidDataException("Duplicate journal field.");
                RejectDuplicateFields(prop.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateFields(item);
    }

    internal static void Save<T>(string path, T value, Func<T, bool> validate, bool replace = false) where T : class
    {
        if (!validate(value)) throw new InvalidDataException("Invalid operation journal.");
        SecureStorage.SecureDirectory(Path.GetDirectoryName(path)!);
        if (replace && Read<T>(path, validate) == null)
            throw new IOException("Cannot replace a missing operation journal.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (bytes.Length > MaxJournalBytes) throw new InvalidDataException("Oversized operation journal.");
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool owned = false;
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                stream.Write(bytes);
                stream.Flush(true);
            }
            SetTrustedOwner(tmp);
            if (!SecureStorage.IsProtectedFile(tmp)) throw new IOException("Untrusted journal staging file.");
            // Validate the actual durable staged bytes before replacing the
            // last known recoverable checkpoint. A serializer/readback defect
            // must not destroy the only previously verified journal.
            if (!Equals(value, Read<T>(tmp, validate)))
                throw new IOException("Journal staging readback failed.");
            File.Move(tmp, path, replace);
            owned = false;
            if (!Equals(value, Read<T>(path, validate))) throw new IOException("Journal readback failed.");
        }
        finally
        {
            if (owned)
            {
                try { File.Delete(tmp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.TraceWarning("Journal staging cleanup failed: " + ex.GetType().Name);
                }
            }
        }
    }

    internal static void SetTrustedOwner(string path)
    {
        var info = new FileInfo(path);
        var security = info.GetAccessControl(AccessControlSections.Owner);
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        info.SetAccessControl(security);
    }
}
