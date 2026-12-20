using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class WrapperTargetTests
{
    private const string Wrapper = @"C:\Tools\bin\tool.cmd";
    private const string Beside = @"C:\Tools\bin\node.exe";
    private const string Inner = @"C:\Profiles\someone\AppData\Roaming\tool\cli.js";

    private static IReadOnlyList<string> Find(string tool, Dictionary<string, string> files) => WrapperTargets.Find(tool,
        files.ContainsKey, path => files.TryGetValue(path, out var text) ? text : null,
        name => name.Equals("APPDATA", StringComparison.OrdinalIgnoreCase) ? @"C:\Profiles\someone\AppData\Roaming" : null);

    [Fact]
    public void LiteralTargetsOfABatchWrapperAreListedButCommentsAndComputedPathsAreNot()
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Wrapper] = string.Join("\r\n", "@echo off", @"rem C:\Tools\old.exe", @":: C:\Tools\older.exe",
                @"SET ""NODE=%~dp0\node.exe""", @"""%NODE%"" ""%APPDATA%\tool\cli.js"" %*",
                @"""%%F\computed.exe""", @"C:\Missing\gone.exe"),
            [Beside] = "", [Inner] = "", [@"C:\Tools\old.exe"] = "", [@"C:\Tools\older.exe"] = "",
        };
        Assert.Equal(new[] { Beside, Inner }, Find(Wrapper, files));
    }

    [Fact]
    public void ScoopShimTargetsAreFollowedOnce()
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [@"C:\Shims\tool.exe"] = "", [@"C:\Shims\tool.shim"] = "path = \"" + Wrapper + "\"\r\n",
            [Wrapper] = "\"%~dp0node.exe\" \"%~dp0tool.cmd\"", [Beside] = "",
        };
        Assert.Equal(new[] { Wrapper, Beside }, Find(@"C:\Shims\tool.exe", files));
    }

    [Fact]
    public void AnElevatedRunAsksAboutAnUnprotectedTargetOfAProtectedWrapper()
    {
        var inner = System.IO.Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(inner, "target fixture");
            var asked = new List<string>();
            bool answer = false;
            var gate = new ElevatedToolGate(() => true, path => path == Wrapper || path == Beside,
                path => { asked.Add(path); return answer; }, _ => new[] { Beside, inner });
            Assert.False(gate.Allows(Wrapper, userAction: true));
            Assert.Equal(inner, Assert.Single(asked));
            answer = true;
            Assert.True(gate.Allows(Wrapper, userAction: true));
            Assert.True(gate.Allows(Wrapper, userAction: false));
            Assert.Equal(2, asked.Count);
        }
        finally { System.IO.File.Delete(inner); }
    }
}
