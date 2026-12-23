using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// J17: a use at the top level of a file whose template declares a name slot at its own outermost level declares the name it gives that
/// slot at the top level, as a Rust macro stands as an item, a name every function and actor of the file reads (record section 9, the
/// owner, 2026-12-03, issue 713, comment 7383735208, Q9). It is no entry of the top-level variables' own list, and F16 reserves its name in
/// every function as it reserves a top-level variable's (Q42): an immutable value made once, which each read gives (Q40), made before any top-level code runs, in the order of the uses (Q41), a name that a function, a
/// type, a top-level variable, an actor or another use takes being <c>redeclared</c> at the use (Q42) (the owner, 2026-12-04, issue 713,
/// comment 7406714338). A value folds to a constant where it can, and the use's code otherwise runs once before the top-level code (Q54,
/// Q55, Q60 of that comment); this build says <c>not supported</c> to a <c>string</c> no constant gives and to a type it does not hold.
/// </summary>
public sealed partial class Checker
{
    private readonly Dictionary<string, DeclaredNameSymbol> declaredNames = new(StringComparer.Ordinal); // J17: the names the uses at the top level declare, by name
    private readonly List<(Block Use, List<DeclaredNameSymbol> Names)> declaringUses = []; // J17: each use at the top level that declares names, in the order of the file, with them
    private bool namesMade; // J17: set once the build made every declared name, before the bodies and the top-level code are read
    private bool makingStarted; // J17: set once the build starts to make the declared names, at their turn or at a read before it (Q59)
    private bool templatesChecked; // J2, J7: set once the templates are checked at their declarations, at their turn or before an early making
    private HashSet<string>? makingNames; // J17: the names of the use whose code the checker reads as the code that makes them, null elsewhere
    private IReadOnlyList<Statement> declaringStatements = []; // J17: the statements of the top-level code, whose variables a making reads none of

    /// <summary>J17: whether a declaration of <paramref name="name"/> is the declaration of the use being made, and no clash with the name.</summary>
    private bool Making(string name) => makingNames?.Contains(name) ?? false;

    /// <summary>
    /// J17: registers the names each use at the top level declares, in the order of the uses, once the functions, the types and the state
    /// outside a function are declared and before any value or body is read; a name taken already is <c>redeclared</c> at the use, which
    /// then declares nothing, and a read of a name it gives carries nothing more (E1).
    /// </summary>
    private void RegisterDeclaredNames(IReadOnlyList<Statement> statements)
    {
        declaringStatements = statements;
        var variables = new HashSet<string>(StringComparer.Ordinal);
        TopLevelDeclarations(statements, variables);
        var around = frame;
        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = 1 }; // no class's member hides a name here (K7)
        foreach (var use in statements.OfType<Block>().Where(b => b.Declares is not null))
        {
            var names = new List<DeclaredNameSymbol>();
            var clashed = false;
            foreach (var name in use.Declares!)
            {
                if (DeclaredNameClash(name, variables) is { } clash)
                {
                    Report(ErrorIds.Redeclared, use.Line, $"`{name}` is already declared: the use of `{use.Expands}` at {Lined(use.Line)} declares a name {clash} (J17, V9)");
                    clashed = true;
                    continue;
                }

                var symbol = new DeclaredNameSymbol(name, use.Expands!, use.Line);
                declaredNames[name] = symbol;
                names.Add(symbol);
            }

            names.ForEach(n => n.Refused |= clashed);
            declaringUses.Add((use, names));
        }

