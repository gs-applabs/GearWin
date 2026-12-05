using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Xml;

namespace OptimizerWpf.Services;

// What an exception looks like on screen. Messages written by services and by .NET are often
// English: outside English they follow a sentence in the user's language and stay as the
// technical detail. Messages already taken from the catalog, and Windows' own, are shown alone.
internal static class UserError
{
    internal static string Text(Exception ex) => Text(ex, LanguageService.Current, LanguageService.T, LanguageService.IsCatalogText);

    internal static string Text(Exception ex, string language, Func<string, string> translate, Func<string, bool> fromCatalog)
    {
        if (ex is AggregateException { InnerExceptions.Count: 1 } aggregate) ex = aggregate.InnerExceptions[0];
        var message = ex.Message;
        if (language == "en" || ex is Win32Exception or COMException || fromCatalog(message)) return message;
        var lead = translate(KeyFor(ex));
        return string.IsNullOrWhiteSpace(message) ? lead : lead + " (" + message + ")";
    }

    internal static string KeyFor(Exception ex) => ex switch
    {
        UnauthorizedAccessException or SecurityException => "Err_Access",
        FileNotFoundException or DirectoryNotFoundException => "Err_Missing",
        InvalidDataException or FormatException or JsonException or XmlException => "Err_Data",
        HttpRequestException or SocketException => "Err_Network",
        TimeoutException => "Err_Timeout",
        OperationCanceledException => "Err_Cancelled",
        IOException => "Err_Disk",
        _ => "Err_Other",
    };

    internal static readonly string[] Keys =
        { "Err_Access", "Err_Missing", "Err_Data", "Err_Network", "Err_Timeout", "Err_Cancelled", "Err_Disk", "Err_Other" };
}
