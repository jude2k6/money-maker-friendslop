// Entry point for the plain-C# tests (code that doesn't depend on UnityEngine).
// Runs every static class here named *Tests, through its "public static int Run()", which returns the failure count.
using System.Linq;
using System.Reflection;

static class TestMain
{
    static int Main()
    {
        int failures = 0;
        string only = System.Environment.GetEnvironmentVariable("DOWNHILL_TESTS"); // one suite, by its full name
        var suites = typeof(TestMain).Assembly.GetTypes().Where(t => t.Name.EndsWith("Tests") && (string.IsNullOrEmpty(only) || t.Name == only)).OrderBy(t => t.Name, System.StringComparer.Ordinal);
        foreach (var suite in suites)
        {
            var run = suite.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
            if (run == null) { System.Console.WriteLine($"  FAIL  {suite.Name} has no public static Run()"); failures++; continue; }
            failures += (int)run.Invoke(null, null);
        }
        System.Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) FAILED.");
        return failures == 0 ? 0 : 1;
    }
}
