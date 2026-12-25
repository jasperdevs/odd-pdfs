using System.Runtime.InteropServices;

namespace OddPdfs;

internal static partial class CommandMode
{
    static partial void FindTerminal() => AttachConsole(uint.MaxValue);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint process);
}
