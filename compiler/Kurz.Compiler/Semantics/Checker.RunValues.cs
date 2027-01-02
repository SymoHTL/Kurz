using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> Y15: a value for the run, <c>per run Config config = Load()</c> at the top level of a file, which the build of <c>kurz
/// test</c> computes once, before the first test, and every test reads (record section 13). Every command checks it, as every command
/// checks a test (Y7).
/// </summary>
public sealed partial class Checker
{
    private readonly Dictionary<string, RunValueDeclaration> runNames = new(StringComparer.Ordinal); // Y15: the values for the run the program declares and the checker took, by name
    private readonly List<VariableSymbol> runValues = []; // Y15: the variable each test reads a value by, in the order of the declarations, those read so far

    /// <summary>
    /// Y15: registers the names of the values for the run, in the order of the files and of the declarations in each: a name a function, a
    /// type, a top-level variable, a cache, a use or a value before it takes already is <c>redeclared</c> at the declaration, which declares
    /// nothing, as a cache's name is (V9; proposed: one name for the tests of every file, Y15).
    /// </summary>
    private void RegisterRunValues(IReadOnlyList<Statement> statements)
    {
        var variables = new HashSet<string>(StringComparer.Ordinal);
        TopLevelDeclarations(statements, variables);
        TopLevelInferred(statements, variables);
        foreach (var d in statements.OfType<RunValueDeclaration>())
        {
            var name = d.Declaration.Name;
            if ((DeclaredNameClash(name, variables)
                ?? (caches.TryGetValue(name, out var cache) ? $"that the cache at {Lined(cache.Line)} declares" : null)
                ?? (runNames.TryGetValue(name, out var before) ? $"that the value for the run at {Lined(before.Line)} declares" : null)) is { } clash)
            {
                Report(ErrorIds.Redeclared, d.Line, $"`{name}` is already declared: the value for the run at {Lined(d.Line)} declares a name {clash} (Y15, V9)");
                continue;
            }

            runNames[name] = d;
        }
    }

    /// <summary>
    /// Y15: the values for the run, in the order the run computes them, each read as the declaration of a variable is, in a frame of its own
    /// that sees the values before it and no variable of the top-level code (F16), its type a <c>data</c> type (<see cref="RefusesRunType"/>).
    /// A test reads the value by a variable that is never <c>mut</c> and that a <c>move</c> does not end, as a parameter not written
    /// <c>move</c>, since the value is the run's. A value whose reading reports an error is taken all the same, so that its uses report
    /// nothing more (E1).
    /// </summary>
    private void CheckRunValues(IReadOnlyList<Statement> statements)
    {
        foreach (var d in statements.OfType<RunValueDeclaration>())
        {
            var v = d.Declaration;
            var taken = runNames.TryGetValue(v.Name, out var own) && ReferenceEquals(own, d);
            var around = frame;
            frame = new Frame { ReturnType = Types.Void, Line = d.Line, Reserved = ReservedAt(d.Line).Where(n => n != v.Name).ToHashSet(StringComparer.Ordinal) };
            SeeRunValues();
            PushScope();
            KurzType type = Types.Error;
            if (taken)
            {
                CheckVariableDeclaration(v);
                var made = frame.Scope.Variables[v.Name];
                made.Read = true; // its reads are those of the tests' variable
                type = Types.IsError(made.Type) || RefusesRunType(made.Type, d) ? Types.Error : made.Type;
            }
            else
            {
                CheckExpression(v.Value!, v.Type is { } written ? Resolve(written) : null);
            }

            PopScope();
            frame = around;
            if (taken)
            {
                var symbol = new VariableSymbol(v.Name, type, false, VariableKind.Parameter, d.Line) { Read = Types.IsError(type) };
                runValues.Add(symbol);
                model.RecordRunValue(d, symbol);
            }
        }
    }

    /// <summary>Y15: the values for the run read so far, seen by the code of the frame that starts: a test's, a row's or that of a value after them.</summary>
    private void SeeRunValues()
    {
        foreach (var value in runValues)
        {
            frame.Scope.Variables[value.Name] = value;
        }
    }

    /// <summary>What a name of <c>Reserved</c> is, for its errors: a value for the run (Y15), or a variable of the top-level code (F16).</summary>
    private string ReservedKind(string name) => runNames.ContainsKey(name) ? "a value for the run" : "a top-level variable";

