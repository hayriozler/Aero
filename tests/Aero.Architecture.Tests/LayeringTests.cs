using System.Xml.Linq;

namespace Aero.Architecture.Tests;

/// <summary>
/// Guards the dependency direction: Domain/Contracts &lt;- Application &lt;- Infrastructure, with hosts
/// (Api/Web/Gateway) wiring them together. Rules are checked against the transitive
/// ProjectReference graph read from the .csproj files, so an unused reference still fails.
/// </summary>
public class LayeringTests
{
    private static readonly string _root = FindRepositoryRoot();
    private static readonly Dictionary<string, string> _projectPaths = FindProjects();

    [Fact]
    public void Application_projects_never_depend_on_Infrastructure()
    {
        var violations = Projects("Application")
            .SelectMany(p => Closure(p).Where(IsInfrastructure).Select(d => $"{p} -> {d}"))
            .ToList();

        Assert.True(violations.Count == 0, Describe(violations));
    }

    [Fact]
    public void Infrastructure_projects_depend_on_their_Application_project()
    {
        // Flight.Infrastructure and Fids.Infrastructure share names with their Application siblings.
        foreach (var infra in Projects("Infrastructure"))
        {
            var app = infra.Replace(".Infrastructure", ".Application");
            if (!_projectPaths.ContainsKey(app)) continue;
            Assert.Contains(app, Closure(infra));
        }
    }

    [Fact]
    public void Domain_and_Contracts_projects_do_not_depend_on_upper_layers()
    {
        var violations = Projects("Domain").Concat(Projects("Contracts"))
            .SelectMany(p => Closure(p)
                .Where(d => IsInfrastructure(d) || d.EndsWith(".Application") || d.EndsWith(".Api") || d.EndsWith(".Web"))
                .Select(d => $"{p} -> {d}"))
            .ToList();

        Assert.True(violations.Count == 0, Describe(violations));
    }

    [Fact]
    public void Shared_messaging_never_depends_on_Infrastructure()
    {
        // Its name ends in neither Application nor Domain, so the rules above do not cover it.
        Assert.True(_projectPaths.ContainsKey("Aero.Shared.Messaging"));
        var violations = Closure("Aero.Shared.Messaging").Where(IsInfrastructure).ToList();
        Assert.True(violations.Count == 0, Describe(violations));
        Assert.Contains("Aero.Shared.Messaging", Closure("Aero.Shared.Messaging.Infrastructure"));
    }

    [Theory]
    [InlineData("Aero.Gateway")]
    [InlineData("Aero.Flight.Web")]
    [InlineData("Aero.Scanner.WebApp")]
    public void Front_end_and_gateway_projects_do_not_pull_in_the_data_layer(string project)
    {
        var violations = Closure(project).Where(IsInfrastructure).Select(d => $"{project} -> {d}").ToList();
        Assert.True(violations.Count == 0, Describe(violations));
    }

    private static bool IsInfrastructure(string name) => name.EndsWith(".Infrastructure");

    private static IEnumerable<string> Projects(string layer) =>
        _projectPaths.Keys.Where(n => n.EndsWith("." + layer, StringComparison.Ordinal));

    private static string Describe(List<string> violations) =>
        "Layering violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations);

    private static HashSet<string> Closure(string project)
    {
        var seen = new HashSet<string>();
        var stack = new Stack<string>();
        stack.Push(project);
        while (stack.Count > 0)
        {
            foreach (var reference in DirectReferences(stack.Pop()))
                if (seen.Add(reference)) stack.Push(reference);
        }
        return seen;
    }

    private static IEnumerable<string> DirectReferences(string project)
    {
        if (!_projectPaths.TryGetValue(project, out var path)) yield break;
        var document = XDocument.Load(path);
        foreach (var include in document.Descendants("ProjectReference").Select(e => (string?)e.Attribute("Include")))
        {
            if (include is null) continue;
            var file = include.Replace('\\', '/').Split('/').Last();
            yield return Path.GetFileNameWithoutExtension(file);
        }
    }

    private static Dictionary<string, string> FindProjects() =>
        Directory.EnumerateFiles(Path.Combine(_root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), p => p);

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Aero.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Could not find Aero.slnx above the test output directory.");
    }
}
