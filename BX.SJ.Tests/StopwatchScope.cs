using System.Diagnostics;

namespace BX.SJ.Tests;

internal readonly struct StopwatchScope : IDisposable
{
    private readonly Stopwatch sw = new();
    private readonly string? name;

    public StopwatchScope()
    {
        sw.Start();
    }
    public StopwatchScope(string? name = null) : this()
    {
        this.name = name;
    }
    public void Dispose()
    {
        sw.Stop();

        long n = sw.ElapsedMilliseconds;
        string units = "ms";
        if (n <= 0) { n = sw.ElapsedTicks; units = "ticks"; }
        Console.WriteLine($"StopwatchScope<{name}> | Taken {n} {units}.");
    }
}