    /// <summary>Y15: whether the function is a test's or a row's (Y17), whose code reads the values for the run.</summary>
    private bool ReadsRunValues(FunctionSymbol f) => runValues.Count > 0 && (tests.Any(t => ReferenceEquals(t.Symbol, f)) || rowsOfTests.Any(r => ReferenceEquals(r, f)));

    /// <summary>
    /// Y15: a value for the run is of a <c>data</c> type, any other <c>type-mismatch</c> (proposed: the id, which the record leaves open), and
    /// reaches nothing the tests could share: an instance of a class with a <c>mut</c> field is <c>per-run-mutable</c>, and a value that is
    /// immutable and holds an identity, which bytes do not carry to another process, an actor's reference, an open file, an instance of
    /// another class or a function value among them, is <c>per-run-identity</c> (proposed: an id of its own, which the record leaves open).
    /// </summary>
    private bool RefusesRunType(KurzType type, RunValueDeclaration d)
    {
        if (type is not DataType)
        {
            Report(ErrorIds.TypeMismatch, d.Line, $"a value for the run takes a `data` type, and `{d.Declaration.Name}` is {Types.A(type)} (Y15)");
            return true;
        }

        var (mutable, identity) = SharedByTests(type);
        if (mutable is not null)
        {
            Report(ErrorIds.PerRunMutable, d.Line, $"`{type}` reaches {mutable}, and tests share a value for the run and never a state (Y15)");
            return true;
        }

        if (identity is not null)
        {
            Report(ErrorIds.PerRunIdentity, d.Line, $"`{type}` holds {identity}, which the run cannot hand to a test's process as bytes (Y15)");
            return true;
        }

        return false;
    }

    /// <summary>
    /// Y15: the first instance with a <c>mut</c> field a value of the type reaches, and the first value with an identity, each null where it
    /// reaches none, read through the items of a list, the keys and values of a map, the cases of a union and the fields of a
    /// <c>data</c> value, a type derived from it among them (D6).
    /// </summary>
    private (string? Mutable, string? Identity) SharedByTests(KurzType type)
    {
        var (mutable, identity) = ((string?)null, (string?)null);
        var classes = new HashSet<ClassSymbol>();
        var data = new HashSet<DataSymbol>();
        var named = new HashSet<UnionSymbol>();

        void Walk(KurzType t)
        {
            switch (t)
            {
                case ErrorType:
                    break;
                case WeakRefType w:
                    Walk(w.Target);
                    break;
                case ClassType c:
                    identity ??= $"an instance of the class `{c}`";
                    foreach (var k in classDeclared.Where(x => x.HasBaseOrIs(c.Symbol)).Prepend(c.Symbol).Where(classes.Add))
                    {
                        foreach (var f in k.Fields)
                        {
                            mutable ??= f.Mut ? $"an instance of `{k.Name}`, whose field `{f.Name}` is `mut`" : null;
                            Walk(f.Type);
                        }
                    }

                    break;
                case ListType l:
                    Walk(l.Element);
                    break;
                case MapType m:
                    Walk(m.Key);
                    Walk(m.Value);
                    break;
                case UnionType { Named: { } n } when !named.Add(n):
                    break; // D22: one that holds itself through a list or a map ends here
                case UnionType u:
                    foreach (var c in u.Cases)
                    {
                        Walk(c);
                    }

                    break;
                case DataType d when data.Add(d.Symbol):
                    foreach (var f in d.Symbol.Fields)
                    {
                        Walk(SubstituteData(d, f.Type));
                    }

                    foreach (var derived in DerivedFrom(d.Symbol))
                    {
                        Walk(derived);
                    }

                    break;
                case DataType d:
                    foreach (var a in HeldArguments(d))
                    {
                        Walk(a);
                    }

                    break;
                case FunctionType or InterfaceType or ActorType or HandleType or HasherType or CommandType or ChildProcessType or CFunctionType or PointerType or AtomicType or TextBuilderType or ParallelViewType:
                    identity ??= Types.A(t);
                    break;
                default:
                    break; // a number, a `bool`, a `char`, a string, a time, a vector, an enum, a flags set and `null`
            }
        }

        Walk(type);
        return (mutable, identity);
    }

    /// <summary>Y15, V5: a value for the run that no test and no value after it reads is <c>unused-variable</c>, as a variable is (proposed).</summary>
    private void ReportUnusedRunValues()
    {
        foreach (var value in runValues.Where(v => !v.Read))
        {
            ReportUnread(value.Line, $"`{value.Name}` is never read: no test reads this value for the run (Y15, V5)", value);
        }
    }
}
