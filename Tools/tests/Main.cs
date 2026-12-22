// Entry point for the plain-C# tests (code that doesn't depend on UnityEngine).
static class TestMain
{
    static int Main()
    {
        int failures = EvdevTests.Run();
        failures += ControlsTests.Run();
        System.Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) FAILED.");
        return failures == 0 ? 0 : 1;
    }
}
