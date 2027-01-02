using System.Globalization;
using System.Text;

namespace Kurz.Compiler.Emit;

/// <summary>
/// The text of one LLVM IR module as it is built: the types of a string, <c>%kz.str</c>, of a
/// function value, <c>%kz.fn</c>, and of a <c>decimal</c>, <c>%kz.dec</c>, the string constants, the state outside a function (R13), the
/// declarations of the C functions the code calls (R16), and the functions emitted, each rendered by
/// its <see cref="IrFunction"/>.
/// </summary>
internal sealed class IrModule
{
    private readonly StringBuilder globals = new();
    private readonly List<string> functions = [];
    private readonly Dictionary<string, string> strings = new(StringComparer.Ordinal);
    private readonly HashSet<string> declared = new(StringComparer.Ordinal);

    public IrModule()
    {
        globals.AppendLine("%kz.str = type { ptr, i64 }");
        globals.AppendLine("%kz.fn = type { ptr, ptr }");
        globals.AppendLine("%kz.dec = type { i64, i64 }");
        globals.AppendLine("%kz.actor = type { i64, i64 }");
    }

    /// <summary>The global that holds the UTF-8 bytes of a string literal, as <c>ptr</c>, with their count.</summary>
    public (string Pointer, int Length) String(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var key = Convert.ToBase64String(bytes);
        if (!strings.TryGetValue(key, out var name))
        {
            name = $"@.str.{strings.Count}";
            strings[key] = name;
            globals.Append(name).Append(" = private unnamed_addr constant [").Append(bytes.Length.ToString(CultureInfo.InvariantCulture))
                .Append(" x i8] c").Append(Quote(text)).AppendLine(", align 1");
        }

        return (name, bytes.Length);
    }

    /// <summary>
    /// Declares a function once: <c>declare i64 @write(i32, ptr, i64)</c>. A name has one declaration in a module, the first, while each call writes the types it
    /// passes, so that a program's own declaration of a function of C may differ from the runtime's (R16, issue K1403).
    /// </summary>
    public void Declare(string declaration)
    {
        var name = declaration.IndexOf('@', StringComparison.Ordinal);
        var end = name < 0 ? -1 : declaration.IndexOf('(', name);
        if (declared.Add(end < 0 ? declaration : declaration[name..end]))
        {
            globals.AppendLine(declaration);
        }
    }

    /// <summary>A global constant or variable, written as it is.</summary>
    public void Global(string text) => globals.AppendLine(text);

    public void Add(IrFunction function) => functions.Add(function.Render(InlineProbe ? ["uwtable", "\"probe-stack\"=\"inline-asm\""] : ["uwtable"]));

    /// <summary>
    /// Whether every function carries the inline probe of each page of a frame larger than a page, so that no frame steps past the
    /// guard page of its stack, as Rust's x86 targets probe inline, beside the unwind tables at every instruction every function
    /// carries, so that the platform's unwinder walks from a fault in a prologue too (design record, sections 2 and 6): on Linux.
    /// On Windows the backend calls <c>__chkstk</c> for such a frame, and the attribute there would name the function it calls in
    /// its place.
    /// </summary>
    public bool InlineProbe { get; init; }

    /// <summary>The line tables of the module, null where the build carries none.</summary>
    public DebugInfo? Debug { get; init; }

    public string Render()
    {
        var sb = new StringBuilder();
        sb.Append(globals);
        sb.AppendLine();
        foreach (var f in functions)
        {
            sb.Append(f);
            sb.AppendLine();
        }

        Debug?.Render(sb);
        return sb.ToString();
    }

    /// <summary>A string of IR metadata or of a name in quotes, its quote, its backslash and every byte outside printable ASCII escaped.</summary>
    public static string Quote(string text) => Quote(Encoding.UTF8.GetBytes(text));

    /// <summary>As above, of bytes.</summary>
    public static string Quote(byte[] bytes)
    {
        var sb = new StringBuilder("\"");
        foreach (var b in bytes)
        {
            if (b is >= 0x20 and < 0x7F && b != (byte)'"' && b != (byte)'\\')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('\\').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return sb.Append('"').ToString();
    }
}

/// <summary> The line tables of a module as LLVM's debug metadata (design record, section 2): one compile unit, a file per source
/// the module holds code of, named as a compile error names it in the directory the build ran in, a subprogram per function with
/// the name a trace shows, and a location per line of each function. LLVM writes them as CodeView into the PDB on Windows; on Linux
/// it writes the line table as DWARF into the executable and a subprogram only where a call was inlined
/// (knowledge/a-line-only-unit-writes-no-subprogram-on-linux.md). Only the line tables: no variables and no types.
/// </summary>
internal sealed class DebugInfo
{
    private readonly List<string> nodes = [];
    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Line, string Scope), string> locations = [];
    private readonly Dictionary<(string Subprogram, string File), string> scopes = []; // the scope of a file's lines in a subprogram, the subprogram itself for its own file
    private readonly string unit;
    private readonly string subroutine;
    private readonly string version;
    private readonly string format;
    private readonly string directory;
    private readonly bool codeView;
    private readonly bool optimized;

