using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    /// <summary>X15: the text of <c>tb[i]</c> and of a part of a builder, <c>string-index</c>, as T15 gives a string's (the owner, 2026-12-11, issue 766, answer 5).</summary>
    private const string BuilderIndexText = "a `TextBuilder` is read through `.Bytes`, a byte at a time, or `.Chars`, a character at a time (X15, T15)";

    /// <summary>
    /// X15: <c>TextBuilder()</c>, a builder with no text and no room, and <c>TextBuilder(capacity)</c>, one with room for that many bytes,
    /// as C#'s <c>StringBuilder(int capacity)</c> takes its name (section 12, the owner, 2026-12-11, issue 766, answer 4).
    /// </summary>
    private Typed CheckTextBuilderConstruction(CallExpression c)
    {
        if (RefusesTypeArguments(c, "`TextBuilder()`"))
        {
            return Typed.Error;
        }

        var builder = new TextBuilderType();
        var candidates = new List<Candidate>
        {
            new() { Slots = [], Result = builder, Form = "TextBuilder()" },
            new() { Slots = [new Slot("capacity", Types.Int, false, false, false)], Result = builder, Form = "TextBuilder(int capacity)" },
        };
        return Record(c, CallKind.TextBuilderNew, Call(candidates, c, null, out var picked), picked);
    }

    /// <summary>
    /// X15: a builder's members, C#'s set with C#'s names (section 12, the owner, 2026-12-11, issue 766, answer 4): <c>Append(value)</c>,
    /// <c>AppendLine()</c> and <c>AppendLine(value)</c>, <c>Insert(index, value)</c>, each of any value a hole of an interpolation takes,
    /// read as the hole reads it (answer 3, <see cref="HoleValue"/>); <c>Remove(startIndex, length)</c>; <c>Replace</c> in the three forms
    /// of a string's (X5); <c>Clear()</c>; <c>ToString()</c> and <c>ToString(startIndex, length)</c>. Every member but <c>ToString</c>
    /// changes the builder, a value, so its receiver is a <c>mut</c> place (M5), and hands back nothing, as Rust's <c>push_str</c> (answer 1).
    /// </summary>
    private Typed CheckTextBuilderMethod(MemberAccess m, CallExpression c)
    {
        static Slot Of(string name, KurzType type) => new(name, type, false, false, false);
        Candidate Valued(string form, params Slot[] before)
        {
            var parameter = new TypeParameterSymbol("T", c.Line);
            return new Candidate
            {
                Slots = [.. before, new Slot("value", new TypeParameterType(parameter), false, false, true)],
                TypeParameters = [parameter],
                Result = Types.Void,
                Form = form,
            };
        }

        (CallKind Kind, List<Candidate> Candidates)? member = m.Member switch
        {
            "Append" => (CallKind.TextBuilderAppend, [Valued("void Append<T>(T value)")]),
            "AppendLine" => (CallKind.TextBuilderAppendLine, [new() { Slots = [], Result = Types.Void, Form = "void AppendLine()" }, Valued("void AppendLine<T>(T value)")]),
            "Insert" => (CallKind.TextBuilderInsert, [Valued("void Insert<T>(int index, T value)", Of("index", Types.Int))]),
            "Remove" => (CallKind.TextBuilderRemove, [new() { Slots = [Of("startIndex", Types.Int), Of("length", Types.Int)], Result = Types.Void, Form = "void Remove(int startIndex, int length)" }]),
            "Replace" => (CallKind.TextBuilderReplace,
            [
                new() { Slots = [Of("oldValue", Types.String), Of("newValue", Types.String)], Result = Types.Void, Form = "void Replace(string oldValue, string newValue)" },
                new() { Slots = [Of("oldChar", Types.Char), Of("newValue", Types.String)], Result = Types.Void, Form = "void Replace(char oldChar, string newValue)" },
                new() { Slots = [Of("oldChar", Types.Char), Of("newChar", Types.Char)], Result = Types.Void, Form = "void Replace(char oldChar, char newChar)" },
            ]),
            "Clear" => (CallKind.TextBuilderClear, [new() { Slots = [], Result = Types.Void, Form = "void Clear()" }]),
            "ToString" => (CallKind.TextBuilderToString,
            [
                new() { Slots = [], Result = Types.String, Form = "string ToString()" },
                new() { Slots = [Of("startIndex", Types.Int), Of("length", Types.Int)], Result = Types.String, Form = "string ToString(int startIndex, int length)" },
            ]),
            _ => null,
        };
        if (member is not { } f)
        {
            Report(ErrorIds.UnknownName, m.Line, $"a `TextBuilder` has no member `{m.Member}` (X15, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        var typed = Call(f.Candidates, c, null, out var picked);
        if (typed.IsError || picked is null)
        {
            return typed;
        }

        if (picked.TypeParameters.Count == 1)
        {
            // answer 3: the value as a hole without a format reads it, the slot after the index of `Insert`, else the one slot
            var value = Types.Substitute(new TypeParameterType(picked.TypeParameters[0]), picked.Map);
            var line = c.Arguments[picked.Binding.ToList().IndexOf(picked.Slots.Count - 1)].Value.Line;
            if (Types.IsVoid(value))
            {
                Report(ErrorIds.Syntax, line, "a call with a `void` success used as a value (O10)");
                return Typed.Error;
            }

            if (!HoleValue(value, line))
            {
                return Typed.Error;
            }
        }

        var result = Record(c, f.Kind, typed, picked);
        if (f.Kind != CallKind.TextBuilderToString)
        {
            MutReceiver(c, m.Target, c.Line, $"`{m.Member}` changes the builder it is called on"); // after the call's own error nothing more (E1)
        }

        return result;
    }
}
