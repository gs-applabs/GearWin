using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services;

internal sealed record ProjectScope(string Ecosystem, string Manifest, IReadOnlyList<string> Commands);

// Project dependencies belong to the project, and a project folder can carry configuration that
// redirects or scripts its package manager. GearWin therefore only recognises the manifests in a
// folder the user picks and lists the commands; it never runs them, elevated or otherwise.
internal static class ProjectScopeReview
{
    internal static IReadOnlyList<ProjectScope> Review(string folder) => Review(folder, name => File.Exists(Path.Combine(folder, name)),
        pattern => Directory.EnumerateFiles(folder, pattern).Select(Path.GetFileName).OfType<string>().Take(5).ToArray());

    internal static IReadOnlyList<ProjectScope> Review(string folder, Func<string, bool> exists, Func<string, IReadOnlyList<string>> find)
    {
        var result = new List<ProjectScope>();
        if (exists("package.json"))
        {
            var tool = exists("pnpm-lock.yaml") ? "pnpm" : exists("yarn.lock") ? "yarn" : "npm";
            result.Add(new(tool, "package.json", tool == "yarn"
                ? new[] { "yarn outdated", "yarn upgrade" } : new[] { tool + " outdated", tool + " update" }));
        }
        if (exists("composer.json")) result.Add(new("composer", "composer.json", new[] { "composer outdated --direct", "composer update" }));
        if (exists("Cargo.toml")) result.Add(new("cargo", "Cargo.toml", new[] { "cargo update --dry-run", "cargo update" }));
        if (exists("Gemfile")) result.Add(new("bundler", "Gemfile", new[] { "bundle outdated", "bundle update" }));
        if (exists("requirements.txt"))
            result.Add(new("pip", "requirements.txt", new[]
            {
                "python -m venv .venv", @".venv\Scripts\python -m pip install -r requirements.txt",
                @".venv\Scripts\python -m pip list --outdated",
            }));
        var dotnet = find("*.sln").Concat(find("*.slnx")).Concat(find("*.csproj")).FirstOrDefault();
        if (dotnet != null) result.Add(new(".NET", dotnet, new[] { "dotnet list package --outdated" }));
        return result;
    }

    internal static string Commands(string folder, IReadOnlyList<ProjectScope> scopes) =>
        string.Join(Environment.NewLine, new[] { "Set-Location -LiteralPath '" + folder.Replace("'", "''") + "'" }
            .Concat(scopes.SelectMany(s => s.Commands)));
}