    /// <param name="directory">The directory the build ran in, which names where a file named by a relative path lies.</param>
    /// <param name="first">The program's file, which names the compile unit.</param>
    /// <param name="producer">The compiler and its version.</param>
    /// <param name="optimized">Whether the build optimises, as a release build does.</param>
    /// <param name="codeView">Whether the tables are CodeView, Windows', or DWARF, Linux'.</param>
    public DebugInfo(string directory, string first, string producer, bool optimized, bool codeView)
    {
        this.directory = directory;
        this.codeView = codeView;
        this.optimized = optimized;
        unit = $"!{nodes.Count}";
        nodes.Add(string.Empty); // the compile unit, written once its file has a number
        nodes[0] = $"{unit} = distinct !DICompileUnit(language: DW_LANG_C, file: {File(first)}, producer: {IrModule.Quote(producer)}, "
            + $"isOptimized: {(optimized ? "true" : "false")}, runtimeVersion: 0, emissionKind: LineTablesOnly)";
        subroutine = Node("!DISubroutineType(types: !{})");
        version = Node("!{i32 2, !\"Debug Info Version\", i32 3}");
        format = Node(codeView ? "!{i32 2, !\"CodeView\", i32 1}" : "!{i32 7, !\"Dwarf Version\", i32 5}");
    }

    private string Node(string text)
    {
        var id = $"!{nodes.Count}";
        nodes.Add($"{id} = {text}");
        return id;
    }

    /// <summary>The file of a source, as a compile error names it, once per name.</summary>
    public string File(string name)
    {
        if (!files.TryGetValue(name, out var id))
        {
            id = Node($"!DIFile(filename: {IrModule.Quote(name)}, directory: {IrModule.Quote(directory)})");
            files[name] = id;
        }

        return id;
    }

    /// <summary>
    /// The subprogram of a function: <paramref name="name"/> as a trace shows it, <paramref name="symbol"/> its name in the module. A character 0
    /// written as it is in the name of a <c>test</c> block stands as its escape: a record of CodeView ends a name at a zero byte, and lld refuses
    /// the object with "The CodeView record is corrupted".
    /// </summary>
    public string Subprogram(string name, string symbol, string file, int line)
    {
        var f = File(file);
        var flags = optimized ? "DISPFlagDefinition | DISPFlagOptimized" : "DISPFlagDefinition";
        var shown = name.Replace("\0", "\\0", StringComparison.Ordinal);
        var made = Node($"distinct !DISubprogram(name: {IrModule.Quote(shown)}, linkageName: {IrModule.Quote(symbol)}, scope: {f}, file: {f}, "
            + $"line: {line.ToString(CultureInfo.InvariantCulture)}, type: {subroutine}, scopeLine: {line.ToString(CultureInfo.InvariantCulture)}, "
            + $"spFlags: {flags}, unit: {unit})");
        scopes[(made, file)] = made;
        return made;
    }

    /// <summary>
    /// The location of a line in a subprogram, once per pair: a line of another file than the subprogram's, code a keyword's template of
    /// another file of the folder gave (J1, F10), stands in a scope of that file inside the subprogram's, as clang writes the lines of an
    /// included file.
    /// </summary>
    public string Location(int line, string subprogram, string file)
    {
        if (!scopes.TryGetValue((subprogram, file), out var scope))
        {
            scope = Node($"!DILexicalBlockFile(scope: {subprogram}, file: {File(file)}, discriminator: 0)");
            scopes[(subprogram, file)] = scope;
        }

        if (!locations.TryGetValue((line, scope), out var id))
        {
            id = Node($"!DILocation(line: {line.ToString(CultureInfo.InvariantCulture)}, column: 0, scope: {scope})");
            locations[(line, scope)] = id;
        }

        return id;
    }

    /// <summary>The nodes, the module's flags among them, made once, so that a second rendering writes what the first wrote.</summary>
    public void Render(StringBuilder sb)
    {
        sb.Append("!llvm.dbg.cu = !{").Append(unit).AppendLine("}");
        sb.Append("!llvm.module.flags = !{").Append(version).Append(", ").Append(format).AppendLine("}");
        foreach (var n in nodes)
        {
            sb.AppendLine(n);
        }
    }
}

/// <summary>
/// One function while its body is emitted: temporaries, blocks and the allocas of its locals, which
/// all stand in the entry block so that the optimiser turns them into registers.
/// </summary>
internal sealed class IrFunction
{
    private readonly StringBuilder allocas = new();
    private readonly Dictionary<string, string> rooms = new(StringComparer.Ordinal);
    private readonly StringBuilder body = new();
    private readonly List<string> attributes;
    private int next;
    private int labels;

