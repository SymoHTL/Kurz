using System.Text;
using Kurz.Compiler.Build;

// the standard output as UTF-8 with no mark of its order, whatever the locale on Linux or the console's code page on Windows names:
// `kurz test` writes there what each test's process wrote, which stands under its line as the process wrote it (Y3)
using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
return Command.Run(args, output, Console.Error);
