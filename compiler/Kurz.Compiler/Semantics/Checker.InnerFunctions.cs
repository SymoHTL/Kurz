using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> F20: a function declared inside a block (record section 8), which <see cref="InnerFunctions"/> put beside the declaration around it, a
/// function of the file with a name no source holds. What the checker asks of the place it stood at stands here: its name hides nothing (V9), it reads
/// no variable around it, and in the code of a type it stands as a <c>static</c> member does (K19).
/// </summary>
public sealed partial class Checker
{
    /// <summary>F20: the names of variables that a function declared inside a block around them reads (<see cref="ProgramSyntax.ReadInside"/>).</summary>
    private IReadOnlySet<string> readInside = NoNames;

    /// <summary>
    /// F20: the names of the functions the blocks of the file declare: one that means something where it stands is <c>redeclared</c>, as a
    /// variable's is there (V9), whatever the parameters are; two of one block with one name are overloads (F12).
    /// </summary>
    private void CheckInnerNames(IEnumerable<Statement> statements)
    {
        foreach (var f in statements.OfType<FunctionDeclaration>())
        {
            if (f.Inner is not { } place)
            {
                continue;
            }

            var reserved = ReservedIn(f);
            if (place.Template || !ReservedAt(f.Line).Contains(place.Name))
            {
                reserved.Remove(place.Name); // a variable of its own block with its name is the one that is wrong
            }

            frame = new Frame { ReturnType = Types.Void, Line = f.Line, Reserved = reserved, Inside = place, Class = ClassAround(place), Impl = ImplAround(place), Static = true };
            checking = model.FunctionOf(f);
            if (place.Met is { } met)
            {
                Report(ErrorIds.Redeclared, f.Line, $"`{place.Name}` is {met} around the block already (V9, F20)");
            }
            else
            {
                Redeclares(place.Name, f.Line);
            }

            foreach (var p in f.TypeParameters.Take(place.Own).Where(p => place.TypeParameters.Contains(p.Name)))
            {
                Report(ErrorIds.Redeclared, p.Line, $"`{p.Name}` is a type parameter around the block already (V9, T19)");
            }

            checking = null;
        }
    }

    /// <summary>F16: the names a function cannot declare and does not read: those of the top-level code, and of one declared inside a block those of the variables around it.</summary>
    private HashSet<string> ReservedIn(FunctionDeclaration f)
    {
        var reserved = f.Inner is { Template: true } ? NoNames : ReservedAt(f.Line); // J7: a use has names of its own for those a template declares
        if (f.Inner is not { } place)
        {
            return reserved;
        }

        var type = place.Type is { } name ? name : string.Empty;
        return [.. reserved, .. place.Around.Where(n => !statics.ContainsKey(n) && !IsMemberOf(type, n))]; // a write of state or of a field in the code around it declares no variable
    }

    /// <summary>K7: whether <paramref name="name"/> is a member of the file's type <paramref name="type"/>.</summary>
    private bool IsMemberOf(string type, string name) =>
        (classes.TryGetValue(type, out var c) && (c.Field(name) is not null || c.StaticField(name) is not null))
        || (dataTypes.TryGetValue(type, out var d) && d.Field(name) is not null);

    /// <summary>K19: the class or the actor whose member's code holds a function declared inside a block, which names its <c>static</c> members alone; null for another type.</summary>
    private ClassSymbol? ClassAround(InnerPlace? place) => place is { Type: { } name, Impl: null } ? classes.GetValueOrDefault(name) : null;

    /// <summary>K21: the class and the interface of the <c>impl</c> block that holds a function declared inside a block, whose code reads no member of the class, as the methods of the <c>impl</c> block read none; null outside one.</summary>
    private (ClassSymbol Class, InterfaceSymbol Face)? ImplAround(InnerPlace? place) =>
        place is { Type: { } name, Impl: { } face } && classes.TryGetValue(name, out var symbol) && interfaces.TryGetValue(face, out var of) ? (symbol, of) : null;

    /// <summary>The place of the function declared inside a block whose code, a lambda's in it too, is being checked; null in any other code.</summary>
    private InnerPlace? InnerPlaceHere()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Inside is { } place)
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>F20: whether <paramref name="name"/> is a variable around the function declared inside a block that is being checked, which its code does not read.</summary>
    private bool IsAround(string name) => InnerPlaceHere() is { } place && place.Around.Contains(name);

    /// <summary>F16: the text of a name that a function cannot declare, since a variable of the top-level code or one around the function has it.</summary>
    private string ReservedName(string name) => IsAround(name)
        ? $"`{name}` is a variable of the code around `{InnerPlaceHere()!.Name}`, whose name a function declared in a block cannot declare (V9, F20)"
        : $"`{name}` is {ReservedKind(name)}{NotDeclared(name)} (F16)";

    /// <summary>D24, K19: whether <paramref name="name"/> is a method of the named union around the function declared inside a block being checked, which has no value to call it on.</summary>
    private bool MethodOfUnionAround(string name, int line)
    {
        if (checking?.AroundUnion is not { } union || !UnionDeclares(union, name))
        {
            return false;
        }

        Report(ErrorIds.StaticMismatch, line, $"a function declared in a block has no value of `{union.Name}`, and `{name}` is a method of one: give it a parameter, or write a lambda (F20, K19)");
        return true;
    }

    /// <summary>
    /// D16, D24: the functions that the blocks of the methods of a <c>data</c> type and of a named union declare, each read as a <c>static</c> method of
    /// its type is: a member named alone is one of the type, and one of a value is <c>static-mismatch</c> (K19).
    /// </summary>
    private void DeclareInnerOfValues(IEnumerable<Statement> statements)
    {
        foreach (var f in statements.OfType<FunctionDeclaration>().Where(IsInnerOfValue))
        {
            var type = f.Inner!.Type!;
            if (!dataTypes.TryGetValue(type, out var data))
            {
                DeclareFunction(f);
                model.FunctionOf(f).AroundUnion = unions[type];
                continue;
            }

            bool Own(string name) => f.Parameters.Any(p => p.Name == name); // one named as a member is `redeclared` where it stands (V9), and a read or an assignment of it is its own
            Expression? Named(Expression e, Func<Expression, Expression> copy) => e is NameExpression n && Own(n.Name) ? null : NamedAlone(data, fixedToType: true, e);
            Assignment? Assigned(Statement s, Func<Expression, Expression> copy) => s is AssignOrDeclare a && Own(a.Name) ? null : AssignedAlone(data, fixedToType: true, s, copy);
            var real = f with
            {
                ExpressionBody = f.ExpressionBody is null ? null : SyntaxCopy.Copy(f.ExpressionBody, Named, Assigned),
                BlockBody = f.BlockBody is null ? null : SyntaxCopy.Copy(f.BlockBody, Named, Assigned),
                Contracts = f.Contracts?.Select(c => c with { Check = c.Check with { Condition = SyntaxCopy.Copy(c.Check.Condition, Named) } }).ToList(),
            };
            DeclareFunction(real);
            var function = model.FunctionOf(real);
            function.AroundData = data;
            model.RecordFunction(f, function);
        }
    }

    /// <summary>Whether a function declared inside a block stood in a method of a <c>data</c> type or of a named union, whose methods are functions of the file (D16, D24).</summary>
    private bool IsInnerOfValue(FunctionDeclaration f) => f.Inner?.Type is { } type && (dataTypes.ContainsKey(type) || unions.ContainsKey(type));
}