        frame = around;
    }

    /// <summary>
    /// J17: makes the value of each use's names, in the order of the uses (the owner, 2026-12-04, issue 713, comment 7406714338, Q41), once
    /// the variables of the top-level code are collected (F16) and the templates checked at their declarations (J2), or earlier, at the
    /// first read of a declared name in a parameter's default, a <c>static</c> field's value or state, which the build reads before them
    /// (Q59 of that comment, "Declared names made first"); a name such a use declares is no top-level variable, so a <c>name = value</c>
    /// of the top-level code is read as an assignment of it, which is <c>assign-immutable</c> (V8), and adds no top-level variable; F16
    /// reserves the name through the table of declared names.
    /// </summary>
    private void MakeDeclaredNames(bool atTurn = true)
    {
        foreach (var name in declaredNames.Keys)
        {
            reservedTopLevel.Remove(name);
        }

        if (makingStarted)
        {
            namesMade |= atTurn; // from here the bodies and the top-level code are read, where a read gives no constant (K18)
            return;
        }

        makingStarted = true;
        var made = new Dictionary<string, ConstantArgument>(StringComparer.Ordinal);
        foreach (var (use, names) in declaringUses.Where(u => u.Names.Count > 0 && !u.Names[0].Refused))
        {
            MakeDeclaredNames(use, names, made);
            names.ForEach(n => n.Made = true);
        }

        namesMade |= atTurn; // once every use is made, whose code reads the constant of a name made before it at its turn as before it
    }

    /// <summary>
    /// J17, Q59: makes the declared names at a read that comes before their turn, in a parameter's default, a <c>static</c> field's value or
    /// state outside a function, in a frame of their own, with the variables of the top-level code collected first, which their code
    /// reads none of (Q58), and the templates checked at their declarations first, whose refusals a making reads (E1).
    /// </summary>
    private void MakeDeclaredNamesFirst()
    {
        var (around, reading, function) = (frame, readingConstant, checking);
        readingConstant = false;
        checking = null;
        try
        {
            CollectReserved(declaringStatements);
            CheckTemplatesOnce();
            MakeDeclaredNames(atTurn: false);
        }
        finally
        {
            (frame, readingConstant, checking) = (around, reading, function);
        }
    }

    /// <summary>
    /// J7, J2: the refusal of the templates that name a variable of the file and the check of every template at its declaration, once: at
    /// their turn, or before the declared names are made early (Q59), since a making trusts what they refuse.
    /// </summary>
    private void CheckTemplatesOnce()
    {
        if (templatesChecked)
        {
            return;
        }

        templatesChecked = true;
        RefuseTemplatesThatNameVariables();
        CheckTemplates();
    }

    /// <summary>F16, Z2: the variables a declaration at the outermost level of the top-level code makes, a statement of a <c>parallel</c> block's among them.</summary>
    private static void TopLevelDeclarations(IEnumerable<Statement> statements, HashSet<string> names)
    {
        foreach (var s in statements)
        {
            if (s is VariableDeclaration v && !IsState(v))
            {
                names.Add(v.Name);
            }
            else if (s is Block { Parallel: true } p)
            {
                TopLevelDeclarations(p.Statements, names);
            }
        }
    }

    /// <summary>J17, V9: what takes the name a use declares already, as the end of the use's <c>redeclared</c>; null where nothing does.</summary>
    private string? DeclaredNameClash(string name, HashSet<string> variables) =>
        declaredNames.TryGetValue(name, out var other) ? $"that the use of `{other.Word}` at {Lined(other.Line)} declares"
        : functions.ContainsKey(name) ? "that a function declares"
        : classes.TryGetValue(name, out var actor) && actor.IsActor ? "that an actor declares"
        : dataTypes.ContainsKey(name) || classes.ContainsKey(name) || interfaces.ContainsKey(name) || enums.ContainsKey(name) || flagsTypes.ContainsKey(name) || unions.ContainsKey(name) ? "that a type declares"
        : stateNames.Contains(name) ? "that state outside a function declares"
        : variables.Contains(name) ? "that a top-level variable declares"
        : name == "args" ? "that the program's arguments take"
        : IsDeclaredName(name) ? "every file sees"
        : null;

    /// <summary>
    /// J17: the value of each name of one use. A use whose expansion is declarations alone is read from them in order, each bound to its
    /// constant for the ones after it, as J12 folds an entry's bindings, with the names of the uses made before it bound to theirs (Q41);
    /// a use whose code holds another statement, a block slot's among them, or a value that is no constant, is read as code that runs once
    /// before the top-level code (<see cref="MakeByCode"/>; the owner, 2026-12-04, issue 713, comment 7406714338, Q54, Q55 and Q60). A
    /// statement that reports refuses the use's names, whose reads carry nothing more (E1).
    /// </summary>
    private void MakeDeclaredNames(Block use, List<DeclaredNameSymbol> names, Dictionary<string, ConstantArgument> made)
    {
        if (keywordsRefused.Contains(use.Expands!) || !keywordsByWord.TryGetValue(use.Expands!, out var keyword) || keyword.Broken)
        {
            names.ForEach(n => n.Refused = true); // E1: refused at its declaration
            return;
        }

        if (ReadBeforeMade(use) is { } early)
        {
            Report(ErrorIds.UnknownName, use.Line, early); // Q58 of comment 7406714338, "Refused for good" (assumed: the id)
            names.ForEach(n => n.Refused = true);
            return;
        }

        var byCode = use.Statements.Any(s => s is not (VariableDeclaration or AssignOrDeclare));
        if (!byCode)
        {
            var bound = new Dictionary<string, ConstantArgument>(made, StringComparer.Ordinal);
            var around = frame;
            frame = new Frame { ReturnType = Types.Void, Line = use.Line, Folding = bound };
            BindTypeSlots(use); // a declaring template reads its type slots, as every template does (J5)
            var restore = ReadSlots(use, keyword, slotsAroundUses.Count);
            try
            {
                foreach (var s in use.Statements)
                {
                    var one = MakeOne(s, use, names, bound);
                    if (one is null)
                    {
                        names.ForEach(n => n.Refused = true);
                        return;
                    }

                    if (one == false)
                    {
                        byCode = true; // Q60: a value that needs code at run time
                        break;
                    }
                }
            }
            finally
            {
                restore();
                UnbindTypeSlots(use);
                frame = around;
            }
        }

        if (byCode)
        {
            names.ForEach(n => n.Value = null);
            MakeByCode(use, keyword, names);
            return;
        }

        foreach (var symbol in names)
        {
            made[symbol.Name] = new ConstantArgument(symbol.Type, symbol.Value!);
        }
    }

    /// <summary>
    /// J17: the code of a use read as the code that makes its names, which the emitter runs once before the top-level code, in the order of
    /// the uses (the owner, 2026-12-04, issue 713, comment 7406714338, Q41, Q54, Q55 and Q60), with no variable of the top-level code to
    /// read (Q58); a name keeps the constant its declaration's value has, and one with none is read from what that code made, of a number,
    /// a <c>bool</c>, a <c>char</c>, a time or a value of an enum, a <c>string</c> being <c>not supported</c> there, a limit of this build.
    /// </summary>
    private void MakeByCode(Block use, KeywordDeclaration keyword, List<DeclaredNameSymbol> names)
    {
        var (around, aroundMaking) = (frame, makingNames);
        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = use.Line };
        makingNames = names.Select(n => n.Name).ToHashSet(StringComparer.Ordinal);
        var before = diagnostics.Items.Count;
        try
        {
            CheckExpansion(use, keyword);
        }
        finally
        {
            (frame, makingNames) = (around, aroundMaking);
        }

        if (diagnostics.Items.Skip(before).Any(d => d.IsError || d.IsNotSupported))
        {
            names.ForEach(n => n.Refused = true); // E1: the code has its diagnostic
            return;
        }

        var made = new List<(DeclaredNameSymbol Name, VariableSymbol Variable)>();
        foreach (var symbol in names)
        {
            var declaration = use.Statements.First(s => s is VariableDeclaration v ? v.Name == symbol.Name : s is AssignOrDeclare a && a.Name == symbol.Name);
            var variable = model.DeclarationOf(declaration);
            var value = declaration switch { VariableDeclaration v => v.Value, AssignOrDeclare a => a.Value, _ => null };
            if (!JudgeDeclaredType(symbol, variable.Type))
            {
                names.ForEach(n => n.Refused = true);
                return;
            }

            symbol.Type = variable.Type;
            if (value is not null && model.HasType(value) && model.TypeOf(value).Constant is { } constant)
            {
                symbol.Value = AsField(constant, variable.Type);
            }
            else if (variable.Type == Types.String)
            {
                NotSupported(use.Line, $"a name a use of `{use.Expands}` declares at the top level, `{symbol.Name}`, a `string` whose value needs code at run time: this build makes a `string` from constants alone (J17)");
                names.ForEach(n => n.Refused = true);
                return;
            }

            made.Add((symbol, variable));
        }

        model.RecordMaking(use, made);
    }

    /// <summary>
    /// J17, Q41: the code of a use that reads a variable of the top-level code, which holds no value where the build makes the use's names,
    /// or a name a use declares that the build makes after this use's code or with it, the text of its <c>unknown-name</c> (the owner,
    /// 2026-12-04, issue 713, comment 7406714338, Q58, "Refused for good"; assumed: the id), or null; every statement of the code is read,
    /// since each runs where the names are made (Q55), and a name a statement declares inside it, a loop's variable, a lambda's parameter
    /// or a variable of an inner block, is the statement's own in the scope that declares it, the loop's body, the lambda's body or the
    /// statements after the variable's in its block, and no read of a variable of the top-level code there.
    /// </summary>
    private string? ReadBeforeMade(Block use)
    {
        string? found = null;
        var own = new HashSet<string>(StringComparer.Ordinal); // the names the use's statements before declare
        foreach (var s in use.Statements)
        {
            var name = s switch { VariableDeclaration v => v.Name, AssignOrDeclare a => a.Name, _ => null };
            var inner = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance); // the reads in the scope of a name declared inside the statement
            void Shade(Statement region, IReadOnlyCollection<string> names) => SyntaxCopy.Walk(region, e =>
            {
                if (e is NameExpression n && names.Contains(n.Name))
                {
                    inner.Add(n);
                }
            });
            void Scope(Block b)
            {
                for (var i = 0; i < b.Statements.Count; i++)
                {
                    if (b.Statements[i] switch { VariableDeclaration v => v.Name, AssignOrDeclare a => a.Name, _ => null } is { } declared)
                    {
                        foreach (var after in b.Statements.Skip(i + 1))
                        {
                            Shade(after, [declared]);
                        }
                    }
                }
            }

            SyntaxCopy.Walk(
                s,
                e =>
                {
                    switch (e)
                    {
                        case LambdaExpression l:
                            var parameters = l.Parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                            SyntaxCopy.Copy(l, (x, _) =>
                            {
                                if (x is NameExpression n && parameters.Contains(n.Name))
                                {
                                    inner.Add(n);
                                }

                                return null;
                            });
                            if (l.BlockBody is { } body)
                            {
                                Scope(body);
                            }

                            break;
                        case AttemptExpression a:
                            Scope(a.Body);
                            break;
                        case LoopExpression l:
                            Scope(l.Body);
                            break;
                        case KeywordExpression k:
                            Scope(k.Expansion);
                            break;
                        case CachedExpression c:
                            Scope(c.Body);
                            break;
                    }
                },
                t =>
                {
                    switch (t)
                    {
                        case Block b:
                            Scope(b);
                            break;
                        case IfStatement i:
                            Scope(i.Then);
                            break;
                        case WhileStatement w:
                            Scope(w.Body);
                            break;
                        case ForInStatement f:
                            Shade(f.Body, f.Second is { } second ? [f.Variable, second.Name] : [f.Variable]);
                            Scope(f.Body);
                            break;
                        case WithinStatement w:
                            Scope(w.Body);
                            break;
                        case RawBlock r:
                            Scope(r.Body);
                            break;
                        case AsmStatement a:
                            foreach (var body in a.Operands.Select(o => o.Body).OfType<Block>())
                            {
                                Scope(body);
                            }

                            break;
                    }
                });
            SyntaxCopy.Walk(s, e =>
            {
                if (found is not null || e is not NameExpression n || own.Contains(n.Name) || inner.Contains(n))
                {
                    return;
                }

                if (reservedTopLevel.Contains(n.Name) || n.Name == "args")
                {
                    found = $"a use of `{use.Expands}` whose code reads `{n.Name}`, a variable of the top-level code, which holds no value where the build makes the names a use declares, before any top-level code runs (J17, Q41)";
                }
                else if (declaredNames.TryGetValue(n.Name, out var other) && other.Line >= use.Line && !other.Refused)
                {
                    found = $"a use of `{use.Expands}` whose code reads `{n.Name}`, which the use of `{other.Word}` at {Lined(other.Line)} declares, before the build makes it (J17, Q41)";
                }
            });

            if (name is not null)
            {
                own.Add(name);
            }
        }

        return found;
    }

    /// <summary>
    /// J17: a call in the code that makes a use's names, followed through the bodies of the functions and the methods it reaches, that
    /// reads a name made by code which is not made where the call runs, the use's own or one of a use after it, whose value is stored at
    /// the end of its use's code: <c>unknown-name</c> at the use, as Q58 refuses such a read in the use's code (the owner, 2026-12-09, issue
    /// 39, comment 7543506745, of pull request 747, comment 7543424866, Q-b, "Build-time refusal"; assumed: the id and the line). A name a
    /// constant gives is read as that constant wherever it stands. A call through a value, a lambda's among them, or of an interface's
    /// method is not followed, and a read the walk reaches that the run never makes is refused too: the costs the answer names. Read once
    /// every body is read, whose calls it follows.
    /// </summary>
    private void RefuseCallsThatReadUnmade()
    {
        for (var at = 0; at < declaringUses.Count; at++)
        {
            var use = declaringUses[at].Use;
            var unmade = declaringUses.Skip(at).SelectMany(u => u.Names).Where(n => n.Made && !n.Refused && n.Value is null).ToHashSet();
            if (unmade.Count == 0 || !model.Makings.Any(m => ReferenceEquals(m.Use, use)))
            {
                continue; // a use made from constants calls nothing at run time
            }

            var seen = new HashSet<FunctionDeclaration>(ReferenceEqualityComparer.Instance);
            var queue = new Queue<(FunctionDeclaration Body, string Called)>();
            void Follow(Expression e, string? called)
            {
                if (e is CallExpression call && model.HasCall(call) && model.CallOf(call) is { Kind: not CallKind.Value, Function.Declaration: { } body } && seen.Add(body))
                {
                    queue.Enqueue((body, called ?? body.Name));
                }
            }

            foreach (var s in use.Statements)
            {
                SyntaxCopy.Walk(s, e => Follow(e, null));
            }

            (string Called, NameExpression Read, DeclaredNameSymbol Name)? found = null;
            while (found is null && queue.TryDequeue(out var next))
            {
                SyntaxCopy.Walk(next.Body, e =>
                {
                    if (found is null && e is NameExpression n && model.IsDeclaredName(n, out var name) && unmade.Contains(name))
                    {
                        found = (next.Called, n, name);
                    }

                    Follow(e, next.Called);
                });
            }

            if (found is { } f)
            {
                var whose = declaringUses[at].Names.Contains(f.Name) ? "a name this use makes by code, stored once its code ends"
                    : $"a name the use of `{f.Name.Word}` at {Lined(f.Name.Line)} makes by code, after this use's code runs";
                Report(ErrorIds.UnknownName, use.Line, $"a use of `{use.Expands}` whose code calls `{f.Called}`, which reads `{f.Name.Name}` at {Lined(f.Read.Line)}, {whose}: the build follows the calls of the code that makes a use's names and refuses a read of a name not made where the call runs (J17)");
            }
        }
    }

    /// <summary>
    /// J17: one declaration of a use's expansion, read as <see cref="CheckVariableDeclaration"/> reads it, in the frame whose names are the
    /// constants bound before it; null where it reports, or where a name the use declares has a type a <c>static</c> field does not hold
    /// (K18), and false where its value is no constant, which code makes at run time (Q60).
    /// </summary>
    private bool? MakeOne(Statement s, Block use, List<DeclaredNameSymbol> names, Dictionary<string, ConstantArgument> bound)
    {
        var (name, value, written, modifiers) = s switch
        {
            VariableDeclaration v => (v.Name, v.Value, v.Type, v.Modifiers & ~Modifiers.Mut),
            AssignOrDeclare a => (a.Name, a.Value, (TypeSyntax?)null, Modifiers.None),
            _ => (null, null, null, Modifiers.None),
        };
        if (name is null || value is null)
        {
            return false; // read as code (MakeByCode), as a declaration without a value is
        }

        if (modifiers != Modifiers.None)
        {
            Report(ErrorIds.Syntax, s.Line, $"`{modifiers.ToString().ToLowerInvariant()}` has no meaning on a variable (V2, V4)");
            return null;
        }

        var declared = written is null ? null : Resolve(written);
        if (declared is not null && Types.IsVoid(declared))
        {
            Report(ErrorIds.Syntax, s.Line, "`void` is no type of a variable (F4)");
            return null;
        }

        var t = CheckExpression(value, declared, keepCases: Types.KeepsCases(declared));
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, s.Line, "a call with a `void` success used as a value (O10)");
            return null;
        }

        if (declared is not null && !Types.Assignable(t.Type, declared))
        {
            ReportMismatch(t.Type, declared, value.Line, $"{Types.A(t.Type)} where {Types.A(declared)} is required");
            return null;
        }

        var type = declared ?? t.Type;
        var symbol = names.FirstOrDefault(d => d.Name == name);
        if (t.IsError || Types.IsError(type) || (symbol is not null && !JudgeDeclaredType(symbol, type)))
        {
            return null;
        }

        if (t.Constant is not { } constant)
        {
            return false; // Q60: code makes it before the top-level code
        }

        var held = AsField(constant, type);
        bound[name] = new ConstantArgument(type, held);
        if (symbol is not null)
        {
            symbol.Type = type;
            symbol.Value = held;
        }

        return true;
    }

    /// <summary>
    /// J17, K18: a name a use declares holds an immutable value no actor owns, so a type that is or holds a class, an interface's type, a
    /// function type or a type parameter is <c>static-state</c> at the use, as a <c>static</c> field's is at its declaration (the owner,
    /// 2026-12-04, issue 713, comment 7406714338, Q40); a type of another kind than a <c>static</c> field holds in this build is <c>not supported</c>.
    /// </summary>
    private bool JudgeDeclaredType(DeclaredNameSymbol name, KurzType type)
    {
        var held = new HashSet<ClassSymbol>();
        if (type is not InterfaceType)
        {
            ClassesHeld(type, held, []); // an interface's type is refused by the type, whichever class stands behind the value
        }

        if (held.Count > 0)
        {
            Report(ErrorIds.StaticState, name.Line, $"`{name.Name}`, which the use of `{name.Word}` declares, would hold an instance of `{held.First().Name}`, which lives in one actor's heap: a name a use declares at the top level holds an immutable value no actor owns (J17, K18)");
            return false;
        }

        if (MayHoldClass(type))
        {
            Report(ErrorIds.StaticState, name.Line, $"`{name.Name}`, which the use of `{name.Word}` declares, is of type `{type}`, which may hold a class instance whatever the program puts there: a name a use declares is read by its type (J17, K18)");
            return false;
        }

        if (type is not (PrimitiveType or EnumType))
        {
            NotSupported(name.Line, $"a name a use of `{name.Word}` declares at the top level, `{name.Name}`, of type `{type}`: the checker reads one of a number, a `bool`, a `char`, a `string`, a time or a value of an enum, which a constant gives (J17, K18)");
            return false;
        }

        return true;
    }

    /// <summary>
    /// J17: a read of a name a use at the top level declares, a value of its type that the emitter gives as its constant, or reads where
    /// the code that made it put it (Q60), and no constant itself, as a <c>static</c> field's read is none (K18), but in a parameter's
    /// default, a <c>static</c> field's value or state, which read a constant, and a cache's time or bound (J16, K1), where the names are made first (the owner, 2026-12-04, issue
    /// 713, comment 7406714338, Q59) and a name with a constant gives it.
    /// </summary>
    private Typed ReadDeclaredName(NameExpression n, DeclaredNameSymbol name)
    {
        if (!makingStarted)
        {
            MakeDeclaredNamesFirst(); // Q59: a default, a `static` field's value or state, read before the names' turn
        }

        if (name.Refused || !name.Made || Types.IsError(name.Type))
        {
            return Typed.Error; // E1: the use has its diagnostic, or the code that reads it (Q58)
        }

        model.RecordDeclaredName(n, name);
        return readingConstant || readingCacheValue || !namesMade ? new Typed(name.Type, name.Value) : new Typed(name.Type);
    }

    /// <summary>J17, V8: the text of an assignment of a name a use declares, which nothing assigns (the owner, 2026-12-04, issue 713, comment 7406714338, Q40).</summary>
    private static string DeclaredNameAssigned(DeclaredNameSymbol name) => $"`{name.Name}` is declared by a use of `{name.Word}` and cannot be assigned (J17, V8)";

    /// <summary>J17, F16: the text of a declaration of a name a use declares, which no variable takes (the owner, 2026-12-04, issue 713, comment 7406714338, Q42).</summary>
    private string DeclaredNameTaken(DeclaredNameSymbol name) => $"`{name.Name}` is declared by the use of `{name.Word}` at {Lined(name.Line)}, and no variable takes its name (J17, F16)";
}
