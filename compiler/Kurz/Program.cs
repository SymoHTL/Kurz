using System.Text;
using Kurz.Compiler.Build;

// the standard output as UTF-8 with no mark of its order, whatever the locale on Linux or the console's code page on Windows names:
// `kurz test` writes there what each test's process wrote, which stands under its line as the process wrote it (Y3)
// a console of Windows gets UTF-16 instead, by `WriteConsoleW`, so that it shows each character whatever its code page (issue K1402): .NET writes to a
// console so where this is its own encoding of the output, and the console's code page stays as it is
if (OperatingSystem.IsWindows() && !(Console.IsOutputRedirected && Console.IsErrorRedirected))
{
    Console.OutputEncoding = Encoding.Unicode;
}

var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
using var output = OperatingSystem.IsWindows() && !Console.IsOutputRedirected ? Console.Out : new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true };

// so is the standard error where a file or another program reads it: the lines there name files, by names that code page may not have
if (Console.IsErrorRedirected)
{
    Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
}

return Command.Run(args, output, Console.Error);
