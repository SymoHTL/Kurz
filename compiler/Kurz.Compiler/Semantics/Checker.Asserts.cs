using System.Globalization;
using System.Text;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> T37: <c>const assert(condition, text)</c>, with which generic code stops the build on a fault it finds in a type it reads
/// (section 4). It is checked while the program compiles and emits nothing. A generic function that holds one is checked in each copy a
/// call makes (T33), where the copy's reading of its type and its constant type arguments (T35) are known; where the condition is false,
/// the build stops at the call that made the outermost copy, with the text.
/// </summary>
public sealed partial class Checker
{
    /// <summary> T37: how many times a <c>const assert</c> refused a copy so far. What no path of the copy reaches behind one is not checked, since
    /// its errors would be of a type the author of the generic code refused (issue 45); in a function that is not generic, whose code is no copy,
    /// it is checked as behind a <c>return</c>.
    /// </summary>
    private int refusals;

    /// <summary>
    /// T33, D25: a call that reads the fields of a copy's type while the program compiles, <c>f.Has&lt;A&gt;()</c>, <c>f.Attribute&lt;A&gt;()</c>,
    /// <c>f.Is&lt;A&gt;()</c> or <c>T.Fields.Count(f => ...)</c>, or that counts the uses of a generic type, <c>Table.Uses.Count(t => t.V.Fields.Count(...) > 0)</c>, by its
    /// form alone: what it is called on is judged where the condition is checked.
    /// </summary>
    private static bool ReadsFields(CallExpression c) =>
        c.Callee is MemberAccess { Target: NameExpression, Member: "Has" or "Is" or "Attribute", Conditional: false }
            or MemberAccess { Target: MemberAccess { Target: NameExpression or MemberAccess { Target: NameExpression }, Member: "Fields" or "Cases", Conditional: false }, Member: "Count", Conditional: false }
            or MemberAccess { Target: MemberAccess { Target: NameExpression, Member: "Uses", Conditional: false }, Member: "Count", Conditional: false };

    /// <summary>
    /// T37: checks a <c>const assert</c>, and says whether its condition is false: the build stops there, so no path goes on after it (F3), as
    /// after Rust's <c>panic!</c> in a <c>const</c> (issue K1065, assumed).
    /// </summary>
    private bool CheckConstAssert(ConstAssertStatement a)
    {
        CallExpression? call = null;
        SyntaxCopy.Walk(a, e => call ??= e is CallExpression c && !ReadsFields(c) ? c : null);
        if (call is not null)
        {
            NotSupported(call.Line, "a call in a `const assert`, which the build does not evaluate while the program compiles (T37)");
            CountNamesRead(a); // what it names counts as read, as in a branch that never runs (E1)
            return false;
        }

        Push();
        CheckCondition(a.Condition);
        var reported = Pop(commit: true).Exists(Fails); // a fault in a part is that part's one error (E1)
        var condition = model.TypeOf(a.Condition);
        var holds = condition.Constant as BoolConstant;
        if (!reported && !condition.IsError && holds is null)
        {
            NotKnown(a.Condition, "a condition");
        }

        var text = ConstAssertText(a.Text);
        if (holds is { Value: false } && text is not null)
        {
            var copy = CurrentCopy();
            if (copy is null)
            {
                Report(ErrorIds.ConstAssertFailed, a.Line, $"{text} (T37)");
            }
            else
            {
                refusals++;
                var outermost = copy.Outermost;
                Report( // into the copy's own list, which CheckCopy reports once
                    ErrorIds.ConstAssertFailed,
                    outermost.Origin.Line,
                    $"`{outermost.Symbol.FullName}`: {text} (the `const assert` in `{copy.Original.FullName}`, T37)");
            }
        }

        return holds is { Value: false };
    }

    /// <summary>
    /// The text of a <c>const assert</c>, each hole filled while the program compiles: a type parameter with the name of the type the copy
    /// binds, any other hole with the text of its constant (A2, A4); null where a hole was reported.
    /// </summary>
    private string? ConstAssertText(StringLiteral s)
    {
        var text = new StringBuilder();
        var whole = true;
        foreach (var segment in s.Segments)
        {
            if (segment is TextSegment t)
            {
                text.Append(Folders.Quoted(t.Text));
                continue;
            }

            var hole = ((HoleSegment)segment).Expression;
            if (((HoleSegment)segment).Format is { } format)
            {
                // X13: a format is written when the program runs, and this text is made while it compiles
                NotSupported(hole.Line, $"a format in a hole of the text of a `const assert`, `{format}`, which the build writes when the program runs (X13, T37)");
                whole = false;
                continue;
            }

            if (hole is NameExpression n && Lookup(n.Name, capture: false).Variable is null && BoundType(n.Name) is { } type)
            {
                text.Append(type.Text);
                continue;
            }

            Push();
            var value = CheckExpression(hole, null);
            if (Pop(commit: true).Exists(Fails) || value.IsError)
            {
                whole = false;
            }
            else if (ConstantText(value) is { } part)
            {
                text.Append(part);
            }
            else
            {
                NotKnown(hole, "a hole of the text");
                whole = false;
            }
        }

        return whole ? text.ToString() : null;
    }

    /// <summary>The text of a constant as A2 and A4 give it; null for one whose text the build does not give while the program compiles.</summary>
    private static string? ConstantText(Typed t) => t.Constant switch
    {
        IntegerConstant i => i.Value.ToString(CultureInfo.InvariantCulture),
        BoolConstant b => b.Value ? "true" : "false",
        StringConstant s => Folders.Quoted(s.Value),
        CharConstant c => Folders.Quoted(char.ConvertFromUtf32(c.Value)),
        EnumConstant e when t.Type is EnumType type => type.Symbol.Values[e.Index],
        FlagsConstant f when t.Type is FlagsType type => type.Symbol.Text(f.Bits), // A13
        _ => null,
    };

    /// <summary>
    /// A part of a <c>const assert</c> that is not known while the program compiles: one that reads a variable or a parameter is
    /// <c>const-assert-failed</c> at its name, as Rust's E0435 refuses one in a constant; any other is <c>not supported</c>.
    /// </summary>
    private void NotKnown(Expression part, string what)
    {
        NameExpression? variable = null;
        SyntaxCopy.Walk(new ExpressionStatement(part.Line, part), e =>
            variable ??= e is NameExpression n && Lookup(n.Name, capture: false).Variable is not null ? n : null);
        if (variable is not null)
        {
            Report(ErrorIds.ConstAssertFailed, variable.Line, $"the value of `{variable.Name}` is not known while the program compiles, in {what} of a `const assert` (T37)");
        }
        else
        {
            NotSupported(part.Line, $"{what} of a `const assert` beyond what the build evaluates while the program compiles: literals, constants, operators on them, `T.Kind`, `f.Name`, `f.HasDefault`, `f.InConstructor` and constant type arguments (T37)");
        }
    }
}
