using System;
using System.IO;
using System.Linq;

namespace PowerBGInfo.Cli;

internal static class Program {
    public static int Main(string[] args) => CommandLine.Create().Run(AddDefaultCommand(args));

    /// <summary>
    /// Lets a line start with its options or its layout, as in <c>powerbginfo --config layout.json</c>.
    /// Such a line renders, which is what nearly every scheduled task does.
    /// </summary>
    internal static string[] AddDefaultCommand(string[] args) {
        if (args.Length == 0) return args;
        var first = args[0].ToLowerInvariant();
        if (first == "--doctor") return args.Skip(1).Prepend("doctor").ToArray();
        if (first is "--help" or "-h" or "-?" or "--version") return args;
        return first[..Math.Min(1, first.Length)] is "-" or "@" || Path.GetExtension(first) == ".json" ? args.Prepend("render").ToArray() : args;
    }
}
