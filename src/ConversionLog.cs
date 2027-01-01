namespace ATRACTool_Reloaded;

// Flow only the current conversion's diagnostics to its progress window, including
// child tasks. Other windows and operations keep their normal debug output.
internal static class ConversionLog
{
    private static readonly AsyncLocal<Scope?> Current = new();

    internal static IDisposable Capture(Action<string> write) => new Scope(write);

    internal static void Write(string level, string message) => Current.Value?.Write($"[{level}] {message}");

    private sealed class Scope : IDisposable
    {
        private readonly Scope? previous;
        private readonly Action<string> write;
        private readonly object gate = new();
        private bool disposed;

        internal Scope(Action<string> write)
        {
            this.write = write;
            previous = Current.Value;
            Current.Value = this;
        }

        internal void Write(string message)
        {
            lock (gate) { if (!disposed) write(message); }
        }

        public void Dispose()
        {
            lock (gate) { disposed = true; }
            Current.Value = previous;
        }
    }
}
