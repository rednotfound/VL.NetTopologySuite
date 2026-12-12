using NUnit.Framework;
using VL.TestFramework;

namespace VL.NetTopologySuite.PatchTests;

// Every help patch, loaded and compiled by vvvv's own compiler, then run for one frame by its own
// runtime; and patches broken on purpose, which must fail - a check that cannot go red is not a
// check. Carried from VL.Mapsui (2026-12-09) on 2026-12-12, with the move to vvvv 8.0. Needs
// build.ps1 first: VL.NetTopologySuite is found as a package in dist\, as vvvv finds it.
[TestFixture, NonParallelizable]
public class PatchTests
{
    static readonly string Repo = FindRepo();
    static TestEnvironment env = null!;

    [OneTimeSetUp]
    public void Setup() => env = TestEnvironmentLoader.Load(FindVvvv(), SearchPaths());

    [OneTimeTearDown]
    public void TearDown() => env?.Dispose();

    public static IEnumerable<TestCaseData> HelpPatches() =>
        Directory.GetFiles(Path.Combine(Repo, "help", "VL.NetTopologySuite"), "*.vl")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => new TestCaseData(f).SetName("{m}: " + Path.GetFileNameWithoutExtension(f)));

    [TestCaseSource(nameof(HelpPatches))]
    public async Task Help_compiles(string file) => await env.LoadAndTestAsync(file);

    [TestCaseSource(nameof(HelpPatches))]
    public Task Help_runs_a_frame(string file) => OnUiThread(() => env.LoadAndTestAsync(file, runEntryPoint: true));

    // Running an entry point needs a SynchronizationContext on the calling thread, and it must
    // survive the awaits inside LoadAndTestAsync - a plain one does not: the continuation lands on
    // the pool with none (measured in VL.Mapsui, 2026-12-09). Help patches may open windows (Skia's
    // Renderer in Find the shortest path). So: an STA thread with WinForms' context and a message
    // loop, as vvvv's own.
    static Task OnUiThread(Func<Task> work)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            var context = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            context.Post(async _ =>
            {
                try { await work(); done.SetResult(); }
                catch (Exception e) { done.SetException(e); }
                finally { Application.ExitThread(); }
            }, null);
            Application.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return done.Task;
    }

    // The throwing patch is a valid patch: it must compile, so its failure below is the run's.
    [Test]
    public async Task Throwing_patch_compiles()
        => await env.LoadAndTestAsync(Negative("Runtime Throws.vl"));

    // NEGATIVE tests: each MUST fail, with the message tools\Test-Patches.ps1 expects. They are
    // written as ordinary tests because NUnit records a failed assertion before it throws, so a
    // test cannot catch its own expected failure; the script runs them alone and inverts them.
    [Test, Explicit, Category("Negative")]
    public async Task Negative_unknown_node()
        => await env.LoadAndTestAsync(Negative("Compile UnknownNode.vl"));

    [Test, Explicit, Category("Negative")]
    public Task Negative_throws_when_run()
        => OnUiThread(() => env.LoadAndTestAsync(Negative("Runtime Throws.vl"), runEntryPoint: true));

    // A REAL help patch with a Throw (Message) added to its Application: proves the help patches'
    // own entry point runs, not only the hand-written one above - else "runs a frame" could pass on
    // a document whose entry point was never found. Written into the test's work directory and
    // deleted after; it resolves VL.NetTopologySuite through the search paths like the original.
    [Test, Explicit, Category("Negative")]
    public Task Negative_help_patch_with_a_throw_fails_when_run()
    {
        var help = Path.Combine(Repo, "help", "VL.NetTopologySuite", "HowTo Read and write WKT.vl");
        var text = File.ReadAllText(help);
        const string anchor = "CanvasType=\"Group\">";
        var at = text.IndexOf(anchor, text.IndexOf("Name=\"Application\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0), "the Application canvas was not found");
        var node = """
            <Node Bounds="20,20,45,19" Id="KrTqH3xZp8Wv2LmN5bYcDa">
              <p:NodeReference LastCategoryFullName="Control" LastDependency="VL.CoreLib.Experimental.vl">
                <Choice Kind="NodeFlag" Name="Node" Fixed="true" />
                <Choice Kind="OperationCallFlag" Name="Throw (Message)" />
              </p:NodeReference>
              <Pin Id="LsUrJ4yAq9Xw3MnO6cZdEb" Name="Message" Kind="InputPin" DefaultValue="VL.NetTopologySuite negative test: help patch ran" />
            </Node>
            """;
        var file = Path.Combine(TestContext.CurrentContext.WorkDirectory, "Negative help with a throw.vl");
        File.WriteAllText(file, text.Insert(at + anchor.Length, node), new System.Text.UTF8Encoding(true));
        return OnUiThread(async () =>
        {
            try { await env.LoadAndTestAsync(file, runEntryPoint: true); }
            finally { File.Delete(file); }
        });
    }

    static string Negative(string name) => Path.Combine(Repo, "test", "VL.NetTopologySuite.PatchTests", "Negative", name);

    // The package repositories every launch here needs (CLAUDE.md, Commands): this package and the
    // NTS packages build.ps1 installs. This package references nothing of the family.
    static string[] SearchPaths() =>
    [
        Path.Combine(Repo, "dist"),
        Path.Combine(Repo, "deps"),
    ];

    static string FindRepo()
    {
        var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "VL.NetTopologySuite.nuspec"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    // As tools\Find-Vvvv.ps1: the newest 8.x, a release folder before a preview build of it.
    // VVVV_EXE overrides, for a machine with vvvv somewhere else.
    static string FindVvvv()
    {
        var env = Environment.GetEnvironmentVariable("VVVV_EXE");
        if (!string.IsNullOrEmpty(env)) return env;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "vvvv");
        var best = Directory.GetDirectories(root, "vvvv_gamma_8.*")
            .Select(d => Path.GetFileName(d))
            .Where(n => File.Exists(Path.Combine(root, n, "vvvv.exe")))
            .OrderBy(n => System.Text.RegularExpressions.Regex.IsMatch(n, @"^vvvv_gamma_\d+\.\d+-\d+-g") ? 1 : 0)
            .FirstOrDefault() ?? throw new InvalidOperationException("no vvvv gamma 8.x under " + root);
        return Path.Combine(root, best, "vvvv.exe");
    }
}