    /// <param name="signature">The text between <c>define</c> and the body: <c>i32 @main()</c>.</param>
    /// <param name="attributes">Function attributes written after the signature.</param>
    public IrFunction(string signature, params string[] attributes)
    {
        Signature = signature;
        this.attributes = attributes.ToList();
    }

    /// <summary>The text between <c>define</c> and the body, which a guarded block's function writes once its body named the variables it reads (R18).</summary>
    public string Signature { get; set; }

    /// <summary>Whether the current block ended in a terminator, so that the next instruction needs a block.</summary>
    public bool Terminated { get; private set; }

    /// <summary>Whether the code being emitted runs after the function cleaned the upper halves of the YMM registers for a run of statements a test of <c>X86.Sha</c> guards (R18).</summary>
    public bool UpperClean { get; set; }

    /// <summary>The function's subprogram in the line tables, null where the build carries none or the function has no source.</summary>
    public string? Subprogram { get; set; }

    /// <summary>
    /// Whether the function's edges count in a build of <c>kurz test --fuzz</c> (Y26), null for any other build. One that counts keeps each condition of
    /// the source a branch in an optimised build too, by LLVM's <c>optforfuzzing</c>, which clang gives a function under <c>-fsanitize=fuzzer</c>, so that an input
    /// that meets the first of two is new code; and one that does not is left without counters.
    /// </summary>
    public bool? Counts { get; set; }

    /// <summary>The location every instruction emitted from here on carries, null for none.</summary>
    public string? Location { get; set; }

    private string Temp() => $"%t{++next}";

    /// <summary>A local's storage in the entry block; <paramref name="hint"/> names it for a reader.</summary>
    public string Alloca(string type, string hint)
    {
        var name = $"%v.{hint}.{++next}";
        allocas.Append("  ").Append(name).Append(" = alloca ").AppendLine(type);
        return name;
    }

    /// <summary>The one place of the function for values of a type that code writes and reads at once, before any other use of the place (issue K1439).</summary>
    public string Room(string type)
    {
        if (!rooms.TryGetValue(type, out var name))
        {
            rooms[type] = name = Alloca(type, "room");
        }

        return name;
    }

    /// <summary>A local's storage in the entry block, which holds <paramref name="value"/> from the function's start on.</summary>
    public string Alloca(string type, string hint, string value)
    {
        var name = Alloca(type, hint);
        allocas.Append("  store ").Append(type).Append(' ').Append(value).Append(", ptr ").AppendLine(name);
        return name;
    }

    public string Label(string hint) => $"{hint}.{++labels}";

    public void Emit(string instruction)
    {
        if (Terminated)
        {
            // an instruction after a terminator needs a block of its own, which nothing reaches: the optimiser removes it
            Block(Label("dead"));
        }

        body.Append("  ").Append(instruction);
        if (Location is not null)
        {
            body.Append(", !dbg ").Append(Location);
        }

        body.AppendLine();
    }

    public string Value(string instruction)
    {
        var t = Temp();
        Emit($"{t} = {instruction}");
        return t;
    }

    /// <summary>Starts the block; the block before it falls through with an unconditional branch where it did not end, the entry block among them.</summary>
    public void Block(string label)
    {
        if (!Terminated)
        {
            body.Append("  br label %").AppendLine(label);
        }

        body.Append(label).AppendLine(":");
        Terminated = false;
    }

    public void Branch(string label)
    {
        Emit($"br label %{label}");
        Terminated = true;
    }

    public void CondBranch(string condition, string then, string otherwise)
    {
        Emit($"br i1 {condition}, label %{then}, label %{otherwise}");
        Terminated = true;
    }

    /// <summary>Ends the block with a terminator of its own: a <c>switch</c>.</summary>
    public void Terminate(string instruction)
    {
        Emit(instruction);
        Terminated = true;
    }

    public void Return(string? typedValue)
    {
        Emit(typedValue is null ? "ret void" : $"ret {typedValue}");
        Terminated = true;
    }

    public void Unreachable()
    {
        Emit("unreachable");
        Terminated = true;
    }

    /// <param name="every">The attributes every function of the module carries (<see cref="IrModule.InlineProbe"/>).</param>
    public string Render(IEnumerable<string> every)
    {
        var sb = new StringBuilder();
        sb.Append("define ").Append(Signature);
        foreach (var a in attributes.Concat(every))
        {
            sb.Append(' ').Append(a);
        }

        if (Counts is { } counts)
        {
            sb.Append(counts ? " optforfuzzing" : " nosanitize_coverage");
        }

        if (Subprogram is not null)
        {
            sb.Append(" !dbg ").Append(Subprogram);
        }

        sb.AppendLine(" {");
        sb.AppendLine("entry:");
        sb.Append(allocas);
        sb.Append(body);
        if (!Terminated)
        {
            sb.AppendLine("  unreachable");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }
}
